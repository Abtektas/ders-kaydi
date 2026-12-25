import SwiftUI

@main
struct DersKaydiApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var delegate

    init() {
        // The main window is hidden during a recording. After a crash macOS would restore it that way.
        UserDefaults.standard.register(defaults: ["ApplePersistenceIgnoreState": true])
    }

    var body: some Scene {
        Window("Ders Kaydı", id: "main") {
            MainView(model: delegate.model)
        }
        .windowResizability(.contentSize)
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    let model = Model()

    func applicationDidFinishLaunching(_ notification: Notification) {
        model.mainWindow?.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
        Task { await model.repairInterrupted() }
    }

    // The main window is hidden during a recording, which must not count as closing it.
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { model.phase == .idle }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        switch model.phase {
        case .idle:
            model.saveName()
            return .terminateNow
        case .converting:
            guard ask("Dönüştürme sürüyor. Yarıda bırakıp çıkmak istiyor musunuz?", yes: "Çık", no: "Bekle") else {
                return .terminateCancel
            }
        case .starting, .finishing, .recording:
            break
        }
        // Finish the video or remove the partial copy first.
        Task {
            await model.wrapUp()
            sender.reply(toApplicationShouldTerminate: true)
        }
        return .terminateLater
    }
}

@MainActor
func ask(_ question: String, detail: String = "", yes: String, no: String) -> Bool {
    let alert = NSAlert()
    alert.messageText = question
    alert.informativeText = detail
    alert.addButton(withTitle: yes)
    alert.addButton(withTitle: no)
    return alert.runModal() == .alertFirstButtonReturn
}

@MainActor
func showError(_ what: String, _ detail: String) {
    let alert = NSAlert()
    alert.alertStyle = .warning
    alert.messageText = what
    alert.informativeText = detail
    alert.runModal()
}
