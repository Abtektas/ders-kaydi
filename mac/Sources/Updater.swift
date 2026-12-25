import CryptoKit
import Foundation
import Security

/// Replaces the app with a newer release when the user asks for it.
///
/// Where an update comes from is not enough to trust it. Each release has a file update.txt with its version and the
/// SHA-256 of the programs, signed with a key that is not on GitHub (see build/release.sh). Only newer versions are
/// accepted, so nobody can bring back an old one with a known hole.
struct Update {
    let version: String
    private let hash: String

    static let currentVersion = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? ""
    /// Tells the new version that it replaces one that has just closed.
    static let justUpdated = "--updated"

    private static let releases = Bundle.main.infoDictionary?["Releases"] as? String ?? ""
    private static let fileInRelease = "Lectsave-mac.zip"
    private static let folderPrefix = ".lectsave-update-"
    private static let app = Bundle.main.bundleURL

    private struct Problem: LocalizedError {
        let errorDescription: String?
        init(_ text: String) { errorDescription = text }
    }

    /// Returns nil if this version is the newest.
    static func find() async throws -> Update? {
        try read(String(decoding: await get("\(releases)/latest/download/update.txt"), as: UTF8.self))
    }

    private static func get(_ link: String) async throws -> Data {
        guard let url = URL(string: link) else { throw URLError(.badURL) }
        let (data, answer) = try await URLSession(configuration: .ephemeral).data(from: url)
        guard (answer as? HTTPURLResponse)?.statusCode == 200 else { throw URLError(.badServerResponse) }
        return data
    }

    private static func read(_ text: String) throws -> Update? {
        guard let mark = text.range(of: "\nsignature "),
              let signature = Data(base64Encoded: text[mark.upperBound...].trimmingCharacters(in: .whitespacesAndNewlines)),
              let file = Bundle.main.url(forResource: "update", withExtension: "cer"),
              let certificate = SecCertificateCreateWithData(nil, try Data(contentsOf: file) as CFData),
              let key = SecCertificateCopyKey(certificate) else { throw Problem("update.txt has no signature.") }
        let body = text[..<mark.lowerBound] + "\n"
        guard SecKeyVerifySignature(key, .rsaSignatureMessagePKCS1v15SHA256, Data(body.utf8) as CFData, signature as CFData, nil) else {
            throw Problem("update.txt has a wrong signature.")
        }
        let lines = body.split(separator: "\n").map { $0.split(separator: " ").map(String.init) }
        guard lines.allSatisfy({ $0.count == 2 }), lines[0][0] == "Lectsave", let new = numbers(lines[0][1]), let current = numbers(currentVersion),
              let hash = lines.dropFirst().first(where: { $0[1] == fileInRelease })?[0] else { throw Problem("update.txt cannot be read.") }
        return current.lexicographicallyPrecedes(new) ? Update(version: lines[0][1], hash: hash) : nil
    }

    private static func numbers(_ version: String) -> [Int]? {
        let parts = version.split(separator: ".", omittingEmptySubsequences: false).map { Int($0) }
        return parts.count == 3 && !parts.contains(nil) ? parts.compactMap { $0 } : nil
    }

    /// Puts the new version in the place of this one. If anything fails, the old one stays.
    func install() async throws {
        // macOS runs a download from a hidden folder that nobody can change, until someone moves the app.
        guard !Self.app.path.contains("/AppTranslocation/") else {
            throw Problem(T("Move Lectsave to the Applications folder first, then open it from there.", "Önce Lectsave'i Uygulamalar klasörüne taşıyın, sonra oradan açın."))
        }
        let zip = try await Self.get("\(Self.releases)/download/v\(version)/\(Self.fileInRelease)")
        guard SHA256.hash(data: zip).map({ String(format: "%02x", $0) }).joined() == hash else {
            throw Problem(T("The download is damaged.", "İndirilen dosya bozuk."))
        }
        try await Task.detached { try replace(with: zip) }.value
    }

    private func replace(with zip: Data) throws {
        let files = FileManager.default
        // In the same folder, because only there is a move one single step.
        let folder = Self.app.deletingLastPathComponent().appendingPathComponent(Self.folderPrefix + UUID().uuidString)
        let packed = folder.appendingPathComponent(Self.fileInRelease), old = folder.appendingPathComponent("old.app")
        let fresh = folder.appendingPathComponent("Lectsave.app")
        try files.createDirectory(at: folder, withIntermediateDirectories: false)
        // Never while it holds the only copy of this app. The old one goes at the next start.
        defer { if !files.fileExists(atPath: old.path) { try? files.removeItem(at: folder) } }
        try zip.write(to: packed)
        _ = try Self.output("/usr/bin/ditto", ["-x", "-k", packed.path, folder.path])
        // Shows that it can run here, before it replaces an app that does.
        guard try Self.output(fresh.appendingPathComponent("Contents/MacOS/Lectsave").path, ["--version"]) == version else {
            throw Problem(T("The new version does not run on this computer.", "Yeni sürüm bu bilgisayarda çalışmıyor."))
        }
        try files.moveItem(at: Self.app, to: old)
        do {
            try files.moveItem(at: fresh, to: Self.app)
        } catch {
            try files.moveItem(at: old, to: Self.app)
            throw error
        }
    }

    private static func output(_ program: String, _ arguments: [String]) throws -> String {
        let process = Process(), pipe = Pipe()
        process.executableURL = URL(fileURLWithPath: program)
        process.arguments = arguments
        process.standardOutput = pipe
        try process.run()
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        return String(decoding: data, as: UTF8.self)
    }

    /// Opens the app again as soon as this process has ended. macOS allows only one copy at a time.
    static func openAgainAfterQuitting() throws {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/bin/sh")
        process.arguments = ["-c", "while kill -0 \"$1\" 2>/dev/null; do sleep 0.2; done; open \"$2\" --args \(justUpdated)",
                             "sh", String(getpid()), app.path]
        try process.run()
    }

    /// Deletes what an update left behind.
    static func removeOldVersion() {
        let files = FileManager.default, place = app.deletingLastPathComponent()
        for name in (try? files.contentsOfDirectory(atPath: place.path)) ?? [] where name.hasPrefix(folderPrefix) {
            try? files.removeItem(at: place.appendingPathComponent(name))
        }
    }
}
