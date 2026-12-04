using System.ComponentModel;
using System.Runtime.InteropServices;
using MixonTweaks.Core.Services;

namespace MixonTweaks.Core.Platform.Windows;

/// <summary>Recycle Bin of all drives through the Windows shell API.</summary>
public sealed class ShellRecycleBin : IRecycleBin
{
    private const uint NoConfirmation = 0x1;
    private const uint NoProgressUi = 0x2;
    private const uint NoSound = 0x4;
    private const int SEmptyAlready = unchecked((int)0x8000FFFF);

    public long QuerySize()
    {
        var info = new ShQueryRbInfo { Size = Marshal.SizeOf<ShQueryRbInfo>() };
        var hr = NativeMethods.SHQueryRecycleBinW(null, ref info);
        if (hr != 0)
        {
            throw new Win32Exception(hr, $"SHQueryRecycleBin failed (0x{hr:X8}).");
        }

        return info.BytesInBin;
    }

    public void Empty()
    {
        var hr = NativeMethods.SHEmptyRecycleBinW(IntPtr.Zero, null, NoConfirmation | NoProgressUi | NoSound);

        // E_UNEXPECTED is returned when the bin is already empty.
        if (hr != 0 && hr != SEmptyAlready)
        {
            throw new Win32Exception(hr, $"SHEmptyRecycleBin failed (0x{hr:X8}).");
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct ShQueryRbInfo
    {
        public int Size;
        public long BytesInBin;
        public long ItemCount;
    }

    private static class NativeMethods
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHQueryRecycleBinW(string? rootPath, ref ShQueryRbInfo info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHEmptyRecycleBinW(IntPtr hwnd, string? rootPath, uint flags);
    }
}
