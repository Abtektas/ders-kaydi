// Drives the finished app the way a person would, through the accessibility interface, next to a lesson-like page.
// The page has small text to judge sharpness, and a square that flashes together with a beep to judge sync.
// Usage: e2e [--update] <app executable> <output folder> [<folder with the updates>], while "e2e --page" shows the page. The page has to be a program of its
// own, opened by macOS: ScreenCaptureKit counts a program and the ones it started as one when it leaves out our strip.
import AppKit
import AVFoundation

let isPage = CommandLine.arguments.contains("--page")
let isUpdate = CommandLine.arguments.contains("--update")
let given = CommandLine.arguments.dropFirst().filter { !$0.hasPrefix("--") }
let exe = isPage ? "" : given[0], out = isPage ? "" : given[1]
let videos = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Movies/Lesson Recordings")
var failures = 0

func check(_ name: String, _ ok: Bool, _ detail: String) {
    print("\(ok ? "PASS" : "FAIL")  \(name): \(detail)")
    if !ok { failures += 1 }
}
func die(_ why: String) -> Never { print("FAIL  \(why)"); screenshot("failure"); if let app { shell("/usr/bin/sample", ["\(app.processIdentifier)", "2", "-file", "\(out)/sample.txt"]) }; app?.terminate(); exit(1) }
func shell(_ path: String, _ args: [String]) { let p = Process(); p.launchPath = path; p.arguments = args; try? p.run(); p.waitUntilExit() }
func screenshot(_ name: String) { shell("/usr/sbin/screencapture", ["-x", "\(out)/\(name).png"]) }

final class Page: NSView {
    var lit = false
    override var isFlipped: Bool { true }
    override func draw(_ dirty: NSRect) {
        NSColor.white.setFill(); bounds.fill()
        if lit { NSColor.black.setFill(); NSRect(x: 0, y: 60, width: 160, height: 160).fill() }
        for i in 0..<28 {
            ("Ders notu \(i): ğüşıöç ĞÜŞİÖÇ, f(x) = 3x² + 2x − 7, küçük yazılar okunaklı kalmalı." as NSString)
                .draw(at: NSPoint(x: 200, y: 60 + i * 22), withAttributes: [.font: NSFont.systemFont(ofSize: 13), .foregroundColor: NSColor.black])
        }
    }
}
func tone() -> Data {
    var d = Data(); let n = 9600
    func u32(_ v: Int) { withUnsafeBytes(of: UInt32(v).littleEndian) { d.append(contentsOf: $0) } }
    func u16(_ v: Int) { withUnsafeBytes(of: Int16(v).littleEndian) { d.append(contentsOf: $0) } }
    d += "RIFF".utf8; u32(36 + n * 2); d += "WAVEfmt ".utf8; u32(16); u16(1); u16(1); u32(48000); u32(96000); u16(2); u16(16)
    d += "data".utf8; u32(n * 2)
    for i in 0..<n { u16(Int(16000 * sin(Double(i) * 2 * .pi * 1000 / 48000))) }
    return d
}

var app: Process?
func launch() {
    let p = Process(); p.executableURL = URL(fileURLWithPath: exe); try! p.run(); app = p
}
func attribute(_ e: AXUIElement, _ name: String) -> AnyObject? { var v: AnyObject?; AXUIElementCopyAttributeValue(e, name as CFString, &v); return v }
func search(_ e: AXUIElement, _ id: String, _ depth: Int = 0) -> AXUIElement? {
    if attribute(e, "AXIdentifier") as? String == id { return e }
    guard depth < 14 else { return nil }
    for c in attribute(e, "AXChildren") as? [AXUIElement] ?? [] { if let f = search(c, id, depth + 1) { return f } }
    return nil
}
func find(_ id: String, _ seconds: Double = 30) -> AXUIElement {
    let root = AXUIElementCreateApplication(app!.processIdentifier), until = Date() + seconds
    while Date() < until {
        for w in attribute(root, "AXWindows") as? [AXUIElement] ?? [] { if let f = search(w, id) { return f } }
        if let kids = attribute(root, "AXChildren") as? [AXUIElement] { for w in kids where attribute(w, "AXRole") as? String == "AXWindow" { if let f = search(w, id) { return f } } }
        if !app!.isRunning { die("The app exited with code \(app!.terminationStatus)") }
        usleep(200_000)
    }
    die("'\(id)' did not appear")
}
func press(_ id: String, _ seconds: Double = 30) {
    let r = AXUIElementPerformAction(find(id, seconds), "AXPress" as CFString)
    if r != .success { die("Could not press \(id): \(r.rawValue)") }
}
/// Types through System Events, which GitHub's machines allow.
func keys(_ command: String) { shell("/usr/bin/osascript", ["-e", "tell application \"System Events\" to \(command)"]) }
func files() -> [String] { ((try? FileManager.default.contentsOfDirectory(atPath: videos.path)) ?? []).filter { $0.hasSuffix(".mp4") }.sorted() }

