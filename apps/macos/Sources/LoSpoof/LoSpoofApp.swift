import AppKit
import Sparkle
import SwiftUI

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    let engine = EngineController()
    let updaterController: SPUStandardUpdaterController? = {
        let publicKey = Bundle.main.object(forInfoDictionaryKey: "SUPublicEDKey") as? String ?? ""
        guard !publicKey.isEmpty else { return nil }
        return SPUStandardUpdaterController(startingUpdater: true, updaterDelegate: nil, userDriverDelegate: nil)
    }()

    func applicationDidFinishLaunching(_ notification: Notification) {
        Task { await engine.start() }
    }

    func applicationWillTerminate(_ notification: Notification) {
        engine.stop()
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        true
    }
}

@main
struct LoSpoofApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var appDelegate
    @AppStorage(LogDrawer.isOpenKey) private var isLogOpen = false

    var body: some Scene {
        Window("LoSpoof", id: "main") {
            ContentView(engine: appDelegate.engine)
        }
        .commands {
            CommandGroup(after: .appInfo) {
                Button("Check for Updates…") {
                    appDelegate.updaterController?.checkForUpdates(nil)
                }
                .disabled(appDelegate.updaterController == nil)
            }
            CommandGroup(after: .toolbar) {
                Button(isLogOpen ? "Hide Log" : "Show Log") { isLogOpen.toggle() }
                    .keyboardShortcut("j")
            }
        }
    }
}
