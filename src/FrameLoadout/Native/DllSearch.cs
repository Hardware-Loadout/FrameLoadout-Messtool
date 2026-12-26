using System.Runtime.InteropServices;

// Windows-Bibliotheken nur aus dem Systemordner laden, nie aus dem Ordner neben der .exe.
// Sonst könnte eine untergeschobene DLL (z. B. im Download-Ordner) mitgeladen werden – wichtig, weil sich das Programm
// für „Berechtigung einrichten“ kurz mit Administratorrechten startet.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
