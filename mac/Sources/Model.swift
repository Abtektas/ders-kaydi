import AVFoundation
import SwiftUI

struct Choice: Identifiable, Hashable {
    let id: String, name: String
}

@MainActor
final class Model: ObservableObject {
    /// What stands in the place of the file name: the box, for a moment that it was saved, and then the name itself.
    enum NamePart { case editor, confirmation, saved }
    enum Phase { case idle, starting, recording, finishing, converting, updating }

    @Published private(set) var phase = Phase.idle
    @Published private(set) var screens: [Choice] = []
    @Published private(set) var microphones: [Choice] = []
    @Published var screen = ""
    @Published var microphone = ""
    @Published var useMicrophone = true
    @Published var useComputerSound = true
    @Published var laserAtStart = false

    @Published private(set) var progress: Double?
    @Published private(set) var result: URL?
    @Published private(set) var resultText = ""
    private var resultMessage: () -> String = { "" }
    @Published var name = ""
    @Published private(set) var nameProblem = false
    @Published private(set) var namePart = NamePart.editor
    private var confirmation: Timer?

    @Published private(set) var update: Update?
    let justUpdated = CommandLine.arguments.contains(Update.justUpdated)

    // While recording
    @Published private(set) var clock = "00:00"
    @Published private(set) var level = 0.0
    @Published private(set) var warning: String?
    @Published private(set) var isPaused = false
    @Published private(set) var isPausing = false
    @Published private(set) var laserOn = false

    private var recorder: LessonRecorder?
    private var recordingFile: URL?
    private var strip: Strip?
    private let laser = LaserPointer()
    private var hotKey: HotKey?
    private var timer: Timer?
    private var awake: NSObjectProtocol?
    private var lastSound = Date(), lastPicture = Date()
    private var export: AVAssetExportSession?
    private var work: Task<Void, Never>?

    init() {
        refreshDevices()
        let changes = [AVCaptureDevice.wasConnectedNotification, AVCaptureDevice.wasDisconnectedNotification,
                       NSApplication.didChangeScreenParametersNotification, NSApplication.didBecomeActiveNotification]
        for change in changes {
            NotificationCenter.default.addObserver(forName: change, object: nil, queue: .main) { [weak self] _ in
                MainActor.assumeIsolated { self?.refreshDevices() }
            }
        }
    }

    var busyText: String {
        switch phase {
        case .starting: T("Starting…", "Kayıt başlıyor…")
        case .finishing: T("Preparing the video…", "Video hazırlanıyor…")
        case .converting: progress.map { T("Converting the video… \(Int($0 * 100))%", "Video dönüştürülüyor… %\(Int($0 * 100))") } ?? T("Checking the video…", "Video inceleniyor…")
        case .updating: T("Downloading the new version…", "Yeni sürüm indiriliyor…")
        case .idle, .recording: ""
        }
    }

    private func refreshDevices() {
        screens = NSScreen.screens.enumerated().map { Choice(id: String($1.displayID), name: "\($0 + 1). \($1.localizedName)") }
        if !screens.contains(where: { $0.id == screen }) { screen = screens.first?.id ?? "" }
        let found = AVCaptureDevice.DiscoverySession(deviceTypes: [.microphone, .external], mediaType: .audio, position: .unspecified)
        microphones = found.devices.map { Choice(id: $0.uniqueID, name: $0.localizedName) }
        if !microphones.contains(where: { $0.id == microphone }) {
            let usual = AVCaptureDevice.default(for: .audio)?.uniqueID
            microphone = microphones.first { $0.id == usual }?.id ?? microphones.first?.id ?? ""
        }
    }

    // MARK: - Recording

    func start() {
        guard phase == .idle else { return }
        saveName()
        refreshDevices()
        run(.starting) { await self.startRecording() }
    }

