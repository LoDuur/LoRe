import AppKit
import SwiftUI

struct ContentView: View {
    private static let undoRemovalDuration: Duration = .seconds(5)

    let engine: EngineController

    @State private var isAddingAccount = false
    @State private var isInstallingPlugin = false
    @State private var accountPendingRemoval: AccountSummary?
    @State private var removingAccountIDs: Set<Int64> = []
    @State private var removalTask: Task<Void, Never>?

    var body: some View {
        GeometryReader { window in
            VStack(spacing: 0) {
                accountList
                    .frame(maxHeight: .infinity)
                LogDrawer(
                    log: engine.log,
                    activity: activity,
                    statusLine: statusLine,
                    maxExpandedHeight: window.size.height * 0.7,
                    restartEngine: isEngineFailed ? { Task { await engine.start() } } : nil
                )
            }
        }
        .frame(minWidth: 460, minHeight: 320)
        .toolbar {
            ToolbarItem {
                Button("Add Account", systemImage: "plus") { isAddingAccount = true }
                    .disabled(engine.state != .running)
                    .help("Add a Roblox account")
            }
            ToolbarItem {
                Button(isInstallingPlugin ? "Installing…" : "Install Plugin", systemImage: "puzzlepiece.extension") {
                    Task { await installPlugin() }
                }
                .disabled(engine.state != .running || isInstallingPlugin)
                .help(engine.pluginLatest.map { "Install LoSpoof plugin \($0.latest) into Roblox Studio" } ?? "Install the LoSpoof plugin into Roblox Studio")
            }
        }
        .sheet(isPresented: $isAddingAccount) {
            AddAccountSheet(engine: engine)
        }
    }

    private var visibleAccounts: [AccountSummary] {
        engine.accounts.filter { $0.id != accountPendingRemoval?.id && !removingAccountIDs.contains($0.id) }
    }

    @ViewBuilder
    private var accountList: some View {
        Group {
            if visibleAccounts.isEmpty {
                ContentUnavailableView {
                    Label("No Accounts", systemImage: "person.crop.circle.badge.plus")
                } description: {
                    Text("Add a Roblox account to start reuploading from Studio.")
                } actions: {
                    Button("Add Account") { isAddingAccount = true }
                        .disabled(engine.state != .running)
                }
            } else {
                List(visibleAccounts) { account in
                    AccountRow(account: account) {
                        Task { await perform { try await engine.setActive(account) } }
                    } onRemove: {
                        scheduleRemoval(of: account)
                    } onRefreshQuota: {
                        Task { await perform { try await engine.refreshAudioQuota(account) } }
                    }
                    .listRowBackground(account.isActive ? Color.accentColor.opacity(0.1) : nil)
                }
            }
        }
        .overlay(alignment: .bottom) {
            if accountPendingRemoval != nil {
                HStack(spacing: 10) {
                    Text("Account removed.")
                    Button("Undo", action: undoRemoval)
                        .buttonStyle(.link)
                }
                .font(.callout)
                .padding(.horizontal, 14)
                .padding(.vertical, 6)
                .background(.regularMaterial, in: Capsule())
                .padding(.bottom, 10)
            }
        }
    }

    private var isEngineFailed: Bool {
        if case .failed = engine.state { return true }
        return false
    }

    private var activity: LogStore.Activity {
        switch engine.state {
        case .running: engine.log.activity
        case .starting: .busy
        case .stopped, .failed: .error
        }
    }

    private var statusLine: String {
        if let latestEntry = engine.log.entries.last {
            return latestEntry.message
        }
        switch engine.state {
        case .running: return "Ready on port \(EngineController.port)"
        case .starting: return "Starting engine…"
        case .stopped: return "Engine stopped"
        case .failed(let reason): return reason
        }
    }

