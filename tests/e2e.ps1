# Drives the finished exe the way a person would, then checks the video files it made.
# Runs in Windows PowerShell 5.1 on a desktop session with a sound card (CI installs a virtual one).
# The parts do not depend on each other. CI runs each on its own machine, because one desktop fits one app.
param(
    [Parameter(Mandatory)] [string] $Exe,
    [Parameter(Mandatory)] [string] $FFmpegFolder,
    [ValidateSet('Record', 'Convert', 'Interrupt', 'Update')] [string[]] $Part = @('Record', 'Convert', 'Interrupt'),
    [string] $Updates, # for the Update part: what tests/update-files.sh wrote. The exe is then the old version.
    [string] $Out = 'out\e2e')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$ffmpeg = Join-Path $FFmpegFolder 'ffmpeg.exe'
$ffprobe = Join-Path $FFmpegFolder 'ffprobe.exe'
# The machine is English. The Convert part switches to Turkish, before the folder for the videos exists.
$english = Join-Path ([Environment]::GetFolderPath('MyVideos')) 'Lesson Recordings'
$turkish = Join-Path ([Environment]::GetFolderPath('MyVideos')) 'Ders Kayıtları'
$videos = $english
$failures = New-Object System.Collections.Generic.List[string]

function Check($name, $ok, $detail) {
    Write-Host ("{0}  {1}: {2}" -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $name, $detail)
    if (-not $ok) { $failures.Add($name) }
}
function Screenshot($name) {
    $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bitmap = New-Object Drawing.Bitmap $b.Width, $b.Height
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size)
    $bitmap.Save((Join-Path $Out $name)); $g.Dispose(); $bitmap.Dispose()
}
function Find-Element($id, $seconds = 30) {
    $condition = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::AutomationIdProperty), $id
    $mine = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ProcessIdProperty), $app.Id
    $until = (Get-Date).AddSeconds($seconds)
    do {
        foreach ($window in [Windows.Automation.AutomationElement]::RootElement.FindAll('Children', $mine)) {
            $found = $window.FindFirst('Descendants', $condition)
            if ($found -and -not $found.Current.IsOffscreen) { return $found }
        }
        if ($app.HasExited) { throw "The app exited with code $($app.ExitCode)" }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $until)
    Screenshot "missing-$id.png"
    throw "'$id' did not appear"
}
function Press($id, $seconds = 30) {
    (Find-Element $id $seconds).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Probe($file) { & $ffprobe -v error -show_streams -show_format -count_packets -of json $file | Out-String | ConvertFrom-Json }
function Get-Videos { @(Get-ChildItem $videos -Filter *.mp4 -ErrorAction SilentlyContinue | Sort-Object LastWriteTime) }

# A lesson-like page: small text to judge sharpness, and a square that flashes together with a beep to judge sync.
Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing -TypeDefinition @'
using System; using System.Drawing; using System.IO; using System.Media; using System.Threading; using System.Windows.Forms;
public class Lesson : Form {
    bool lit; int ticks; readonly SoundPlayer beep;
    public Lesson() {
        FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Maximized; BackColor = Color.White;
        DoubleBuffered = true; beep = new SoundPlayer(new MemoryStream(Tone())); beep.Load();
        var t = new System.Windows.Forms.Timer { Interval = 100 };
        t.Tick += (s, e) => { ticks++; bool now = ticks % 20 < 2; if (now && !lit) beep.Play(); if (now != lit) { lit = now; Invalidate(new Rectangle(0, 0, 200, 200)); Update(); } };
        t.Start();
    }
    static byte[] Tone() {
        const int rate = 48000; int n = rate / 5; var m = new MemoryStream(); var w = new BinaryWriter(m);
        w.Write("RIFF".ToCharArray()); w.Write(36 + n * 2); w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data".ToCharArray()); w.Write(n * 2);
        for (int i = 0; i < n; i++) w.Write((short)(16000 * Math.Sin(i * 2 * Math.PI * 1000 / rate)));
        return m.ToArray();
    }
    protected override void OnPaint(PaintEventArgs e) {
        e.Graphics.FillRectangle(lit ? Brushes.Black : Brushes.White, 0, 0, 200, 200);
        using (var f = new Font("Segoe UI", 11)) for (int i = 0; i < 30; i++)
            e.Graphics.DrawString("Ders notu " + i + ": ğüşıöç ĞÜŞİÖÇ, f(x) = 3x² + 2x − 7, küçük yazılar okunaklı kalmalı.", f, Brushes.Black, 240, 20 + i * 24);
    }
    public static void Open() { var t = new Thread(() => Application.Run(new Lesson())); t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start(); }
}
'@
[Lesson]::Open()
Start-Sleep 2

Write-Host "Screen: $([Windows.Forms.Screen]::PrimaryScreen.Bounds)"
if ($Part -contains 'Update') {
    $Updates = (Resolve-Path $Updates).Path
    $place = (New-Item -ItemType Directory -Force "$env:RUNNER_TEMP\my apps ğ").FullName
    Copy-Item $Exe "$place\Lectsave.exe"
    $Exe = "$place\Lectsave.exe"
    $server = Start-Process python '-m', 'http.server', '8099', '--bind', '127.0.0.1', '--directory', "`"$Updates\site`"" -PassThru -WindowStyle Hidden -RedirectStandardError "$Out\server.txt"
    function Offer($text, $program) {
        Copy-Item "$Updates\$text" "$Updates\site\latest\download\update.txt" -Force
        Copy-Item "$Updates\$program" "$Updates\site\download\v0.0.2\Lectsave.exe" -Force
    }
    Offer 'wrong.txt' 'Lectsave.exe'
}
$app = Start-Process $Exe -PassThru
$start = Find-Element 'StartButton' 60
Start-Sleep 1
Screenshot 'ui-main.png'

function Start-Lesson { Press 'StartButton'; $null = Find-Element 'StopButton' 60 }
function Stop-Lesson { Press 'StopButton'; $null = Find-Element 'PlayButton' 120 }

if ($Part -contains 'Record') {
[Windows.Forms.Cursor]::Position = New-Object Drawing.Point 700, 300
Start-Lesson
Start-Sleep 5
Press 'LaserButton'
Start-Sleep 2
Screenshot 'ui-recording.png'
Start-Sleep 30
Press 'PauseButton'; Start-Sleep 5; Press 'PauseButton'
Start-Sleep 8
Stop-Lesson
Screenshot 'ui-done.png'
$before = (Get-Videos).Count
(Find-Element 'NameBox').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('Ders 3: Türev ğüşıöç')
Press 'SaveNameButton'
$confirmation = (Find-Element 'NameConfirmationText' 2).Current.Name
Screenshot 'ui-named.png'
Check 'Saving is confirmed' ($confirmation -like '*Saved: Ders 3- Türev ğüşıöç.mp4') $confirmation
$null = Find-Element 'RenameButton' 6
Screenshot 'ui-named-later.png'
Check 'Name is saved' ((Test-Path -LiteralPath (Join-Path $videos 'Ders 3- Türev ğüşıöç.mp4')) -and (Get-Videos).Count -eq $before) (Get-Videos)[-1].Name

$recording = (Get-Videos)[-1].FullName
$info = Probe $recording
$video = $info.streams | Where-Object codec_type -eq 'video'
$audio = $info.streams | Where-Object codec_type -eq 'audio'
$seconds = [double]::Parse($info.format.duration, [Globalization.CultureInfo]::InvariantCulture)
Check 'Size' ("$($video.width)x$($video.height)" -eq '1920x1080') "$($video.width)x$($video.height)"
$fps = [int]$video.nb_read_packets / [double]::Parse($video.duration, [Globalization.CultureInfo]::InvariantCulture)
Check 'Frame rate' ([Math]::Abs($fps - 60) -lt 0.1) ('{0:0.00} fps' -f $fps)
$soundSeconds = [double]::Parse($audio.duration, [Globalization.CultureInfo]::InvariantCulture)
Check 'Picture and sound equally long' ([Math]::Abs($soundSeconds - [double]::Parse($video.duration, [Globalization.CultureInfo]::InvariantCulture)) -lt 0.6) ('sound {0:0.0} s, picture {1} s' -f $soundSeconds, $video.duration)
Check 'Codec' ($video.codec_name -in 'h264', 'hevc') "$($video.codec_name), $($video.pix_fmt)"
Check 'Sound' ($audio.codec_name -eq 'aac') "$($audio.codec_name), $($audio.sample_rate) Hz"
Check 'Pause is left out' ($seconds -gt 40 -and $seconds -lt 52) ('{0:0.0} s' -f $seconds)
Check 'Nothing left unfinished' (-not (Get-ChildItem $videos -Directory)) $videos
Write-Host ('File: {0:0.0} MB for {1:0} s' -f ((Get-Item $recording).Length / 1MB), $seconds)

# --- Sync: when does the square turn black, and when does the beep start? ---
# FFmpeg reports on stderr, which PowerShell would otherwise treat as a failure.
$ErrorActionPreference = 'Continue'
$flashLog = & $ffmpeg -hide_banner -i $recording -vf 'crop=100:100:40:40,blackdetect=d=0.05:pix_th=0.3' -an -f null - 2>&1 | Out-String
$flashes = [regex]::Matches($flashLog, 'black_start:([\d.]+)') | ForEach-Object { [double]::Parse($_.Groups[1].Value, [Globalization.CultureInfo]::InvariantCulture) }
$beepLog = & $ffmpeg -hide_banner -i $recording -vn -af 'silencedetect=n=-35dB:d=0.3' -f null - 2>&1 | Out-String
$ErrorActionPreference = 'Stop'
$beeps = [regex]::Matches($beepLog, 'silence_end: ([\d.]+)') | ForEach-Object { [double]::Parse($_.Groups[1].Value, [Globalization.CultureInfo]::InvariantCulture) }
# A beep can be missing where the pause cut the video, so far-away pairs do not count.
$offsets = @(foreach ($f in $flashes) { $near = $beeps | Sort-Object { [Math]::Abs($_ - $f) } | Select-Object -First 1; if ($null -ne $near -and [Math]::Abs($near - $f) -lt 1) { [Math]::Round(($near - $f) * 1000) } })
Check 'Beeps recorded' ($beeps.Count -ge 15 -and $flashes.Count -ge 15) "$($beeps.Count) beeps, $($flashes.Count) flashes"
# Windows itself takes about 0.1 s to start a beep, so a steady delay of that size is not ours. A growing one would be.
# A picture can be late now and then on GitHub's machines, which have no graphics card, so one stray pair is no verdict.
$late = @($offsets | Where-Object { [Math]::Abs($_) -gt 200 })
Check 'Sound in sync' ($offsets.Count -gt 0 -and $late.Count -le 2) "beep minus flash, ms: $($offsets -join ' ')"
function Middle($values) { @($values | Sort-Object)[[int][Math]::Floor($values.Count / 2)] }
$drift = (Middle @($offsets | Select-Object -Last 6)) - (Middle @($offsets | Select-Object -First 6))
Check 'Sound does not drift' ([Math]::Abs($drift) -lt 40) ('{0:0} ms between the first and the last beeps' -f $drift)

& $ffmpeg -v error -y -ss 20 -i $recording -frames:v 1 (Join-Path $Out 'frame.png')
Copy-Item $recording (Join-Path $Out 'recording.mp4')
}

# --- Convert through the interface, there and back ---
if ($Part -contains 'Convert') {
Press 'LanguageButton'
$videos = $turkish
Start-Sleep 1
Screenshot 'ui-turkish.png'
Check 'Language changes' ((Find-Element 'StartButton').Current.Name -eq 'Kaydı başlat') (Find-Element 'StartButton').Current.Name
Start-Lesson; Start-Sleep 10; Stop-Lesson
# The name box has the focus by now. Enter must save the name and not start a new recording.
Set-Content -LiteralPath (Join-Path $videos 'Konu 1.mp4') 'someone else''s file'
(Get-Item -LiteralPath (Join-Path $videos 'Konu 1.mp4')).LastWriteTime = (Get-Date).AddDays(-1)
Start-Sleep 1
[Windows.Forms.SendKeys]::SendWait('Konu 1{ENTER}')
Start-Sleep 2
Screenshot 'ui-named-enter.png'
Check 'Enter saves the name' ((Get-Videos)[-1].Name -eq 'Konu 1 (2).mp4') (Get-Videos)[-1].Name
Check 'Existing file is not overwritten' ((Get-Content -LiteralPath (Join-Path $videos 'Konu 1.mp4')) -eq 'someone else''s file') 'Konu 1.mp4'
Check 'Enter does not start a recording' (-not (Get-ChildItem $videos -Directory)) 'no unfinished folder'
$original = Probe (Get-Videos)[-1].FullName
$codec = ($original.streams | Where-Object codec_type -eq 'video').codec_name
$seconds = [double]::Parse($original.format.duration, [Globalization.CultureInfo]::InvariantCulture)
function Convert-Last($expected) {
    $before = (Get-Videos).Count
    (Find-Element 'ConvertButton').SetFocus()
    [Windows.Forms.SendKeys]::SendWait(' ')
    Start-Sleep 4
    [Windows.Forms.SendKeys]::SendWait('{ENTER}')      # the file picker already names the last video
    Start-Sleep 4
    Screenshot "ui-convert-$expected.png"
    [Windows.Forms.SendKeys]::SendWait('{ENTER}')      # "Evet"
    Start-Sleep 3
    Screenshot "ui-converting-$expected.png"
    $null = Find-Element 'PlayButton' 900
    $after = Get-Videos
    $file = $after[-1].FullName
    $converted = Probe $file
    $stream = $converted.streams | Where-Object codec_type -eq 'video'
    $length = [double]::Parse($converted.format.duration, [Globalization.CultureInfo]::InvariantCulture)
    Check "Convert to $expected" ($after.Count -eq $before + 1 -and $stream.codec_name -eq $expected -and [Math]::Abs($length - $seconds) -lt 0.5) `
        ("{0}, {1}, {2:0.0} s, {3:0.0} MB" -f $stream.codec_name, $stream.codec_tag_string, $length, ((Get-Item $file).Length / 1MB))
}
Convert-Last $(if ($codec -eq 'hevc') { 'h264' } else { 'hevc' })
Convert-Last $codec
}

