import AVFoundation

/// The folder with the finished videos, and what their files are called.
enum Videos {
    static let folder = FileManager.default.urls(for: .moviesDirectory, in: .userDomainMask)[0]
        .appendingPathComponent("Ders Kayıtları", isDirectory: true)

    /// Marks a video that is still being recorded. One that is left over belongs to an interrupted lesson.
    private static let unfinished = " (tamamlanmadı)"

    // The first ones are not allowed on Windows, where the students may open the file.
    private static let notAllowed = CharacterSet(charactersIn: "<>:\"/\\|?*").union(.controlCharacters)

    static func newRecording() throws -> URL {
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let format = DateFormatter()
        format.locale = Locale(identifier: "en_US_POSIX")
        format.dateFormat = "yyyy-MM-dd HH.mm.ss"
        return freeName(folder.appendingPathComponent("Ders \(format.string(from: Date()))\(unfinished)"))
    }

    static func interrupted() -> [URL] {
        let files = (try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: nil)) ?? []
        return files.filter { $0.pathExtension == "mp4" && $0.baseName.contains(unfinished) }
    }

    /// Takes the mark off a recording. Returns its new place.
    static func finish(_ recording: URL) throws -> URL {
        try rename(recording, to: recording.baseName.replacingOccurrences(of: unfinished, with: ""))
    }

    /// Gives a video the name the user typed. Characters that are not allowed become "-", an empty name changes
    /// nothing, and an existing file is never overwritten.
    static func rename(_ video: URL, to typed: String) throws -> URL {
        var name = typed.trimmingCharacters(in: .whitespacesAndNewlines)
        if name.lowercased().hasSuffix(".mp4") { name.removeLast(4) }
        name = name.components(separatedBy: notAllowed).joined(separator: "-")
            .trimmingCharacters(in: CharacterSet(charactersIn: " ."))
        if name.isEmpty || name == video.baseName { return video }

        let wanted = video.deletingLastPathComponent().appendingPathComponent(name)
        // The file itself does not count as taken when only capital letters change.
        let onlyCase = name.lowercased() == video.baseName.lowercased()
        let target = onlyCase ? wanted.appendingPathExtension("mp4") : freeName(wanted)
        try FileManager.default.moveItem(at: video, to: target)
        return target
    }

    /// Adds a number when a file with this name already exists.
    static func freeName(_ withoutExtension: URL) -> URL {
        var url = withoutExtension.appendingPathExtension("mp4")
        var number = 2
        while FileManager.default.fileExists(atPath: url.path) {
            url = withoutExtension.deletingLastPathComponent()
                .appendingPathComponent("\(withoutExtension.lastPathComponent) (\(number))").appendingPathExtension("mp4")
            number += 1
        }
        return url
    }

    /// Returns nil when the file is not a playable video.
    static func isH265(_ video: URL) async -> Bool? {
        guard let track = try? await AVURLAsset(url: video).loadTracks(withMediaType: .video).first,
              let format = try? await track.load(.formatDescriptions).first else { return nil }
        return format.mediaSubType == .hevc
    }
}

extension URL {
    var baseName: String { deletingPathExtension().lastPathComponent }
}