    private func scheduleRemoval(of account: AccountSummary) {
        commitPendingRemoval()
        accountPendingRemoval = account
        AccessibilityNotification.Announcement("Account removed").post()
        removalTask = Task {
            try? await Task.sleep(for: Self.undoRemovalDuration)
            guard !Task.isCancelled else { return }
            commitPendingRemoval()
        }
    }

    private func undoRemoval() {
        removalTask?.cancel()
        removalTask = nil
        accountPendingRemoval = nil
    }

    private func commitPendingRemoval() {
        removalTask?.cancel()
        removalTask = nil
        guard let account = accountPendingRemoval else { return }
        accountPendingRemoval = nil
        removingAccountIDs.insert(account.id)
        Task {
            await perform { try await engine.removeAccount(account) }
            removingAccountIDs.remove(account.id)
        }
    }

    private func installPlugin() async {
        isInstallingPlugin = true
        defer { isInstallingPlugin = false }
        await perform {
            let version = try await engine.installLatestPlugin()
            engine.log.append(.success, "Installed LoSpoof plugin \(version) into Roblox Studio.")
        }
    }

    private func perform(_ action: () async throws -> Void) async {
        do {
            try await action()
        } catch {
            engine.log.append(.error, error.localizedDescription)
        }
    }
}

private struct AccountRow: View {
    private static let copiedFeedbackDuration: Duration = .seconds(1.2)

    let account: AccountSummary
    let onSelect: () -> Void
    let onRemove: () -> Void
    let onRefreshQuota: () -> Void

    @State private var isHovering = false
    @State private var isShowingCopied = false
    @State private var copiedResetTask: Task<Void, Never>?

    private var name: String {
        account.displayName.isEmpty ? account.username : account.displayName
    }

    var body: some View {
        HStack {
            Button(action: onSelect) {
                Image(systemName: account.isActive ? "largecircle.fill.circle" : "circle")
                    .foregroundStyle(account.isActive ? Color.accentColor : .secondary)
            }
            .buttonStyle(.plain)
            .help("Use this account for reuploads")
            .accessibilityLabel(account.isActive ? "Active account" : "Make active")

            AccountAvatar(userId: account.userId, name: name)

            VStack(alignment: .leading) {
                Text(name)
                HStack(spacing: 0) {
                    Text("@\(account.username) · ")
                    Button(isShowingCopied ? "Copied" : String(account.userId), action: copyUserID)
                        .buttonStyle(.plain)
                        .monospacedDigit()
                        .help("Copy user ID")
                        .accessibilityLabel("User ID \(account.userId)")
                        .accessibilityHint("Copies the user ID")
                    if !account.hasApiKey {
                        Text(" · no API key")
                    }
                }
                .font(.caption)
                .foregroundStyle(.secondary)
            }
            Spacer()
            AudioQuotaLabel(quota: account.audioQuota, onRefresh: onRefreshQuota)
            Button("Remove \(name)", systemImage: "trash", role: .destructive, action: onRemove)
                .labelStyle(.iconOnly)
                .buttonStyle(.borderless)
                .help("Remove account")
                .opacity(isHovering ? 1 : 0)
        }
        .padding(.vertical, 2)
        .contentShape(Rectangle())
        .onTapGesture(perform: onSelect)
        .onHover { isHovering = $0 }
        .onDisappear { copiedResetTask?.cancel() }
    }

    private func copyUserID() {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(String(account.userId), forType: .string)
        AccessibilityNotification.Announcement("Copied").post()
        isShowingCopied = true
        copiedResetTask?.cancel()
        copiedResetTask = Task {
            try? await Task.sleep(for: Self.copiedFeedbackDuration)
            guard !Task.isCancelled else { return }
            isShowingCopied = false
        }
    }
}

private struct AccountAvatar: View {
    let userId: Int64
    let name: String

    @State private var imageURL: URL?

