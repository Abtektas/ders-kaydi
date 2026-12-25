# Lectsave

**English** | [Türkçe](README.tr.md)

[![Windows](https://github.com/Abtektas/lectsave/actions/workflows/build.yml/badge.svg)](https://github.com/Abtektas/lectsave/actions/workflows/build.yml)
[![Mac](https://github.com/Abtektas/lectsave/actions/workflows/mac.yml/badge.svg)](https://github.com/Abtektas/lectsave/actions/workflows/mac.yml)

A small screen recorder for teachers, for Windows 10/11 and for Macs with Apple silicon (macOS 14 or later). The interface is in English and Turkish: it follows the language of the computer, and a button at the bottom of the window changes it.

- Records one screen as 1920x1080, 60 fps MP4 with the microphone, the computer's sound, or both.
- Uses H.265 when the computer can encode it in hardware, otherwise H.264.
- Shows a laser pointer that follows the mouse. The button, F9 (Windows) or Control-Option-L (Mac) turns it on and off.
- Lets you name the video when the recording ends.
- Converts a video between H.265 (smaller) and H.264 (plays everywhere) without touching the original.
- Keeps an interrupted lesson playable and repairs it on the next start.

Nothing is installed, no administrator rights are needed, and the program uses the internet only for its own updates. Videos stay on the computer, in the folder `Lesson Recordings` inside `Videos` (Windows) or `Movies` (Mac).

New here? Start with [Download](#download), then [Your first recording](#your-first-recording).

## Download

Get `Lectsave.exe` or `Lectsave-mac.zip` from [Releases](https://github.com/Abtektas/lectsave/releases). Each release lists the SHA-256 of its files. GitHub Actions built them from this repository, and the maker then signed the Mac app.

The programs are not signed with a paid certificate, so the first start needs an extra step:

- **Windows:** if SmartScreen appears, choose "More info", then "Run anyway".
- **Mac:** unzip, move the app to Applications and open it once. Then choose "Open Anyway" in System Settings > Privacy & Security. The app asks for the microphone and for screen recording. After you allow screen recording, quit the app and open it again.

## Your first recording

This is a trial version, so make a 5-minute test recording before the first real lesson.

1. Open the program. Leave "Microphone" on, and "Computer sound" if the lesson has video or sound.
2. Press the red button, "Start recording". The window disappears and a small strip appears in the corner of the screen.
3. Speak, and check that the microphone bar on the strip moves. Open a document with small text and try "Laser".
4. Press "Finish". Type a name for the video and press "Save".
5. Press "Watch video". Check that the text is sharp, your voice is clear, and sound and picture match.

"My recordings" opens the folder with all videos.

### Not tested yet

The automatic tests run on GitHub's virtual machines. These things have not been tried there:

- a real microphone
- a lesson longer than about a minute
- recording with a graphics card on Windows, which includes live H.265
- a MacBook's own screen, and the permission steps of the first start on a Mac
- more than one screen
- macOS 14 (macOS 15 and 26 are tested)

## Using it

| Situation | What to do |
| --- | --- |
| Explaining slides or a document | Turn on the microphone and, if you like, the laser pointer. The small control strip stays out of the video. |
| Playing a video or sound in the lesson | Also turn on "Computer sound". Use headphones, or the microphone records the speakers a second time. |
| Taking a break | Press "Pause" and later "Resume". The break is left out of the video. |
| More than one screen | Choose the screen before you start. Only that one is recorded. |
| Recording an online class | Ask the participants first. Their voices are part of the computer's sound. |
| Students cannot open the video | It is probably H.265. "Convert video" makes an H.264 copy, which is larger but plays almost everywhere. |
| The computer or the program stopped during a lesson | Open the program again. It repairs the recording, but the last seconds can be missing. |

Good to know:

- Everything on the chosen screen is recorded, also notifications and private messages. Turn on Do Not Disturb and close what students should not see.
- The strip warns when the microphone is silent for a few seconds. Check it before you go on.
- A MacBook screen is taller than 16:9. The whole screen is recorded, with narrow black bars at the sides. If small text is hard to read, choose "Larger Text" in System Settings > Displays before recording.

## Updates

When Lectsave opens, it asks GitHub whether there is a newer version. If there is one, "Update now" appears at the bottom of the window. One click downloads it, replaces the old version and opens Lectsave again. Your videos and settings stay as they are. Without internet, everything else works as usual.

- Lectsave sends nothing about you or your videos. GitHub sees your IP address, as with any download.
- The new version is not downloaded until you press the button, and an update cannot start during a recording.
- Lectsave installs only newer versions that carry its maker's signature. The key for it is not on GitHub, so taking over the GitHub account is not enough to send you a false update.
- Version 1.3 and older do not have this button. Download the newest version once by hand. On a Mac, macOS then asks for the permissions again. Later updates are signed as the same app, so macOS should keep them.

## Coming from "Ders Kaydı"

Up to version 1.2 this program was called Ders Kaydı. Lectsave keeps using the existing `Ders Kayıtları` folder, so your old videos stay where they are, and it also repairs recordings that the old version left unfinished. You can delete the old program. On a Mac, Lectsave asks for its permissions once more.

## Build

Windows, with the .NET SDK (C#, WPF on .NET Framework 4.8):

```powershell
build/fetch-ffmpeg.ps1
dotnet build src/Lectsave.csproj -c Release -o out/app
```

Mac, with the Xcode command line tools (Swift, ScreenCaptureKit):

```bash
mac/build.sh
```

`tests/e2e.ps1` and `mac/tests` drive the finished programs and check the videos they make. GitHub Actions runs them on every change.

## Third-party software

The Windows program contains FFmpeg and NAudio. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The Mac app contains only its own code.
