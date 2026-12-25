// Drives the finished app the way a person would, through the accessibility interface, next to a lesson-like page.
// The page has small text to judge sharpness, and a square that flashes together with a beep to judge sync.
// Usage: e2e <app executable> <output folder>
import AppKit
import AVFoundation

let exe = CommandLine.arguments[1], out = CommandLine.arguments[2]
let videos = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Movies/Ders Kayıtları")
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
func type(_ text: String) {
    for c in text { var u = Array(String(c).utf16); for down in [true, false] {
        let e = CGEvent(keyboardEventSource: nil, virtualKey: 0, keyDown: down)!; e.keyboardSetUnicodeString(stringLength: u.count, unicodeString: &u); e.post(tap: .cghidEventTap); usleep(15000) } }
}
func key(_ code: CGKeyCode) { for down in [true, false] { CGEvent(keyboardEventSource: nil, virtualKey: code, keyDown: down)!.post(tap: .cghidEventTap); usleep(20000) } }
func files() -> [String] { ((try? FileManager.default.contentsOfDirectory(atPath: videos.path)) ?? []).filter { $0.hasSuffix(".mp4") }.sorted() }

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
    try! "x".write(to: videos.appendingPathComponent("Ders 3- Türev.mp4"), atomically: true, encoding: .utf8)
    key(0x7C); usleep(200_000)
    AXUIElementSetAttributeValue(find("NameBox"), "AXFocused" as CFString, true as CFTypeRef); usleep(300_000)
    AXUIElementSetAttributeValue(find("NameBox"), "AXSelectedTextRange" as CFString, { var r = CFRange(location: 0, length: 500); return AXValueCreate(.cfRange, &r)! }())
    let cmdA = CGEvent(keyboardEventSource: nil, virtualKey: 0, keyDown: true)!; cmdA.flags = .maskCommand; cmdA.post(tap: .cghidEventTap); usleep(200_000)
    type("Ders 3: Türev"); key(0x24); sleep(2); screenshot("ui-named")
    check("Name is saved, existing file is kept", files().contains("Ders 3- Türev (2).mp4") && files().count == 2, files().joined(separator: " | "))
    try? FileManager.default.copyItem(at: videos.appendingPathComponent("Ders 3- Türev (2).mp4"), to: URL(fileURLWithPath: "\(out)/recording.mp4"))

    // An interrupted lesson must survive.
    press("StartButton"); _ = find("StopButton", 40); sleep(15)
    kill(app!.processIdentifier, SIGKILL); sleep(1)
    check("Interrupted file is kept", files().contains { $0.contains("tamamlanmadı") }, files().joined(separator: " | "))
    launch(); _ = find("PlayButton", 60); sleep(1); screenshot("ui-repaired")
    let repaired = files().first { $0.hasPrefix("Ders 20") } ?? ""
    let length = AVURLAsset(url: videos.appendingPathComponent(repaired)).duration.seconds
    check("Interrupted lesson is repaired", length > 8 && !files().contains { $0.contains("tamamlanmadı") }, "\(repaired), \(length) s")
    app!.terminate(); sleep(2)
    check("Closes", !app!.isRunning, "after a normal quit")
    exit(failures == 0 ? 0 : 1)
}

setbuf(stdout, nil)
let ns = NSApplication.shared
ns.setActivationPolicy(.regular)
let window = NSWindow(contentRect: NSScreen.main!.frame, styleMask: .borderless, backing: .buffered, defer: false)
let page = Page(); window.contentView = page; window.orderFrontRegardless()
let player = try! AVAudioPlayer(data: tone()); player.prepareToPlay()
var ticks = 0
Timer.scheduledTimer(withTimeInterval: 0.1, repeats: true) { _ in
    ticks += 1
    let now = ticks % 20 < 2
    if now && !page.lit { player.currentTime = 0; player.play() }
    if now != page.lit { page.lit = now; page.needsDisplay = true }
}
Thread.detachNewThread(run)
ns.run()
