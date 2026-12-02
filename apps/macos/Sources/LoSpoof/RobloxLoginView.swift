import SwiftUI
import WebKit

struct RobloxLoginView: NSViewRepresentable {
    static let loginURL = URL(string: "https://www.roblox.com/login")!
    static let cookieName = ".ROBLOSECURITY"

    let onCookieCaptured: @MainActor (String) -> Void

    func makeCoordinator() -> Coordinator {
        Coordinator(onCookieCaptured: onCookieCaptured)
    }

    func makeNSView(context: Context) -> WKWebView {
        let configuration = WKWebViewConfiguration()
        configuration.websiteDataStore = .nonPersistent()
        let webView = WKWebView(frame: .zero, configuration: configuration)
        webView.navigationDelegate = context.coordinator
        configuration.websiteDataStore.httpCookieStore.add(context.coordinator)
        webView.load(URLRequest(url: Self.loginURL))
        return webView
    }

    func updateNSView(_ webView: WKWebView, context: Context) {}

    static func dismantleNSView(_ webView: WKWebView, coordinator: Coordinator) {
        webView.configuration.websiteDataStore.httpCookieStore.remove(coordinator)
        webView.stopLoading()
    }

    @MainActor
    final class Coordinator: NSObject, WKNavigationDelegate, WKHTTPCookieStoreObserver {
        private let onCookieCaptured: @MainActor (String) -> Void
        private var hasCaptured = false

        init(onCookieCaptured: @escaping @MainActor (String) -> Void) {
            self.onCookieCaptured = onCookieCaptured
        }

        nonisolated func cookiesDidChange(in cookieStore: WKHTTPCookieStore) {
            Task { @MainActor in
                let cookies = await cookieStore.allCookies()
                self.capture(from: cookies)
            }
        }

        private func capture(from cookies: [HTTPCookie]) {
            guard !hasCaptured else { return }
            guard let sessionCookie = cookies.first(where: {
                $0.name == RobloxLoginView.cookieName && $0.domain.hasSuffix("roblox.com") && !$0.value.isEmpty
            }) else { return }
            hasCaptured = true
            onCookieCaptured(sessionCookie.value)
        }
    }
}