# --- An interrupted lesson must survive ---
if ($Part -contains 'Interrupt') {
$null = $app.CloseMainWindow(); $null = $app.WaitForExit(10000)
$env:LECTSAVE_SHOW_STRIP = '1'
$app = Start-Process $Exe -PassThru
$null = Find-Element 'StartButton' 60
$count = (Get-Videos).Count
Start-Lesson
Start-Sleep 20
Screenshot 'ui-strip.png'
Stop-Process -Id $app.Id -Force
Start-Sleep 2
Check 'FFmpeg ends with the app' (-not (Get-Process ffmpeg -ErrorAction SilentlyContinue)) 'no process left'
Check 'Interrupted file is kept' (@(Get-ChildItem $videos -Directory).Count -eq 1) 'killed after 20 s'
# Leave it the way the first, Turkish-only version did.
New-Item -ItemType Directory -Force $turkish | Out-Null
$left = Get-ChildItem $videos -Directory
Move-Item -LiteralPath $left.FullName (Join-Path $turkish ($left.Name -replace '^Lesson', 'Ders' -replace 'unfinished', 'tamamlanmadı'))
$videos = $turkish
$count = (Get-Videos).Count
$app = Start-Process $Exe -PassThru
$null = Find-Element 'PlayButton' 60
$repaired = Probe (Get-Videos)[-1].FullName
$length = [double]::Parse($repaired.format.duration, [Globalization.CultureInfo]::InvariantCulture)
Check 'Interrupted lesson is repaired' ((Get-Videos).Count -eq $count + 1 -and $length -gt 10) ('{0:0.0} s' -f $length)
}