func has(_ id: String, _ root: AXUIElement) -> Bool { (attribute(root, "AXWindows") as? [AXUIElement] ?? []).contains { search($0, id) != nil } }

/// An installed version 0.0.1 meets a false update, a damaged one and a good one.
func runUpdate() {
    let files = FileManager.default, offers = given[2], bundle = String(exe.dropLast("/Contents/MacOS/Lectsave".count))
    let place = (bundle as NSString).deletingLastPathComponent
    func offer(_ text: String, _ program: String) {
        for (from, to) in [(text, "latest/download/update.txt"), (program, "download/v0.0.2/Lectsave-mac.zip")] {
            try? files.removeItem(atPath: "\(offers)/site/\(to)")
            try! files.copyItem(atPath: "\(offers)/\(from)", toPath: "\(offers)/site/\(to)")
        }
    }
    func version() -> String { NSDictionary(contentsOfFile: "\(bundle)/Contents/Info.plist")?["CFBundleShortVersionString"] as? String ?? "none" }
    func inPlace() -> String { ((try? files.contentsOfDirectory(atPath: place)) ?? []).joined(separator: " | ") }

    offer("wrong.txt", "Lectsave-mac.zip")
    launch(); _ = find("StartButton", 60); sleep(5)
    let asked = (try? String(contentsOfFile: "\(out)/server.txt", encoding: .utf8))?.contains("update.txt") == true
    check("A wrong signature is not offered", asked && !has("UpdateButton", AXUIElementCreateApplication(app!.processIdentifier)), "asked for updates: \(asked)")
    app!.terminate(); sleep(2)

    offer("good.txt", "damaged")
    launch(); _ = find("UpdateButton", 60); sleep(1); screenshot("ui-update"); press("UpdateButton"); sleep(4)
    screenshot("ui-update-damaged"); keys("key code 36"); sleep(2)
    check("A damaged download changes nothing", version() == "0.0.1" && inPlace() == "Lectsave.app" && app!.isRunning, "\(version()), \(inPlace())")

    offer("good.txt", "Lectsave-mac.zip")
    press("UpdateButton")
    let until = Date() + 40
    var new: NSRunningApplication?
    while Date() < until, new == nil {
        usleep(300_000)
        if !app!.isRunning { new = NSRunningApplication.runningApplications(withBundleIdentifier: "io.github.abtektas.lectsave").first }
    }
    sleep(4); screenshot("ui-updated")
    guard let new else { die("The new version did not open. In place: \(version())") }
    let root = AXUIElementCreateApplication(new.processIdentifier)
    check("The new version opens by itself", version() == "0.0.2" && has("StartButton", root) && has("UpdateText", root), version())
    check("It offers no update any more", !has("UpdateButton", root), "")
    check("The old version is gone", inPlace() == "Lectsave.app", inPlace())
    new.terminate(); sleep(1)
    exit(failures == 0 ? 0 : 1)
}

