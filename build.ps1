# Baut Frame Loadout und legt die fertige FrameLoadout.exe in den Ordner "Programm".
# Braucht nur das installierte .NET 10 SDK.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$proj = Join-Path $root 'src\FrameLoadout\FrameLoadout.csproj'
$out  = Join-Path $root 'Programm'

& dotnet publish $proj -c Release -o $out --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Bauen fehlgeschlagen.' }

Get-ChildItem $out -Filter 'FrameLoadout.exe' | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } }, LastWriteTime
