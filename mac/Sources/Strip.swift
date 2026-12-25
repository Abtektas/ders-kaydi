import Carbon.HIToolbox
import SwiftUI

/// The small strip shown while recording. The teacher sees it, the video does not.
@MainActor
final class Strip: NSPanel {
    init(model: Model) {
        super.init(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        let content = NSHostingController(rootView: StripView(model: model))
        content.sizingOptions = .preferredContentSize
        contentViewController = content
        title = T("Recording", "Kayıt sürüyor")
        isReleasedWhenClosed = false
        isMovableByWindowBackground = true
        isOpaque = false
        backgroundColor = .clear
        hidesOnDeactivate = false
        // Also above a presentation that fills the screen.
        level = .screenSaver
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]
        setContentSize(content.view.fittingSize)
        if let area = NSScreen.main?.visibleFrame {
            setFrameOrigin(NSPoint(x: area.maxX - frame.width - 16, y: area.minY + 16))
        }
        orderFrontRegardless()
    }
}

private struct StripView: View {
    @ObservedObject var model: Model

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack(spacing: 12) {
                Circle().fill(model.isPaused ? .gray : .record).frame(width: 13, height: 13)
                Text(model.clock).font(.title2.weight(.semibold).monospacedDigit())
                if model.recordsMicrophone {
                    VStack(alignment: .leading, spacing: 4) {
                        Text(T("Microphone", "Mikrofon")).font(.caption).foregroundStyle(.secondary)
                        ProgressView(value: min(1, model.level)).tint(.green).frame(width: 70)
                    }
                    .help(T("This bar moves while you speak", "Siz konuşurken bu çubuk hareket eder"))
                }
                Button(T("Laser (⌃⌥L)", "Lazer (⌃⌥L)")) { model.toggleLaser() }
                    .tint(model.laserOn ? .record : nil).buttonStyle(.bordered)
                    .accessibilityIdentifier("LaserButton")
                Button { model.togglePause() } label: { Text(model.isPaused ? T("Resume", "Devam et") : T("Pause", "Duraklat")).frame(width: 70) }
                    .disabled(model.isPausing).accessibilityIdentifier("PauseButton")
                // Drawn here because macOS turns its own coloured buttons grey in a window that is not in front.
                Button { model.stop() } label: {
                    Text(T("Finish", "Kaydı bitir")).fontWeight(.semibold).foregroundStyle(.white)
                        .padding(.horizontal, 12).padding(.vertical, 6)
                        .background(Color.record, in: RoundedRectangle(cornerRadius: 7))
                }
                    .buttonStyle(.plain)
                    .accessibilityIdentifier("StopButton")
            }
            .disabled(model.phase != .recording)
            if let warning = model.warning {
                Text(warning).font(.callout.weight(.semibold)).foregroundStyle(Color.record)
            }
        }
        .controlSize(.large)
        .padding(.horizontal, 16).padding(.vertical, 12)
        .background(Color(nsColor: .windowBackgroundColor), in: RoundedRectangle(cornerRadius: 12))
        .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(.gray.opacity(0.4)))
        .fixedSize()
    }
}

/// A glowing red dot that follows the mouse. Clicks pass through it, and it shows up in the recording.
@MainActor
final class LaserPointer {
    private static let size = 44.0
    private var window: NSWindow?
    private var timer: Timer?

    func setVisible(_ on: Bool) {
        timer?.invalidate()
        timer = nil
        window?.close()
        window = nil
        guard on else { return }

        let dot = NSWindow(contentRect: NSRect(x: 0, y: 0, width: Self.size, height: Self.size), styleMask: .borderless,
                           backing: .buffered, defer: false)
        dot.isReleasedWhenClosed = false
        dot.isOpaque = false
        dot.backgroundColor = .clear
        dot.hasShadow = false
        dot.ignoresMouseEvents = true
        dot.level = .screenSaver
        dot.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]
        dot.contentView = NSHostingView(rootView: Circle().fill(RadialGradient(stops: [
            .init(color: Color(red: 1, green: 0.92, blue: 0.92), location: 0),
            .init(color: Color(red: 1, green: 0.12, blue: 0.12), location: 0.18),
            .init(color: .init(red: 1, green: 0, blue: 0), location: 0.38),
            .init(color: .init(red: 1, green: 0, blue: 0, opacity: 0.43), location: 0.5),
            .init(color: .init(red: 1, green: 0, blue: 0, opacity: 0), location: 1),
        ], center: .center, startRadius: 0, endRadius: Self.size / 2)))
        window = dot
        follow()
        dot.orderFrontRegardless()
        let timer = Timer(timeInterval: 1.0 / 120, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.follow() }
        }
        // Keeps following while a menu is open.
        RunLoop.main.add(timer, forMode: .common)
        self.timer = timer
    }

    private func follow() {
        let mouse = NSEvent.mouseLocation
        window?.setFrameOrigin(NSPoint(x: mouse.x - Self.size / 2, y: mouse.y - Self.size / 2))
    }
}

/// Control-Option-L, which works while another program is in front and needs no permission.
@MainActor
final class HotKey {
    private static var action: (() -> Void)?
    private var key: EventHotKeyRef?
    private var handler: EventHandlerRef?

    init(_ action: @escaping () -> Void) {
        Self.action = action
        var event = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, _, _ in
            MainActor.assumeIsolated { HotKey.action?() }
            return noErr
        }, 1, &event, nil, &handler)
        RegisterEventHotKey(UInt32(kVK_ANSI_L), UInt32(controlKey | optionKey), EventHotKeyID(signature: 0x44455253, id: 1),
                            GetApplicationEventTarget(), 0, &key)
    }

    deinit {
        if let key { UnregisterEventHotKey(key) }
        if let handler { RemoveEventHandler(handler) }
    }
}
