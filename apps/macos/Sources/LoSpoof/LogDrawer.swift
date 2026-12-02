import AppKit
import SwiftUI

struct LogDrawer: View {
    static let isOpenKey = "logDrawerOpen"
    static let heightKey = "logDrawerHeight"
    private static let barHeight: CGFloat = 28
    private static let minExpandedHeight: CGFloat = 120

    enum Filter: Hashable {
        case all, errors
    }

    let log: LogStore
    let activity: LogStore.Activity
    let statusLine: String
    let maxExpandedHeight: CGFloat
    let restartEngine: (() -> Void)?

    @AppStorage(LogDrawer.isOpenKey) private var isOpen = false
    @AppStorage(LogDrawer.heightKey) private var storedHeight = 220.0
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var filter: Filter = .all
    @State private var dragStartHeight: CGFloat?
    @State private var isHoveringHandle = false

    private var expandedHeight: CGFloat {
        let upperBound = max(maxExpandedHeight, Self.minExpandedHeight)
        return min(max(CGFloat(storedHeight), Self.minExpandedHeight), upperBound)
    }

    private var visibleEntries: [LogEntry] {
        filter == .all ? log.entries : log.entries.filter { $0.level == .error }
    }

    var body: some View {
        VStack(spacing: 0) {
            if isOpen {
                header.transition(.identity)
                LogBody(entries: visibleEntries, emptyText: emptyText).transition(.identity)
            } else {
                collapsedBar.transition(.identity)
            }
        }
        .frame(height: isOpen ? expandedHeight : Self.barHeight, alignment: .top)
        .frame(maxWidth: .infinity)
        .clipped()
        .background(Color(nsColor: .controlBackgroundColor).overlay(Color.black.opacity(0.06)))
        .overlay(alignment: .top) {
            Rectangle()
                .fill(Color.white.opacity(0.08))
                .frame(height: 1)
                .allowsHitTesting(false)
        }
        .overlay(alignment: .top) {
            if isOpen {
                resizeHandle
            }
        }
        .animation(reduceMotion ? nil : .snappy(duration: 0.2), value: isOpen)
    }

    private var emptyText: String {
        filter == .errors && !log.entries.isEmpty ? "No errors." : "No output yet. Logs appear here when a reupload runs."
    }

    private var collapsedBar: some View {
        HStack(spacing: 8) {
            StatusDot(activity: activity)
            Text(statusLine)
                .lineLimit(1)
                .truncationMode(.tail)
                .foregroundStyle(.secondary)
            Spacer(minLength: 8)
            if let restartEngine {
                Button("Restart", action: restartEngine)
                    .controlSize(.small)
            }
            Image(systemName: "chevron.up")
                .foregroundStyle(.secondary)
        }
        .font(.callout)
        .padding(.horizontal, 10)
        .frame(height: Self.barHeight)
        .contentShape(Rectangle())
        .onTapGesture { isOpen = true }
        .help("Show log (⌘J)")
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("Log")
        .accessibilityValue(statusLine)
        .accessibilityHint("Shows the log")
        .accessibilityAddTraits(.isButton)
        .accessibilityAction { isOpen = true }
        .accessibilityActions {
            if let restartEngine {
                Button("Restart engine", action: restartEngine)
            }
        }
    }

    private var header: some View {
        HStack(spacing: 8) {
            Text("Log")
                .font(.callout.weight(.semibold))
            StatusDot(activity: activity)
            Spacer()
            Picker("Filter", selection: $filter) {
                Text("All").tag(Filter.all)
                Text("Errors").tag(Filter.errors)
            }
            .pickerStyle(.segmented)
            .labelsHidden()
            .fixedSize()
            .controlSize(.small)
            .help("Filter log lines")

            Button("Copy Log", systemImage: "doc.on.doc", action: copyVisibleEntries)
                .help("Copy log")
                .disabled(visibleEntries.isEmpty)
            Button("Clear Log", systemImage: "xmark.bin", action: log.clear)
                .help("Clear log")
                .disabled(log.entries.isEmpty)
            Button("Hide Log", systemImage: "chevron.down") { isOpen = false }
                .help("Hide log (⌘J)")
        }
        .labelStyle(.iconOnly)
        .buttonStyle(.borderless)
        .padding(.horizontal, 10)
        .frame(height: Self.barHeight)
    }

    private var resizeHandle: some View {
        Color.clear
            .frame(height: 10)
            .contentShape(Rectangle())
            .offset(y: -5)
            .onHover(perform: setHandleHover)
            .onDisappear { setHandleHover(false) }
            .gesture(
                DragGesture(minimumDistance: 1, coordinateSpace: .global)
                    .onChanged { value in
                        let startHeight = dragStartHeight ?? expandedHeight
                        dragStartHeight = startHeight
                        let proposedHeight = startHeight - value.translation.height
                        storedHeight = Double(min(max(proposedHeight, Self.minExpandedHeight), max(maxExpandedHeight, Self.minExpandedHeight)))
                    }
                    .onEnded { _ in dragStartHeight = nil }
            )
            .accessibilityHidden(true)
    }

