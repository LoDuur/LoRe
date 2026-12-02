import Foundation
import Observation

@MainActor
@Observable
final class EngineController {
    enum State: Equatable {
        case stopped
        case starting
        case running
        case failed(String)
    }

    static let port = 38073
    private static let readyTimeout: Duration = .seconds(8)
    private static let statusInterval: Duration = .seconds(2)

    private(set) var state: State = .stopped
    private(set) var version = ""
    private(set) var isBusy = false
    private(set) var accounts: [AccountSummary] = []
    private(set) var pluginLatest: PluginLatest?
    let log = LogStore()

    private var pendingOutput = Data()
    private var lastLogLine: String { log.entries.last?.message ?? "" }

    private var process: Process?
    private var statusTask: Task<Void, Never>?
    private let controlToken = UUID().uuidString + UUID().uuidString
    private let decoder: JSONDecoder = {
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .secondsSince1970
        return decoder
    }()
    private let session: URLSession = {
        let configuration = URLSessionConfiguration.ephemeral
        configuration.timeoutIntervalForRequest = 60
        return URLSession(configuration: configuration)
    }()

    func start() async {
        guard state != .starting, state != .running else { return }
        state = .starting

        do {
            try launchProcess()
            try await waitUntilReady()
            state = .running
            await restoreAccounts()
            startStatusPolling()
            pluginLatest = try? await get("/plugin/latest?current=0.0.0", authorized: false)
        } catch {
            stop()
            state = .failed(error.localizedDescription)
            log.append(.error, error.localizedDescription)
        }
    }

    func stop() {
        statusTask?.cancel()
        statusTask = nil
        process?.terminationHandler = nil
        process?.terminate()
        process = nil
        state = .stopped
    }

    func addAccount(cookie: String, apiKey: String) async throws {
        let body = ["cookie": cookie, "apiKey": apiKey]
        let added: AccountSummary = try await send("POST", "/control/accounts", body: body)
        try KeychainAccountStore.save(StoredAccount(userId: added.userId, cookie: cookie, apiKey: apiKey))
        await refreshStatus()
    }

    func removeAccount(_ account: AccountSummary) async throws {
        let _: [AccountSummary] = try await send("DELETE", "/control/accounts/\(account.userId)", body: Optional<String>.none)
        try KeychainAccountStore.delete(userId: account.userId)
        await refreshStatus()
    }

    func setActive(_ account: AccountSummary) async throws {
        let _: [AccountSummary] = try await send("POST", "/control/active", body: ["userId": account.userId])
        await refreshStatus()
    }

    func refreshAudioQuota(_ account: AccountSummary) async throws {
        let _: [AccountSummary] = try await send("POST", "/control/accounts/\(account.userId)/audio-quota", body: Optional<String>.none)
        await refreshStatus()
    }

    func installLatestPlugin() async throws -> String {
        let result: PluginInstallResult = try await send("POST", "/plugin/update", body: Optional<String>.none, authorized: false)
        return result.installed
    }

    private func launchProcess() throws {
        guard let engineURL = Bundle.main.url(forAuxiliaryExecutable: "lospoof-engine") else {
            throw EngineError.binaryMissing
        }

        let workingDirectory = try FileManager.default
            .url(for: .applicationSupportDirectory, in: .userDomainMask, appropriateFor: nil, create: true)
            .appendingPathComponent("LoSpoof", isDirectory: true)
        try FileManager.default.createDirectory(at: workingDirectory, withIntermediateDirectories: true)

        let newProcess = Process()
        newProcess.executableURL = engineURL
        newProcess.currentDirectoryURL = workingDirectory
        var environment = ProcessInfo.processInfo.environment
        environment["LOSPOOF_CONTROL_TOKEN"] = controlToken
        environment["LOSPOOF_PORT"] = String(Self.port)
        newProcess.environment = environment

        let outputPipe = Pipe()
        newProcess.standardOutput = outputPipe
        newProcess.standardError = outputPipe
        outputPipe.fileHandleForReading.readabilityHandler = { [weak self] handle in
            let data = handle.availableData
            guard !data.isEmpty else { return }
            DispatchQueue.main.async {
                MainActor.assumeIsolated { self?.consumeOutput(data) }
            }
        }

        newProcess.terminationHandler = { [weak self] _ in
            outputPipe.fileHandleForReading.readabilityHandler = nil
            Task { @MainActor in
                guard let self, self.process != nil else { return }
                self.statusTask?.cancel()
                self.process = nil
                self.state = .failed(self.lastLogLine.isEmpty ? "The LoSpoof engine stopped." : self.lastLogLine)
                self.log.append(.error, "The LoSpoof engine stopped.")
            }
        }

        try newProcess.run()
        process = newProcess
    }

