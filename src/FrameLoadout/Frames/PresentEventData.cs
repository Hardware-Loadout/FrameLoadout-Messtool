using System;
using System.Buffers.Binary;

namespace FrameLoadout.Frames;

/// <summary>
/// Inhalt einer Present-Meldung von DXGI oder D3D9: SwapChain (Zeiger), Flags (4 Byte), SyncInterval (4 Byte).
/// Der Zeiger ist so groß wie im gemeldeten Programm: 8 Byte bei 64-Bit-Spielen, 4 Byte bei 32-Bit-Spielen.
/// Bis 0.8.2 wurde immer mit 8 Byte gelesen; bei 32-Bit-Spielen mit VSync galt dadurch der SyncInterval (1) als
/// Flag DXGI_PRESENT_TEST, und echte Bilder wurden verworfen (geprüft mit tools\testfenster-dx11.ps1).
/// </summary>
internal readonly record struct PresentEventData(ulong SwapChain, uint? Flags, int? SyncInterval)
{
    /// <summary>EVENT_HEADER_FLAG_32_BIT_HEADER: Die Meldung kommt von einem 32-Bit-Programm.</summary>
    public const ushort Header32Bit = 0x0020;

    public static PresentEventData Read(ReadOnlySpan<byte> data, ushort headerFlags)
    {
        int ptr = (headerFlags & Header32Bit) != 0 ? 4 : 8;
        if (data.Length < ptr) return default;
        ulong chain = ptr == 4 ? BinaryPrimitives.ReadUInt32LittleEndian(data) : BinaryPrimitives.ReadUInt64LittleEndian(data);
        uint? flags = data.Length >= ptr + 4 ? BinaryPrimitives.ReadUInt32LittleEndian(data[ptr..]) : null;
        int? sync = data.Length >= ptr + 8 ? BinaryPrimitives.ReadInt32LittleEndian(data[(ptr + 4)..]) : null;
        return new PresentEventData(chain, flags, sync);
    }
}
