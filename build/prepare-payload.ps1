# Collects the files embedded in DersKaydi.exe: FFmpeg, the recording library and the Visual C++ runtime.
# Every download is pinned to a SHA-256. Needs Visual Studio (for its redistributable runtime files).
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$ffmpegVersion = '9.1'
$ffmpegHash = 'b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd'
$recorderVersion = '7.0.1'
$recorderHash = '5032db2821316391fe0322739d658bd8ce4ef059b02542e97b09fa1e47c04e84'

$payload = Join-Path $PSScriptRoot '..\src\payload'
$work = Join-Path $PSScriptRoot '..\out\download'
New-Item -ItemType Directory -Force $payload, $work | Out-Null

function Get-Pinned($url, $file, $hash) {
    $path = Join-Path $work $file
    if (-not (Test-Path $path)) { Invoke-WebRequest $url -OutFile $path -UseBasicParsing }
    $actual = (Get-FileHash $path -Algorithm SHA256).Hash
    if ($actual -ne $hash) { throw "$file has SHA-256 $actual, expected $hash" }
    $folder = [IO.Path]::ChangeExtension($path, $null).TrimEnd('.')
    if (-not (Test-Path $folder)) { Expand-Archive $path $folder }
    $folder
}

$ffmpeg = Get-Pinned "https://github.com/GyanD/codexffmpeg/releases/download/$ffmpegVersion/ffmpeg-$ffmpegVersion-essentials_build.zip" 'ffmpeg.zip' $ffmpegHash
$recorder = Get-Pinned "https://api.nuget.org/v3-flatcontainer/screenrecorderlib/$recorderVersion/screenrecorderlib.$recorderVersion.nupkg" 'recorder.zip' $recorderHash

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products * -property installationPath
$runtime = Get-ChildItem "$vs\VC\Redist\MSVC\*\x64\Microsoft.VC*.CRT" -Directory |
    Where-Object { $_.FullName -notmatch 'onecore|debug' } | Sort-Object FullName | Select-Object -Last 1
if (-not $runtime) { throw 'Visual C++ runtime files not found' }
Write-Host "Runtime: $($runtime.FullName)"

$files = @(
    (Get-ChildItem $ffmpeg -Recurse -Filter ffmpeg.exe | Select-Object -First 1).FullName
    (Join-Path $recorder 'build\x64\ScreenRecorderLib.dll')
) + (Get-ChildItem $runtime.FullName -Filter *.dll).FullName

$manifest = foreach ($file in $files) {
    $name = Split-Path $file -Leaf
    $source = [IO.File]::OpenRead($file)
    $target = [IO.File]::Create((Join-Path (Resolve-Path $payload) "$name.gz"))
    $gzip = [IO.Compression.GZipStream]::new($target, [IO.Compression.CompressionLevel]::Optimal)
    $source.CopyTo($gzip)
    $gzip.Dispose(); $target.Dispose(); $source.Dispose()
    "$((Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant()) $name"
}
[IO.File]::WriteAllLines((Join-Path (Resolve-Path $payload) 'manifest.txt'), $manifest)
$manifest