    private func setHandleHover(_ isHovering: Bool) {
        guard isHovering != isHoveringHandle else { return }
        isHoveringHandle = isHovering
        if isHovering {
            NSCursor.resizeUpDown.push()
        } else {
            NSCursor.pop()
        }
    }

    private func copyVisibleEntries() {
        let text = visibleEntries
            .map { "\($0.date.formatted(LogEntry.timestampStyle)) \($0.level.label) \($0.message)" }
            .joined(separator: "\n")
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(text, forType: .string)
    }
}

private struct LogBody: View {
    private static let bottomAnchorID = "log-bottom"
    private static let scrollSpace = "log-scroll"
    private static let followTolerance: CGFloat = 24

    let entries: [LogEntry]
    let emptyText: String

    @State private var isFollowing = true
    @State private var isFollowPending = false

    var body: some View {
        if entries.isEmpty {
            Text(emptyText)
                .font(.callout)
                .foregroundStyle(.secondary)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
        } else {
            GeometryReader { viewport in
                ScrollViewReader { scrollProxy in
                    ScrollView {
                        LazyVStack(alignment: .leading, spacing: 0) {
                            ForEach(entries) { LogRow(entry: $0) }
                            Color.clear
                                .frame(height: 1)
                                .id(Self.bottomAnchorID)
                                .background(GeometryReader { anchor in
                                    Color.clear.preference(key: BottomEdgeKey.self, value: anchor.frame(in: .named(Self.scrollSpace)).minY)
                                })
                        }
                        .padding(.horizontal, 10)
                        .padding(.vertical, 6)
                        .textSelection(.enabled)
                    }
                    .coordinateSpace(.named(Self.scrollSpace))
                    .onPreferenceChange(BottomEdgeKey.self) { bottomEdge in
                        MainActor.assumeIsolated {
                            updateFollowing(isAtBottom: bottomEdge <= viewport.size.height + Self.followTolerance)
                        }
                    }
                    .onChange(of: entries.last?.id) {
                        guard isFollowing else { return }
                        isFollowPending = true
                        scrollProxy.scrollTo(Self.bottomAnchorID, anchor: .bottom)
                    }
                    .onAppear { scrollProxy.scrollTo(Self.bottomAnchorID, anchor: .bottom) }
                    .overlay(alignment: .bottomTrailing) {
                        if !isFollowing {
                            Button("Jump to latest") {
                                isFollowing = true
                                isFollowPending = true
                                scrollProxy.scrollTo(Self.bottomAnchorID, anchor: .bottom)
                            }
                            .buttonStyle(.plain)
                            .font(.caption)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 4)
                            .background(.regularMaterial, in: Capsule())
                            .padding(8)
                        }
                    }
                }
            }
        }
    }

    private func updateFollowing(isAtBottom: Bool) {
        if isAtBottom {
            isFollowPending = false
            isFollowing = true
        } else if !isFollowPending {
            isFollowing = false
        }
    }
}

private struct BottomEdgeKey: PreferenceKey {
    static let defaultValue = CGFloat.greatestFiniteMagnitude

    static func reduce(value: inout CGFloat, nextValue: () -> CGFloat) {
        value = min(value, nextValue())
    }
}

private struct LogRow: View {
    let entry: LogEntry

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 8) {
            Text(entry.date.formatted(LogEntry.timestampStyle))
                .foregroundStyle(.secondary)
            Text(entry.level.label)
                .frame(width: 40, alignment: .leading)
                .foregroundStyle(entry.level.style)
            Text(entry.message)
                .foregroundStyle(entry.level.style)
                .frame(maxWidth: .infinity, alignment: .leading)
        }
        .font(.system(size: 12, design: .monospaced))
        .lineSpacing(2)
        .padding(.vertical, 1)
    }
}

private struct StatusDot: View {
    let activity: LogStore.Activity

    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        let dot = Circle()
            .fill(color)
            .frame(width: 8, height: 8)
            .accessibilityLabel(accessibilityText)
        if activity == .busy && !reduceMotion {
            dot.phaseAnimator([1.0, 0.4]) { content, opacity in
                content.opacity(opacity)
            } animation: { _ in
                .easeInOut(duration: 0.8)
            }
        } else {
            dot
        }
    }

    private var color: Color {
        switch activity {
        case .idle: .gray
        case .busy: .orange
        case .error: .red
        case .done: .green
        }
    }

    private var accessibilityText: String {
        switch activity {
        case .idle: "Idle"
        case .busy: "Busy"
        case .error: "Error"
        case .done: "Done"
        }
    }
}

private extension LogEntry.Level {
    var label: String {
        switch self {
        case .info: "info"
        case .success: "ok"
        case .warning: "warn"
        case .error: "error"
        }
    }

    var style: AnyShapeStyle {
        switch self {
        case .info: AnyShapeStyle(.secondary)
        case .success: AnyShapeStyle(.green)
        case .warning: AnyShapeStyle(.orange)
        case .error: AnyShapeStyle(.red)
        }
    }
}
