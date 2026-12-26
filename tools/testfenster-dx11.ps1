# Kleines DirectX-11-Testfenster: gibt Bilder mit VSync aus (SyncInterval 1) und schickt nach jedem Bild ein
# Prüf-Present (DXGI_PRESENT_TEST, bringt kein Bild) – so wie Assassin's Creed Shadows.
# Damit lässt sich ohne Spiel prüfen, ob Frame Loadout richtig zählt.
#
# Als 32-Bit-Programm (wie alte Spiele) mit der 32-Bit-PowerShell starten:
#   & "C:\Windows\SysWOW64\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File .\tools\testfenster-dx11.ps1 -Sekunden 20
# Als 64-Bit-Programm mit der normalen PowerShell. Schreibt am Ende, wie viele echte Bilder es waren.
# -OhnePruefPresents: nur echte Bilder. -HaengerMs 2500: das Fenster bleibt nach 6 Sekunden einmal so lange stehen.
param([int]$Sekunden = 20, [string]$Ergebnis = '', [switch]$OhnePruefPresents, [int]$HaengerMs = 0)

$quelle = @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public static class Dx11Testfenster
{
    [StructLayout(LayoutKind.Sequential)]
    struct SwapChainDesc
    {
        public uint Width, Height, RefreshNum, RefreshDen, Format, ScanlineOrdering, Scaling; // DXGI_MODE_DESC
        public uint SampleCount, SampleQuality;
        public uint BufferUsage, BufferCount;
        public IntPtr OutputWindow;
        public int Windowed;
        public uint SwapEffect, Flags;
    }

    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDeviceAndSwapChain(IntPtr adapter, uint driverType, IntPtr software, uint flags,
        IntPtr featureLevels, uint featureLevelCount, uint sdkVersion, ref SwapChainDesc desc,
        out IntPtr swapChain, out IntPtr device, out uint featureLevel, out IntPtr context);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int PresentFn(IntPtr self, uint syncInterval, uint flags);

    class StillesFenster : Form
    {
        protected override bool ShowWithoutActivation { get { return true; } }
    }

    public static string Run(int seconds, bool withTests, int hangMs)
    {
        using (var f = new StillesFenster { Text = "Frame Loadout DX11-Test", Width = 480, Height = 300 })
        {
            f.Show();
            var d = new SwapChainDesc
            {
                Format = 28, SampleCount = 1, BufferUsage = 0x20, BufferCount = 2, // R8G8B8A8_UNORM, RENDER_TARGET_OUTPUT
                OutputWindow = f.Handle, Windowed = 1, SwapEffect = 4,             // FLIP_DISCARD
            };
            IntPtr sc, dev, ctx; uint fl;
            int hr = D3D11CreateDeviceAndSwapChain(IntPtr.Zero, 1, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, ref d, out sc, out dev, out fl, out ctx);
            if (hr != 0) return "Fehler beim Anlegen: 0x" + hr.ToString("X8");
            IntPtr vtbl = Marshal.ReadIntPtr(sc);
            var present = (PresentFn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vtbl, 8 * IntPtr.Size), typeof(PresentFn));
            int real = 0, test = 0, failed = 0;
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < seconds)
            {
                if (present(sc, 1, 0) < 0) failed++; else real++;
                if (withTests) { present(sc, 0, 1); test++; } // DXGI_PRESENT_TEST
                if (hangMs > 0 && sw.Elapsed.TotalSeconds > 6) { System.Threading.Thread.Sleep(hangMs); hangMs = 0; }
                Application.DoEvents();
            }
            double s = sw.Elapsed.TotalSeconds;
            Marshal.Release(ctx); Marshal.Release(sc); Marshal.Release(dev);
            return string.Format("{0} Bit: {1} echte Bilder in {2:0.0} s = {3:0.0} FPS, dazu {4} Pruef-Presents, {5} Fehler",
                IntPtr.Size * 8, real, s, real / s, test, failed);
        }
    }
}
'@
Add-Type -TypeDefinition $quelle -ReferencedAssemblies System.Windows.Forms, System.Drawing
$text = [Dx11Testfenster]::Run($Sekunden, -not $OhnePruefPresents, $HaengerMs)
if ($Ergebnis) { Set-Content -LiteralPath $Ergebnis -Value $text -Encoding utf8 }
$text
