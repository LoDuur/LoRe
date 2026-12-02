import SwiftUI

struct AddAccountSheet: View {
    enum Method: String, CaseIterable, Identifiable {
        case login = "Sign in"
        case cookie = "Cookie"

        var id: String { rawValue }
    }

    let engine: EngineController

    @Environment(\.dismiss) private var dismiss
    @State private var method: Method = .login
    @State private var cookie = ""
    @State private var apiKey = ""
    @State private var isSaving = false
    @State private var errorMessage: String?

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Picker("Method", selection: $method) {
                ForEach(Method.allCases) { Text($0.rawValue).tag($0) }
            }
            .pickerStyle(.segmented)
            .labelsHidden()
            .disabled(isSaving)

            switch method {
            case .login:
                if cookie.isEmpty {
                    RobloxLoginView { capturedCookie in
                        cookie = capturedCookie
                    }
                    .frame(minHeight: 420)
                } else {
                    Label("Signed in. Add an Open Cloud API key if you upload meshes or animations.", systemImage: "checkmark.circle.fill")
                        .foregroundStyle(.green)
                }
            case .cookie:
                SecureField(".ROBLOSECURITY cookie", text: $cookie)
                    .textFieldStyle(.roundedBorder)
            }

            SecureField("Open Cloud API key (optional)", text: $apiKey)
                .textFieldStyle(.roundedBorder)

            if let errorMessage {
                Text(errorMessage)
                    .foregroundStyle(.red)
                    .font(.callout)
            }

            HStack {
                Spacer()
                Button("Cancel", role: .cancel) { dismiss() }
                    .keyboardShortcut(.cancelAction)
                Button("Add Account") {
                    Task { await save() }
                }
                .keyboardShortcut(.defaultAction)
                .disabled(cookie.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || isSaving)
            }
        }
        .padding(20)
        .frame(width: 520)
        .onChange(of: method) { cookie = "" }
    }

    private func save() async {
        isSaving = true
        errorMessage = nil
        defer { isSaving = false }
        do {
            try await engine.addAccount(
                cookie: cookie.trimmingCharacters(in: .whitespacesAndNewlines),
                apiKey: apiKey.trimmingCharacters(in: .whitespacesAndNewlines)
            )
            dismiss()
        } catch {
            errorMessage = error.localizedDescription
        }
    }
}
