# Baut eine eigenständige FrameLoadout.exe (läuft ohne installiertes .NET) und packt sie als ZIP zum Verschicken.
# Ergebnis: Weitergeben\FrameLoadout-Messtool-<Version>.zip  (darin: FrameLoadout.exe, LIESMICH-ZUERST.txt, LICENSE.txt)
# Die .NET-Laufzeit holt das SDK beim ersten Mal von nuget.org, danach liegt sie im Paket-Speicher des PCs.
# Aufruf: .\weitergeben.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$proj = Join-Path $root 'src\FrameLoadout\FrameLoadout.csproj'
$out  = Join-Path $root 'Weitergeben'

# Gebaut wird in einem eigenen, leeren Ordner. So werden nie Einstellungen oder Messungen einer benutzten Kopie gelöscht.
$stage = Join-Path ([IO.Path]::GetTempPath()) ('FrameLoadout-Bau-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $out, $stage | Out-Null
try {
    & dotnet publish $proj -c Release -o $stage --nologo -v q `
        -p:SelfContained=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true
    if ($LASTEXITCODE -ne 0) { throw 'Bauen fehlgeschlagen.' }

    $exe = Join-Path $stage 'FrameLoadout.exe'
    $version = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -replace '\+.*$', ''
    Copy-Item -LiteralPath (Join-Path $root 'LIESMICH-ZUERST.txt') -Destination $stage
    Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $stage 'LICENSE.txt')

    # Nur exe und Anleitung ins ZIP (keine Einstellungen, Protokolle oder Messungen)
    $zip = Join-Path $out "FrameLoadout-Messtool-$version.zip"
    Compress-Archive -LiteralPath $exe, (Join-Path $stage 'LIESMICH-ZUERST.txt'), (Join-Path $stage 'LICENSE.txt') -DestinationPath $zip -Force
    Get-Item -LiteralPath $zip | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } }, LastWriteTime
}
finally {
    Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
}
