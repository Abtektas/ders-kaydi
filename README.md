# Ders Kaydı

[![Windows](https://github.com/Abtektas/ders-kaydi/actions/workflows/build.yml/badge.svg)](https://github.com/Abtektas/ders-kaydi/actions/workflows/build.yml)
[![Mac](https://github.com/Abtektas/ders-kaydi/actions/workflows/mac.yml/badge.svg)](https://github.com/Abtektas/ders-kaydi/actions/workflows/mac.yml)

A small screen recorder for teachers, for Windows 10/11 and for Macs with Apple silicon (macOS 14 or later). "Ders kaydı" is Turkish for "lesson recording", and the interface is in Turkish.

- Records one screen as 1920x1080, 60 fps MP4 with the microphone, the computer's sound, or both.
- Uses H.265 when the computer can encode it in hardware, otherwise H.264.
- Shows a laser pointer that follows the mouse. The button, F9 (Windows) or Control-Option-L (Mac) turns it on and off.
- Lets you name the video when the recording ends.
- Converts a video between H.265 (smaller) and H.264 (plays everywhere) without touching the original.
- Keeps an interrupted lesson playable and repairs it on the next start.

Nothing is installed, no administrator rights are needed, and the program never uses the network. Videos stay on the computer, in the folder `Ders Kayıtları` inside `Videos` (Windows) or `Movies` (Mac).

## Download

Get `DersKaydi.exe` or `DersKaydi-mac.zip` from [Releases](https://github.com/Abtektas/ders-kaydi/releases). Each release lists the SHA-256 of its files, which GitHub Actions built from this repository.

The programs are not signed with a paid certificate, so the first start needs an extra step:

- **Windows:** if SmartScreen appears, choose "More info", then "Run anyway".
- **Mac:** unzip, move the app to Applications and open it once. Then choose "Open Anyway" in System Settings > Privacy & Security. The app asks for the microphone and for screen recording. After you allow screen recording, quit the app and open it again.

A MacBook screen is taller than 16:9. The whole screen is recorded, with narrow black bars at the sides. If small text is hard to read, choose "Larger Text" in System Settings > Displays before recording.

## Build

Windows, with the .NET SDK (C#, WPF on .NET Framework 4.8):

```powershell
build/fetch-ffmpeg.ps1
dotnet build src/DersKaydi.csproj -c Release -o out/app
```

Mac, with the Xcode command line tools (Swift, ScreenCaptureKit):

```bash
mac/build.sh
```

`tests/e2e.ps1` and `mac/tests` drive the finished programs and check the videos they make. GitHub Actions runs them on every change.

## Third-party software

The Windows program contains FFmpeg and NAudio. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The Mac app contains only its own code.
