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
                Text("Kaydı başlat").font(.title2.weight(.semibold)).foregroundStyle(.white)
                    .frame(maxWidth: .infinity).padding(.vertical, 14)
                    .background(Color.record.opacity(model.phase == .idle ? 1 : 0.4), in: RoundedRectangle(cornerRadius: 10))
            }
            .buttonStyle(.plain)
            .disabled(model.phase != .idle)
            .accessibilityIdentifier("StartButton")

            if model.phase == .idle, model.result != nil { finished }
            if !model.busyText.isEmpty { busy }

            HStack(spacing: 12) {
                wide("Kayıtlarım") { model.openFolder() }
                wide("Video dönüştür") { model.convert() }.disabled(model.phase != .idle)
                    .accessibilityIdentifier("ConvertButton")
            }
        }
        .font(.system(size: 15))
        .controlSize(.large)
        .padding(24)
        .frame(width: 420)
        .onChange(of: model.phase) { _, phase in
            // Ready to type a name over the suggested one.
            if phase == .idle, model.result != nil { DispatchQueue.main.async { editingName = true } }
        }
        // A typed name counts even without pressing "Kaydet".
        .onChange(of: editingName) { _, editing in if !editing { model.saveName() } }
    }

    @ViewBuilder private var choices: some View {
        if model.screens.count > 1 {
            Picker("Ekran", selection: $model.screen) { ForEach(model.screens) { Text($0.name).tag($0.id) } }
        }
        toggle("Mikrofon", $model.useMicrophone).disabled(model.microphones.isEmpty)
        if model.microphones.isEmpty {
            Text("Takılı mikrofon bulunamadı.").font(.callout).foregroundStyle(.secondary)
        } else {
            Picker("Kullanılacak mikrofon", selection: $model.microphone) {
                ForEach(model.microphones) { Text($0.name).tag($0.id) }
            }
            .labelsHidden()
            .disabled(!model.useMicrophone)
        }
        toggle("Bilgisayarın sesi", $model.useComputerSound).accessibilityIdentifier("ComputerSoundSwitch")
        toggle("Lazer işaretçi", $model.laserAtStart)
    }

    private var finished: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(model.resultText).fixedSize(horizontal: false, vertical: true)
            Text("Dosya adı")
            HStack {
                TextField("Dosya adı", text: $model.name).textFieldStyle(.roundedBorder).labelsHidden()
                    .focused($editingName).onSubmit { model.saveName() }.accessibilityIdentifier("NameBox")
                Button("Kaydet") { model.saveName() }.accessibilityIdentifier("SaveNameButton")
            }
            if model.nameProblem {
                Text("Ad değiştirilemedi. Başka bir ad deneyin.").font(.callout).foregroundStyle(Color.record)
            }
            wide("Videoyu izle") { model.play() }.accessibilityIdentifier("PlayButton")
        }
    }

    private var busy: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(model.busyText)
            if let progress = model.progress, model.phase == .converting {
                ProgressView(value: progress)
                Button("Vazgeç") { model.cancelConversion() }.frame(maxWidth: .infinity, alignment: .trailing)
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
