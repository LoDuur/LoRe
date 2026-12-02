import Foundation
import Observation
import SwiftUI

struct LogEntry: Identifiable, Sendable {
    enum Level: Sendable {
        case info, success, warning, error
    }

    static let timestampStyle = Date.VerbatimFormatStyle(
        format: "\(hour: .twoDigits(clock: .twentyFourHour, hourCycle: .zeroBased)):\(minute: .twoDigits):\(second: .twoDigits)",
        timeZone: .current,
        calendar: .current
    )

    let id: Int
    let date: Date
    let level: Level
    let message: String
}

@MainActor
@Observable
final class LogStore {
    enum Activity {
        case idle, busy, error, done
    }

    static let maxEntries = 5000
    private static let doneDisplayDuration: Duration = .seconds(3)

    private(set) var entries: [LogEntry] = []
    private(set) var activity: Activity = .idle
    private var nextEntryID = 0
    private var doneResetTask: Task<Void, Never>?

    func append(_ level: LogEntry.Level, _ message: String) {
        let trimmedMessage = message.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmedMessage.isEmpty else { return }

        entries.append(LogEntry(id: nextEntryID, date: .now, level: level, message: trimmedMessage))
        nextEntryID += 1
        if entries.count > Self.maxEntries {
            entries.removeFirst(entries.count - Self.maxEntries)
        }

        if level == .error {
            doneResetTask?.cancel()
            activity = .error
            AccessibilityNotification.Announcement(trimmedMessage).post()
        }
    }

    func appendEngineLine(_ rawLine: String) {
        append(Self.level(ofEngineLine: rawLine), rawLine.replacing(/\x1B\[[0-9;?]*[A-Za-z]/, with: ""))
    }

    func clear() {
        entries.removeAll()
        if activity == .error {
            activity = .idle
        }
    }

    func setRunning(_ isRunning: Bool) {
        doneResetTask?.cancel()
        if isRunning {
            activity = .busy
            return
        }
        guard activity == .busy else { return }

        activity = .done
        doneResetTask = Task { [weak self] in
            try? await Task.sleep(for: Self.doneDisplayDuration)
            guard !Task.isCancelled, let self, self.activity == .done else { return }
            self.activity = .idle
        }
    }

    private static func level(ofEngineLine line: String) -> LogEntry.Level {
        if line.contains("\u{1B}[31m") { return .error }
        if line.contains("\u{1B}[33m") { return .warning }
        if line.contains("\u{1B}[32m") { return .success }
        return .info
    }
}
