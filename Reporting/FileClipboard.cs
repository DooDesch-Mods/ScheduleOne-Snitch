using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace Snitch.Reporting
{
    /// <summary>
    /// Puts a file on the Windows clipboard the way Explorer's Copy does (CF_HDROP), so Ctrl+V in a chat attaches the
    /// file itself. Unity's own clipboard holds text only.
    /// </summary>
    internal static class FileClipboard
    {
        private const uint CF_HDROP = 15;
        private const uint GMEM_MOVEABLE = 0x0002;
        private const int DropFilesSize = 20;   // sizeof(DROPFILES): offset, point (2 ints), non-client flag, wide flag
        private const int OpenTries = 5;

        [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool EmptyClipboard();
        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetClipboardData(uint format, IntPtr data);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool CloseClipboard();
        [DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr memory);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr memory);

        /// <summary>True when the clipboard now holds the file. A failure is logged with its step and returns false.</summary>
        internal static bool Copy(string path)
        {
            try
            {
                return CopyCore(path);
            }
            catch (Exception e)
            {
                // Without the Windows libraries (some Wine setups) the calls themselves throw.
                Core.Log?.Error("[snitch] the report could not be put on the clipboard: " + e.Message);
                return false;
            }
        }

        private static bool CopyCore(string path)
        {
            byte[] block = DropFiles(path);
            IntPtr memory = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)(uint)block.Length);
            if (memory == IntPtr.Zero) return Failed("GlobalAlloc");
            IntPtr target = GlobalLock(memory);
            if (target == IntPtr.Zero)
            {
                bool failed = Failed("GlobalLock");
                GlobalFree(memory);
                return failed;
            }
            Marshal.Copy(block, 0, target, block.Length);
            GlobalUnlock(memory);

            // Another program can hold the clipboard for a moment, so opening it is tried a few times.
            bool open = false;
            for (int i = 0; i < OpenTries && !open; i++)
            {
                if (i > 0) System.Threading.Thread.Sleep(10);
                open = OpenClipboard(GetActiveWindow());
            }
            if (!open)
            {
                bool failed = Failed("OpenClipboard");
                GlobalFree(memory);
                return failed;
            }

            bool ok;
            if (!EmptyClipboard()) ok = Failed("EmptyClipboard");
            else ok = SetClipboardData(CF_HDROP, memory) != IntPtr.Zero || Failed("SetClipboardData");
            CloseClipboard();
            // Windows owns the memory once SetClipboardData accepted it.
            if (!ok) GlobalFree(memory);
            return ok;
        }

        /// <summary>A DROPFILES header followed by the path as UTF-16 with a double zero at the end.</summary>
        private static byte[] DropFiles(string path)
        {
            byte[] name = Encoding.Unicode.GetBytes(path + "\0\0");
            byte[] block = new byte[DropFilesSize + name.Length];
            BitConverter.GetBytes(DropFilesSize).CopyTo(block, 0);
            BitConverter.GetBytes(1).CopyTo(block, 16);
            name.CopyTo(block, DropFilesSize);
            return block;
        }

        private static bool Failed(string step)
        {
            int code = Marshal.GetLastWin32Error();
            Core.Log?.Error("[snitch] the report could not be put on the clipboard: " + step + " failed ("
                          + new Win32Exception(code).Message + ", code " + code + ").");
            return false;
        }
    }
}
