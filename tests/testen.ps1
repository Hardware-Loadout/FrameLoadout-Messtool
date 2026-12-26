# Alle automatischen Tests von Frame Loadout laufen lassen. Braucht kein Spiel.
#
# Aufruf:  .\tests\testen.ps1

dotnet test (Join-Path $PSScriptRoot "FrameLoadout.Tests\FrameLoadout.Tests.csproj") --nologo -v q
