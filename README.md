# Ders Kaydı

A small Windows 10/11 screen recorder for teachers. One exe, no installation, no administrator rights, no network access.

- Records one screen as 1920x1080, 60 fps MP4 with the microphone, the computer's sound, or both.
- Uses H.265 when the graphics card can encode it, otherwise H.264.
- Shows a laser pointer that follows the mouse. The button or F9 turns it on and off.
- Converts a video between H.265 (smaller) and H.264 (plays everywhere) without touching the original.
- Keeps an interrupted lesson playable and repairs it on the next start.

Videos are saved in `Videos\Ders Kayıtları`.

## Build

On Windows with Visual Studio 2022 and the .NET SDK:

```powershell
build/prepare-payload.ps1
dotnet build src/DersKaydi.csproj -c Release -o out/app
```

`tests/e2e.ps1` drives the finished exe and checks the videos it makes. GitHub Actions runs it on every push.

## Third-party software in the exe

- [FFmpeg](https://ffmpeg.org) with x264 and x265, unmodified [gyan.dev build](https://github.com/GyanD/codexffmpeg/releases), run as a separate program, GPL v3
- [ScreenRecorderLib](https://github.com/sskodje/ScreenRecorderLib), MIT
- Microsoft Visual C++ runtime