# --- The program replaces itself: a false update, a damaged one and a good one ---
if ($Part -contains 'Update') {
function Test-Element($id) { try { $null = Find-Element $id 1; $true } catch { $false } }
function Get-Version { (Get-Item $Exe).VersionInfo.ProductVersion -replace '\+.*' }
function Get-Place { (Get-ChildItem $place -Force | ForEach-Object Name) -join ' | ' }
Start-Sleep 5
$asked = [bool](Select-String -Path "$Out\server.txt" -SimpleMatch 'update.txt' -Quiet)
Check 'A wrong signature is not offered' ($asked -and -not (Test-Element 'UpdateButton')) "asked for updates: $asked"
$null = $app.CloseMainWindow(); $null = $app.WaitForExit(10000)

Offer 'good.txt' 'damaged'
$app = Start-Process $Exe -PassThru
$null = Find-Element 'UpdateButton' 60
Start-Sleep 1
Screenshot 'ui-update.png'
Press 'UpdateButton'
Start-Sleep 6
Screenshot 'ui-update-damaged.png'
[Windows.Forms.SendKeys]::SendWait('{ENTER}')
Start-Sleep 2
Check 'A damaged download changes nothing' ((Get-Version) -eq '0.0.1' -and (Get-Place) -eq 'Lectsave.exe' -and -not $app.HasExited) "$(Get-Version), $(Get-Place)"

Offer 'good.txt' 'Lectsave.exe'
Press 'UpdateButton'
Check 'The old version closes' ($app.WaitForExit(60000)) 'after the download'
$until = (Get-Date).AddSeconds(30)
do { Start-Sleep 1; $new = Get-Process Lectsave -ErrorAction SilentlyContinue | Where-Object Path -eq $Exe | Select-Object -First 1 } until ($new -or (Get-Date) -gt $until)
if (-not $new) { throw "The new version did not open. In place: $(Get-Version)" }
$app = $new
$text = (Find-Element 'UpdateText' 60).Current.Name
Check 'The new version opens by itself' ((Get-Version) -eq '0.0.2' -and $text -like '*0.0.2*') $text
Start-Sleep 5
Screenshot 'ui-updated.png'
Check 'It offers no update any more' (-not (Test-Element 'UpdateButton')) ''
Check 'The old version is gone' ((Get-Place) -eq 'Lectsave.exe') (Get-Place)
Stop-Process -Id $server.Id
}

$null = $app.CloseMainWindow()
Check 'Closes cleanly' ($app.WaitForExit(10000)) 'main window closed'

if ($failures.Count) { throw "Failed: $($failures -join ', ')" }
