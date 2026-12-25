import SwiftUI

@main
struct LectsaveApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var delegate

    init() {
        // The version before asks this, to see that this one runs.
        if CommandLine.arguments.contains("--version") {
            print(Update.currentVersion, terminator: "")
            exit(0)
        }
        // The main window is hidden during a recording. After a crash macOS would restore it that way.
        UserDefaults.standard.register(defaults: ["ApplePersistenceIgnoreState": true])
    }

    var body: some Scene {
        Window(appName, id: "main") {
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
        Task { await model.lookForUpdate() }
    }

    // The main window is hidden during a recording, which must not count as closing it.
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { model.phase == .idle }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        switch model.phase {
        case .idle:
            model.saveName()
            return .terminateNow
        case .converting:
            guard ask(T("A video is still being converted. Stop and quit?", "Dönüştürme sürüyor. Yarıda bırakıp çıkmak istiyor musunuz?"), yes: T("Quit", "Çık"), no: T("Wait", "Bekle")) else {
                return .terminateCancel
            }
        case .starting, .finishing, .recording, .updating:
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
    alert.addButton(withTitle: T("OK", "Tamam"))
    alert.runModal()
}
