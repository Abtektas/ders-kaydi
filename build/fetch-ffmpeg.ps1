# Downloads the FFmpeg that is embedded in DersKaydi.exe, pinned to a version and its SHA-256.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$version = '9.1'
$hash = 'b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd'

$out = Join-Path $PSScriptRoot '..\out'
$payload = Join-Path $PSScriptRoot '..\src\payload'
New-Item -ItemType Directory -Force $out, $payload | Out-Null
$zip = Join-Path $out 'ffmpeg.zip'
if (-not (Test-Path $zip)) {
    Invoke-WebRequest "https://github.com/GyanD/codexffmpeg/releases/download/$version/ffmpeg-$version-essentials_build.zip" -OutFile $zip -UseBasicParsing
}
$actual = (Get-FileHash $zip -Algorithm SHA256).Hash
if ($actual -ne $hash) { throw "FFmpeg has SHA-256 $actual, expected $hash" }
Expand-Archive $zip (Join-Path $out 'ffmpeg') -Force

$exe = (Get-ChildItem (Join-Path $out 'ffmpeg') -Recurse -Filter ffmpeg.exe).FullName
$payload = (Resolve-Path $payload).Path
$source = [IO.File]::OpenRead($exe)
$target = [IO.File]::Create((Join-Path $payload 'ffmpeg.exe.gz'))
$gzip = [IO.Compression.GZipStream]::new($target, [IO.Compression.CompressionLevel]::Optimal)
$source.CopyTo($gzip)
$gzip.Dispose(); $target.Dispose(); $source.Dispose()
[IO.File]::WriteAllText((Join-Path $payload 'ffmpeg.sha256'), (Get-FileHash $exe -Algorithm SHA256).Hash.ToLowerInvariant())