    private func startRecording() async {
        let microphoneID = useMicrophone && !microphone.isEmpty ? microphone : nil
        guard await hasPermissions(microphone: microphoneID != nil), hasSpace(), let display = UInt32(screen) else { return }

        let window = mainWindow
        result = nil
        window?.orderOut(nil)
        let strip = Strip(model: self)
        var recorder: LessonRecorder?
        do {
            let file = try Videos.newRecording()
            let new = try LessonRecorder(file: file, displayID: display, microphoneID: microphoneID,
                                         computerSound: useComputerSound, hiddenWindow: CGWindowID(strip.windowNumber))
            recorder = new
            new.onEnded = { [weak self] in Task { @MainActor in self?.stop() } }
            try await new.start()
            (self.recorder, self.strip, recordingFile) = (new, strip, file)
        } catch {
            await recorder?.cancel()
            strip.close()
            window?.makeKeyAndOrderFront(nil)
            showError(T("Recording could not start.", "Kayıt başlatılamadı."), error.localizedDescription)
            return
        }

        awake = ProcessInfo.processInfo.beginActivity(options: [.idleDisplaySleepDisabled, .userInitiated], reason: "Recording a lesson")
        (isPaused, warning, clock, lastSound, lastPicture) = (false, nil, "00:00", Date(), Date())
        phase = .recording
        setLaser(laserAtStart)
        hotKey = HotKey { [weak self] in self?.toggleLaser() }
        timer = Timer.scheduledTimer(withTimeInterval: 0.1, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.refreshStrip() }
        }
    }

    func stop() {
        guard phase == .recording else { return }
        run(.finishing) { await self.finishRecording() }
    }

    private func finishRecording() async {
        guard let recorder, let recordingFile else { return }
        timer?.invalidate()
        setLaser(false)
        hotKey = nil
        strip?.close()
        mainWindow?.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
        do {
            try await recorder.finish()
            show(try Videos.finish(recordingFile), { T("The video is ready", "Video hazır") })
        } catch {
            // What was written stays playable.
            showError(T("The recording ended unexpectedly. The video up to that moment was kept.", "Kayıt beklenmedik şekilde bitti. O ana kadarki video saklandı."), error.localizedDescription)
            await repair([recordingFile])
        }
        (self.recorder, strip) = (nil, nil)
        if let awake { ProcessInfo.processInfo.endActivity(awake) }
        awake = nil
    }

    func togglePause() {
        guard let recorder, !isPausing else { return }
        if isPaused {
            recorder.resume()
            isPaused = false
            return
        }
        (isPaused, isPausing) = (true, true)
        Task {
            await recorder.pause()
            isPausing = false
        }
    }

    func toggleLaser() { setLaser(!laserOn) }

    private func setLaser(_ on: Bool) {
        laserOn = on
        laser.setVisible(on)
    }

    private func refreshStrip() {
        guard let status = recorder?.status() else { return }
        let seconds = Int(status.elapsed)
        clock = seconds >= 3600 ? String(format: "%d:%02d:%02d", seconds / 3600, seconds / 60 % 60, seconds % 60)
            : String(format: "%02d:%02d", seconds / 60, seconds % 60)
        // Loudness is perceived on a curve. The root makes quiet speech visible on the bar.
        level = Double(status.microphonePeak).squareRoot()
        // A working microphone always picks up some noise. Total silence means it is muted, unplugged or blocked.
        if status.microphonePeak > 0.0005 || isPaused || !recordsMicrophone { lastSound = Date() }
        if status.seesScreen || isPaused { lastPicture = Date() }
        warning = lastPicture.timeIntervalSinceNow < -4 ? T("macOS does not allow recording the screen right now. Recording will continue by itself.", "macOS şu an ekranı kaydettirmiyor. Kayıt kendiliğinden devam edecek.")
            : lastSound.timeIntervalSinceNow < -6 ? T("The microphone is silent. Check that it is connected and switched on.", "Mikrofondan ses gelmiyor. Mikrofonun takılı ve açık olduğuna bakın.")
            : nil
    }

    var recordsMicrophone: Bool { useMicrophone && !microphone.isEmpty }

    private func hasPermissions(microphone: Bool) async -> Bool {
        if microphone, !(await AVCaptureDevice.requestAccess(for: .audio)) {
            openSettings("Privacy_Microphone", T("Lectsave is not allowed to use the microphone.", "Mikrofon izni kapalı."),
                         T("Turn on the switch next to Lectsave in the settings. To record without a microphone, turn off the Microphone option.", "Açılan ayarlarda Lectsave'in yanındaki düğmeyi açın. Mikrofonsuz kaydetmek için Mikrofon seçeneğini kapatın."))
            return false
        }
        if !CGPreflightScreenCaptureAccess() {
            CGRequestScreenCaptureAccess()
            openSettings("Privacy_ScreenCapture", T("Lectsave needs your permission to record the screen.", "Ekranı kaydetmek için izniniz gerekiyor."),
                         T("Turn on the switch next to Lectsave in the settings. Then quit Lectsave and open it again. You only do this once.", "Bu izin bir kez verilir. Açılan ayarlarda Lectsave'in yanındaki düğmeyi açın, sonra programı kapatıp yeniden açın."))
            return false
        }
        return true
    }

    private func openSettings(_ page: String, _ what: String, _ how: String) {
        if ask(what, detail: how, yes: T("Open settings", "Ayarları aç"), no: T("Cancel", "Vazgeç")) {
            NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?\(page)")!)
        }
    }

    private func hasSpace() -> Bool {
        let home = FileManager.default.homeDirectoryForCurrentUser
        let free = try? home.resourceValues(forKeys: [.volumeAvailableCapacityForImportantUsageKey]).volumeAvailableCapacityForImportantUsage
        return (free ?? .max) > 5 << 30
            || ask(T("The disk is almost full.", "Bilgisayarda az yer kalmış."), detail: T("A long lesson may not fit. Start anyway?", "Uzun bir ders sığmayabilir. Yine de başlansın mı?"), yes: T("Start", "Başla"), no: T("Cancel", "Vazgeç"))
    }

    // MARK: - Finished videos

    func repairInterrupted() async {
        guard phase == .idle else { return }
        await repair(Videos.interrupted())
    }

    private func repair(_ files: [URL]) async {
        for file in files where await Videos.isH265(file) != nil {
            if let video = try? Videos.finish(file) { show(video, { T("An interrupted recording was saved", "Yarım kalan kayıt kurtarıldı") }) }
        }
    }

    private func show(_ video: URL, _ message: @escaping () -> String) {
        result = video
        resultMessage = message
        updateResultText()
        editName()
    }

    func editName() {
        confirmation?.invalidate()
        name = result?.baseName ?? ""
        nameProblem = false
        namePart = .editor
    }

    private func updateResultText() {
        guard let result else { return }
        let size = (try? result.resourceValues(forKeys: [.fileSizeKey]).fileSize) ?? 0
        resultText = "\(resultMessage()) (\(String(format: "%.1f", Double(size) / 1_048_576)) MB)"
    }

    /// Switches between English and Turkish.
    func changeLanguage() {
        objectWillChange.send()
        Language.change(to: Language.current == .turkish ? .english : .turkish)
        updateResultText()
    }

    /// Renames the video and says so for a moment. After a failure the box stays, with the reason below it.
    /// Leaving the box also saves, but an unchanged name is only confirmed when the user asked to save it.
    func saveName(confirmAlways: Bool = false) {
        guard let video = result, namePart == .editor, confirmAlways || name != video.baseName else { return }
        do {
            result = try Videos.rename(video, to: name)
        } catch {
            nameProblem = true
            return
        }
        nameProblem = false
        namePart = .confirmation
        confirmation = Timer.scheduledTimer(withTimeInterval: 3, repeats: false) { [weak self] _ in
            MainActor.assumeIsolated { self?.namePart = .saved }
        }
    }

    func play() {
        saveName()
        if let result { NSWorkspace.shared.open(result) }
    }

    func openFolder() {
        try? FileManager.default.createDirectory(at: Videos.folder, withIntermediateDirectories: true)
        NSWorkspace.shared.open(Videos.folder)
    }

    // MARK: - Converting

    func convert() {
        guard phase == .idle else { return }
        saveName()
        let panel = NSOpenPanel()
        panel.message = T("Choose a video to convert", "Dönüştürülecek videoyu seçin")
        panel.allowedContentTypes = [.mpeg4Movie]
        panel.directoryURL = result ?? Videos.folder
        guard panel.runModal() == .OK, let input = panel.url else { return }
        progress = nil
        run(.converting) { await self.convert(input) }
    }

    private func convert(_ input: URL) async {
        guard let isH265 = await Videos.isH265(input) else {
            showError(T("The video could not be converted.", "Video dönüştürülemedi."), T("This file is not a readable video.", "Bu dosya okunabilir bir video değil."))
            return
        }
        guard ask(isH265 ? T("Make an H.264 copy that plays on every device?", "Her cihazda açılan H.264 kopyası hazırlansın mı?") : T("Make a smaller H.265 copy?", "Daha az yer kaplayan H.265 kopyası hazırlansın mı?"),
                  detail: T("This video is in \(isH265 ? "H.265" : "H.264"). The original stays.",
                            "Bu video \(isH265 ? "H.265" : "H.264") biçiminde. Asıl video silinmez."), yes: T("Make a copy", "Hazırla"), no: T("Cancel", "Vazgeç")),
              let export = AVAssetExportSession(asset: AVURLAsset(url: input), presetName: isH265
                  ? AVAssetExportPreset1920x1080 : AVAssetExportPresetHEVC1920x1080) else { return }
        let output = Videos.freeName(input.deletingLastPathComponent()
            .appendingPathComponent(input.baseName + (isH265 ? " H264" : " H265")))
        export.outputURL = output
        export.outputFileType = .mp4
        export.shouldOptimizeForNetworkUse = true
        self.export = export
        progress = 0
        let awake = ProcessInfo.processInfo.beginActivity(options: .userInitiated, reason: "Converting a video")
        let timer = Timer.scheduledTimer(withTimeInterval: 0.2, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.progress = self?.export.map { Double($0.progress) } }
        }
        await export.export()
        timer.invalidate()
        ProcessInfo.processInfo.endActivity(awake)
        self.export = nil
        if export.status == .completed {
            show(output, { T("Converted", "Dönüştürüldü") })
            return
        }
        try? FileManager.default.removeItem(at: output)
        if export.status == .failed {
            showError(T("The video could not be converted.", "Video dönüştürülemedi."), export.error?.localizedDescription ?? "")
        }
    }

    func cancelConversion() { export?.cancelExport() }

    // MARK: - Updating

    func lookForUpdate() async {
        Update.removeOldVersion()
        // Perhaps there is no internet. That is no reason to disturb a lesson.
        update = try? await Update.find()
    }

    /// Nothing can be recorded meanwhile, and the button is out of reach during a recording.
    func installUpdate() {
        guard phase == .idle, let update else { return }
        saveName()
        guard !nameProblem else { return }
        run(.updating) {
            do {
                try await update.install()
                try Update.openAgainAfterQuitting()
            } catch {
                showError(T("The update did not work. You can go on with this version.", "Güncelleme yapılamadı. Bu sürümü kullanmaya devam edebilirsiniz."), error.localizedDescription)
                return
            }
            self.phase = .idle
            NSApp.terminate(nil)
        }
    }

    // MARK: - Work in progress

    private func run(_ phase: Phase, _ action: @escaping () async -> Void) {
        self.phase = phase
        work = Task {
            await action()
            if self.phase == phase { self.phase = .idle }
        }
    }

    /// Ends whatever is going on, so that the program can close.
    func wrapUp() async {
        cancelConversion()
        await work?.value
        stop()
        await work?.value
        saveName()
    }

    var mainWindow: NSWindow? { NSApp.windows.first { $0.identifier?.rawValue.hasPrefix("main") == true } }
}

extension NSScreen {
    var displayID: CGDirectDisplayID {
        deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? CGDirectDisplayID ?? 0
    }
}
