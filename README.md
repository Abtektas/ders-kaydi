# Ders Kaydı

**English** | [Türkçe](README.tr.md)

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

New here? Start with [Download](#download), then [Your first recording](#your-first-recording).

## Download

Get `DersKaydi.exe` or `DersKaydi-mac.zip` from [Releases](https://github.com/Abtektas/ders-kaydi/releases). Each release lists the SHA-256 of its files, which GitHub Actions built from this repository.

The programs are not signed with a paid certificate, so the first start needs an extra step:

- **Windows:** if SmartScreen appears, choose "More info", then "Run anyway".
- **Mac:** unzip, move the app to Applications and open it once. Then choose "Open Anyway" in System Settings > Privacy & Security. The app asks for the microphone and for screen recording. After you allow screen recording, quit the app and open it again.

## Your first recording

This is a trial version, so make a 5-minute test recording before the first real lesson.

1. Open the program. Leave "Mikrofon" (microphone) on, and "Bilgisayarın sesi" (computer's sound) if the lesson has video or sound.
2. Press the red button, "Kaydı başlat" (start recording). The window disappears and a small strip appears in the corner of the screen.
3. Speak, and check that the microphone bar on the strip moves. Open a document with small text and try "Lazer" (laser pointer).
4. Press "Kaydı bitir" (finish recording). Type a name for the video and press "Kaydet" (save).
5. Press "Videoyu izle" (watch the video). Check that the text is sharp, your voice is clear, and sound and picture match.

"Kayıtlarım" (my recordings) opens the folder with all videos.

### Not tested yet

The automatic tests run on GitHub's virtual machines. These things have not been tried there:

- a real microphone
- a lesson longer than about a minute
- recording with a graphics card on Windows, which includes live H.265
- a MacBook's own screen, and the permission steps of the first start on a Mac
- more than one screen

## Using it

| Situation | What to do |
| --- | --- |
| Explaining slides or a document | Turn on the microphone and, if you like, the laser pointer. The small control strip stays out of the video. |
| Playing a video or sound in the lesson | Also turn on the computer's sound ("Bilgisayarın sesi"). Use headphones, or the microphone records the speakers a second time. |
| Taking a break | Press "Duraklat" (pause) and later "Devam et" (resume). The break is left out of the video. |
| More than one screen | Choose the screen before you start. Only that one is recorded. |
| Recording an online class | Ask the participants first. Their voices are part of the computer's sound. |
| Students cannot open the video | It is probably H.265. "Video dönüştür" makes an H.264 copy, which is larger but plays almost everywhere. |
| The computer or the program stopped during a lesson | Open the program again. It repairs the recording, but the last seconds can be missing. |

Good to know:

- Everything on the chosen screen is recorded, also notifications and private messages. Turn on Do Not Disturb and close what students should not see.
- The strip warns when the microphone is silent for a few seconds. Check it before you go on.
- A MacBook screen is taller than 16:9. The whole screen is recorded, with narrow black bars at the sides. If small text is hard to read, choose "Larger Text" in System Settings > Displays before recording.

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
