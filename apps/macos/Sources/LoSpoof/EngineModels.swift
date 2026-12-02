import Foundation

struct AccountSummary: Codable, Identifiable, Hashable, Sendable {
    let userId: Int64
    let username: String
    let displayName: String
    let hasApiKey: Bool
    let isActive: Bool
    let audioQuota: AudioQuotaStatus?

    var id: Int64 { userId }
}

struct AudioQuotaStatus: Codable, Hashable, Sendable {
    enum State: String, Codable, Sendable {
        case loading, loaded, failed, reloginNeeded
    }

    let state: State
    let used: Int
    let capacity: Int
    let resetsAt: Date?
    let error: String?

    var remaining: Int { max(capacity - used, 0) }
}

struct EngineStatus: Codable, Sendable {
    let version: String
    let isBusy: Bool
    let accounts: [AccountSummary]
}

struct PluginLatest: Codable, Sendable {
    let latest: String
    let updateAvailable: Bool
}

struct PluginInstallResult: Codable, Sendable {
    let installed: String
}

struct EngineErrorBody: Codable, Sendable {
    let error: String
}

enum EngineError: LocalizedError {
    case binaryMissing
    case notRunning
    case startTimedOut(String)
    case server(status: Int, message: String)

    var errorDescription: String? {
        switch self {
        case .binaryMissing:
            "The LoSpoof engine is missing from the app bundle."
        case .notRunning:
            "The LoSpoof engine is not running."
        case .startTimedOut(let lastLog):
            lastLog.isEmpty ? "The LoSpoof engine did not start." : "The LoSpoof engine did not start: \(lastLog)"
        case .server(_, let message):
            message
        }
    }
}