    private func consumeOutput(_ data: Data) {
        pendingOutput.append(data)
        while let newlineIndex = pendingOutput.firstIndex(of: UInt8(ascii: "\n")) {
            let lineData = pendingOutput[pendingOutput.startIndex..<newlineIndex]
            log.appendEngineLine(String(decoding: lineData, as: UTF8.self))
            pendingOutput.removeSubrange(pendingOutput.startIndex...newlineIndex)
        }
    }

    private func waitUntilReady() async throws {
        let deadline = ContinuousClock.now + Self.readyTimeout
        while ContinuousClock.now < deadline {
            guard process?.isRunning == true else { break }
            if let status: EngineStatus = try? await get("/control/status") {
                apply(status)
                return
            }
            try await Task.sleep(for: .milliseconds(200))
        }
        throw EngineError.startTimedOut(lastLogLine)
    }

    private func restoreAccounts() async {
        let stored: [StoredAccount]
        do {
            stored = try KeychainAccountStore.loadAll()
        } catch {
            log.append(.error, error.localizedDescription)
            return
        }

        for account in stored {
            do {
                let body = ["cookie": account.cookie, "apiKey": account.apiKey]
                let _: AccountSummary = try await send("POST", "/control/accounts", body: body)
            } catch {
                log.append(.error, "Account \(account.userId): \(error.localizedDescription)")
            }
        }
        await refreshStatus()
    }

    private func startStatusPolling() {
        statusTask?.cancel()
        statusTask = Task { [weak self] in
            while !Task.isCancelled {
                try? await Task.sleep(for: Self.statusInterval)
                await self?.refreshStatus()
            }
        }
    }

    private func refreshStatus() async {
        guard let status: EngineStatus = try? await get("/control/status") else { return }
        apply(status)
    }

    private func apply(_ status: EngineStatus) {
        version = status.version
        if status.isBusy != isBusy {
            log.setRunning(status.isBusy)
        }
        isBusy = status.isBusy
        accounts = status.accounts
    }

    private func get<Response: Decodable>(_ path: String, authorized: Bool = true) async throws -> Response {
        try await send("GET", path, body: Optional<String>.none, authorized: authorized)
    }

    private func send<Body: Encodable, Response: Decodable>(
        _ method: String,
        _ path: String,
        body: Body?,
        authorized: Bool = true
    ) async throws -> Response {
        guard process?.isRunning == true, let url = URL(string: "http://127.0.0.1:\(Self.port)\(path)") else {
            throw EngineError.notRunning
        }

        var request = URLRequest(url: url)
        request.httpMethod = method
        if authorized {
            request.setValue(controlToken, forHTTPHeaderField: "X-LoSpoof-Token")
        }
        if let body {
            request.setValue("application/json", forHTTPHeaderField: "Content-Type")
            request.httpBody = try JSONEncoder().encode(body)
        }

        let (data, response) = try await session.data(for: request)
        let statusCode = (response as? HTTPURLResponse)?.statusCode ?? 0
        guard (200..<300).contains(statusCode) else {
            let message = (try? decoder.decode(EngineErrorBody.self, from: data))?.error
                ?? HTTPURLResponse.localizedString(forStatusCode: statusCode)
            throw EngineError.server(status: statusCode, message: message)
        }
        return try decoder.decode(Response.self, from: data)
    }
}