func run() {
    print("Screen capture allowed: \(CGPreflightScreenCaptureAccess()), accessibility: \(AXIsProcessTrusted()), microphone: \(AVCaptureDevice.authorizationStatus(for: .audio).rawValue)")
    print("Screen: \(NSScreen.main!.frame) x\(NSScreen.main!.backingScaleFactor), microphones: \(AVCaptureDevice.DiscoverySession(deviceTypes: [.microphone, .external], mediaType: .audio, position: .unspecified).devices.map(\.localizedName))")
    launch()
    _ = find("StartButton", 60); sleep(2); screenshot("ui-main")
    CGWarpMouseCursorPosition(CGPoint(x: 600, y: 300))
    press("StartButton"); _ = find("StopButton", 40)
    sleep(5); press("LaserButton"); sleep(2); screenshot("ui-recording"); sleep(25)
    press("PauseButton"); sleep(5); press("PauseButton"); sleep(8)
    press("StopButton"); _ = find("NameBox", 60); sleep(1); screenshot("ui-done")

    // The name box has the focus and its text is selected.
    try? FileManager.default.copyItem(at: videos.appendingPathComponent(files()[0]), to: URL(fileURLWithPath: "\(out)/recording.mp4"))
    try! "x".write(to: videos.appendingPathComponent("Lesson 3- T.mp4"), atomically: true, encoding: .utf8)
    keys("keystroke \"Lesson 3: T\""); usleep(500_000); screenshot("ui-typing")
    keys("key code 36"); _ = find("NameConfirmation", 2.5); screenshot("ui-named")
    _ = find("RenameButton", 6); screenshot("ui-named-later")
    check("Name is saved, existing file is kept", files().contains("Lesson 3- T (2).mp4") && files().count == 2, files().joined(separator: " | "))

    // An interrupted lesson must survive.
    // From here on in Turkish. The choice has to survive a restart, and the videos have to stay in one folder.
    press("LanguageButton"); sleep(1); screenshot("ui-turkish")

    // The first one had only the computer's sound. This one hears the beeps through the microphone.
    app!.terminate(); sleep(2)
    shell("/opt/homebrew/bin/SwitchAudioSource", ["-t", "input", "-s", "BlackHole 2ch"])
    launch(); _ = find("StartButton", 60); sleep(1); press("ComputerSoundSwitch"); sleep(1); screenshot("ui-microphone")
    press("StartButton"); _ = find("StopButton", 40); sleep(15)
    kill(app!.processIdentifier, SIGKILL); sleep(1)
    check("Interrupted file is kept, in Turkish", files().contains { $0.hasPrefix("Ders 20") && $0.contains("tamamlanmadı") }, files().joined(separator: " | "))
    launch(); _ = find("PlayButton", 60); sleep(1); screenshot("ui-repaired")
    let repaired = files().first { $0.hasPrefix("Ders 20") } ?? ""
    let length = AVURLAsset(url: videos.appendingPathComponent(repaired)).duration.seconds
    check("Interrupted lesson is repaired", length > 8 && !files().contains { $0.contains("tamamlanmadı") }, "\(repaired), \(length) s")
    try? FileManager.default.copyItem(at: videos.appendingPathComponent(repaired), to: URL(fileURLWithPath: "\(out)/microphone.mp4"))
    app!.terminate(); sleep(2)
    check("Closes", !app!.isRunning, "after a normal quit")
    exit(failures == 0 ? 0 : 1)
}

setbuf(stdout, nil)
if !isPage {
    Thread.detachNewThread(isUpdate ? runUpdate : run)
    RunLoop.main.run()
}
let ns = NSApplication.shared
ns.setActivationPolicy(.regular)
let window = NSWindow(contentRect: NSScreen.main!.frame, styleMask: .borderless, backing: .buffered, defer: false)
let page = Page(); window.contentView = page; window.orderFrontRegardless()
let player = try! AVAudioPlayer(data: tone()); player.prepareToPlay()
// The beep is scheduled ahead, because a player takes a while to start. The square follows at the same moment.
func light(_ on: Bool, at seconds: Double) {
    DispatchQueue.main.asyncAfter(deadline: .now() + seconds) { page.lit = on; page.display() }
}
Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { _ in
    player.stop()
    player.currentTime = 0
    player.prepareToPlay()
    player.play(atTime: player.deviceCurrentTime + 0.5)
    light(true, at: 0.5)
    light(false, at: 0.7)
}
ns.run()