    var body: some View {
        AsyncImage(url: imageURL) { image in
            image.resizable().scaledToFill()
        } placeholder: {
            Circle()
                .fill(.quaternary)
                .overlay(
                    Text(name.prefix(1).uppercased())
                        .font(.caption.weight(.semibold))
                        .foregroundStyle(.secondary)
                )
        }
        .frame(width: 28, height: 28)
        .clipShape(Circle())
        .task(id: userId) { imageURL = await AvatarLookup.headshotURL(for: userId) }
        .accessibilityHidden(true)
    }
}

private enum AvatarLookup {
    private struct HeadshotResponse: Decodable {
        struct Headshot: Decodable {
            let imageUrl: String?
        }

        let data: [Headshot]
    }

    static func headshotURL(for userId: Int64) async -> URL? {
        guard
            let lookupURL = URL(string: "https://thumbnails.roblox.com/v1/users/avatar-headshot?userIds=\(userId)&size=60x60&format=Png&isCircular=false"),
            let (data, _) = try? await URLSession.shared.data(from: lookupURL),
            let response = try? JSONDecoder().decode(HeadshotResponse.self, from: data),
            let imageURLString = response.data.first?.imageUrl
        else { return nil }
        return URL(string: imageURLString)
    }
}

private struct AudioQuotaLabel: View {
    private static let loadingPlaceholder = "Audio 00 / 00"

    let quota: AudioQuotaStatus?
    let onRefresh: () -> Void

    var body: some View {
        Button(action: onRefresh) { content }
            .buttonStyle(.plain)
            .font(.caption.monospacedDigit())
            .help(helpText)
            .accessibilityLabel(accessibilityText)
            .accessibilityHint("Refreshes the audio quota")
    }

    @ViewBuilder
    private var content: some View {
        switch quota?.state {
        case .loaded:
            if let quota {
                Text(loadedText(quota)).foregroundStyle(color(for: quota))
            }
        case .failed:
            Text("Audio ? / ?").foregroundStyle(.secondary)
        case .reloginNeeded:
            Text("Re-login needed").foregroundStyle(.orange)
        case .loading, nil:
            Text(quota.map(loadedText) ?? Self.loadingPlaceholder)
                .hidden()
                .overlay(ProgressView().controlSize(.mini))
        }
    }

    private func loadedText(_ quota: AudioQuotaStatus) -> String {
        guard quota.capacity > 0 else { return Self.loadingPlaceholder }
        let summary = "Audio \(quota.remaining) / \(quota.capacity)"
        guard quota.remaining == 0, let resetsAt = quota.resetsAt else { return summary }
        return "\(summary) · resets in \(Self.shortDuration(until: resetsAt))"
    }

    private func color(for quota: AudioQuotaStatus) -> Color {
        if quota.remaining == 0 { return .red }
        if quota.remaining <= 2 { return .orange }
        return .secondary
    }

    private var helpText: String {
        switch quota?.state {
        case .loaded:
            guard let resetsAt = quota?.resetsAt else { return "Click to refresh" }
            return "Resets \(resetsAt.formatted(date: .complete, time: .shortened)). Click to refresh."
        case .failed:
            return "\(quota?.error ?? "Couldn't load the audio quota.") Click to retry."
        case .reloginNeeded:
            return "This account's login expired. Remove it and add it again."
        case .loading, nil:
            return "Loading audio quota…"
        }
    }

    private var accessibilityText: String {
        switch quota?.state {
        case .loaded:
            guard let quota else { return "Audio quota" }
            return "Audio quota: \(quota.remaining) of \(quota.capacity) remaining"
        case .failed: return "Audio quota unavailable"
        case .reloginNeeded: return "Audio quota: re-login needed"
        case .loading, nil: return "Audio quota loading"
        }
    }

    private static func shortDuration(until date: Date) -> String {
        let seconds = max(date.timeIntervalSinceNow, 0)
        if seconds >= 86_400 { return "\(Int((seconds / 86_400).rounded(.up)))d" }
        if seconds >= 3_600 { return "\(Int((seconds / 3_600).rounded(.up)))h" }
        return "\(max(Int((seconds / 60).rounded(.up)), 1))m"
    }
}
