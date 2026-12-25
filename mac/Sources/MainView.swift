import SwiftUI

extension Color {
    static let record = Color(red: 0.78, green: 0.16, blue: 0.11)
}

struct MainView: View {
    @ObservedObject var model: Model
    @FocusState private var editingName: Bool

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            choices.disabled(model.phase != .idle)

            Button { model.start() } label: {
                Text(T("Start recording", "Kaydı başlat")).font(.title2.weight(.semibold)).foregroundStyle(.white)
                    .frame(maxWidth: .infinity).padding(.vertical, 14)
                    .background(Color.record.opacity(model.phase == .idle ? 1 : 0.4), in: RoundedRectangle(cornerRadius: 10))
            }
            .buttonStyle(.plain)
            .disabled(model.phase != .idle)
            .accessibilityIdentifier("StartButton")

            if model.phase == .idle, model.result != nil { finished }
            if !model.busyText.isEmpty { busy }

            HStack(spacing: 12) {
                wide(T("My recordings", "Kayıtlarım")) { model.openFolder() }
                wide(T("Convert video", "Video dönüştür")) { model.convert() }.disabled(model.phase != .idle)
                    .accessibilityIdentifier("ConvertButton")
            }

            // At the bottom, because it can appear while someone is about to press a button.
            if model.update != nil || model.justUpdated { update }

            // Names the other language in that language, for someone who cannot read this one.
            Button(T("Türkçe", "English")) { model.changeLanguage() }
                .buttonStyle(.link).frame(maxWidth: .infinity).disabled(model.phase != .idle)
                .accessibilityIdentifier("LanguageButton")
        }
        .font(.system(size: 15))
        .controlSize(.large)
        .padding(24)
        .frame(width: 420)
        .onChange(of: model.phase) { _, phase in
            // Ready to type a name over the suggested one.
            if phase == .idle, model.result != nil { DispatchQueue.main.async { editingName = true } }
        }
        // A typed name counts even without pressing T("Save", "Kaydet").
        .onChange(of: editingName) { _, editing in if !editing { model.saveName() } }
    }

    @ViewBuilder private var choices: some View {
        if model.screens.count > 1 {
            Picker(T("Screen", "Ekran"), selection: $model.screen) { ForEach(model.screens) { Text($0.name).tag($0.id) } }
        }
        toggle(T("Microphone", "Mikrofon"), $model.useMicrophone).disabled(model.microphones.isEmpty)
        if model.microphones.isEmpty {
            Text(T("No microphone is connected.", "Takılı mikrofon bulunamadı.")).font(.callout).foregroundStyle(.secondary)
        } else {
            Picker(T("Microphone to use", "Kullanılacak mikrofon"), selection: $model.microphone) {
                ForEach(model.microphones) { Text($0.name).tag($0.id) }
            }
            .labelsHidden()
            .disabled(!model.useMicrophone)
        }
        toggle(T("Computer sound", "Bilgisayarın sesi"), $model.useComputerSound).accessibilityIdentifier("ComputerSoundSwitch")
        toggle(T("Laser pointer", "Lazer işaretçi"), $model.laserAtStart)
    }

    private var finished: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(model.resultText).fixedSize(horizontal: false, vertical: true)
            Text(T("File name", "Dosya adı"))
            // One of the three shows at a time, all equally high, so the buttons below never move.
            Group {
                switch model.namePart {
                case .editor:
                    HStack {
                        TextField(T("File name", "Dosya adı"), text: $model.name).textFieldStyle(.roundedBorder).labelsHidden()
                            .focused($editingName).onSubmit { model.saveName(confirmAlways: true) }
                            .accessibilityIdentifier("NameBox")
                        Button(T("Save", "Kaydet")) { model.saveName(confirmAlways: true) }
                            .accessibilityIdentifier("SaveNameButton")
                    }
                case .confirmation:
                    Label(T("Saved: ", "Kaydedildi: ") + savedName, systemImage: "checkmark")
                        .fontWeight(.semibold).foregroundStyle(.white).lineLimit(1).truncationMode(.middle)
                        .padding(.horizontal, 12).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
                        .background(Color(red: 0.18, green: 0.49, blue: 0.31), in: RoundedRectangle(cornerRadius: 7))
                        .accessibilityElement(children: .combine).accessibilityIdentifier("NameConfirmation")
                case .saved:
                    HStack {
                        Text(savedName).lineLimit(1).truncationMode(.middle).frame(maxWidth: .infinity, alignment: .leading)
                        Button(T("Change", "Değiştir")) {
                            model.editName()
                            DispatchQueue.main.async { editingName = true }
                        }
                        .accessibilityIdentifier("RenameButton")
                    }
                }
            }
            .frame(height: 32)
            if model.nameProblem {
                Text(T("The name could not be changed. Try another one.", "Ad değiştirilemedi. Başka bir ad deneyin.")).font(.callout).foregroundStyle(Color.record)
            }
            wide(T("Watch video", "Videoyu izle")) { model.play() }.accessibilityIdentifier("PlayButton")
        }
    }

    private var update: some View {
        HStack {
            Text(model.update.map { T("Version \($0.version) is available.", "Yeni sürüm var: \($0.version)") }
                ?? T("\(appName) is updated to version \(Update.currentVersion).", "\(appName) güncellendi. Sürüm: \(Update.currentVersion)"))
                .frame(maxWidth: .infinity, alignment: .leading).accessibilityIdentifier("UpdateText")
            if model.update != nil {
                Button(T("Update now", "Şimdi güncelle")) { model.installUpdate() }
                    .buttonStyle(.borderedProminent).disabled(model.phase != .idle).accessibilityIdentifier("UpdateButton")
            }
        }
        .padding(12)
        .background(Color.accentColor.opacity(0.12), in: RoundedRectangle(cornerRadius: 8))
    }

    private var savedName: String { model.result?.lastPathComponent ?? "" }

    private var busy: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(model.busyText)
            if let progress = model.progress, model.phase == .converting {
                ProgressView(value: progress)
                Button(T("Cancel", "Vazgeç")) { model.cancelConversion() }.frame(maxWidth: .infinity, alignment: .trailing)
            } else {
                ProgressView().progressViewStyle(.linear)
            }
        }
    }

    private func toggle(_ title: String, _ value: Binding<Bool>) -> some View {
        Toggle(isOn: value) { Text(title).frame(maxWidth: .infinity, alignment: .leading) }.toggleStyle(.switch)
    }

    private func wide(_ title: String, action: @escaping () -> Void) -> some View {
        Button(action: action) { Text(title).frame(maxWidth: .infinity) }
    }
}
