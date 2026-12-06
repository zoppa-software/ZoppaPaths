using System;
using System.Runtime.InteropServices;

namespace ZoppaPaths.Infrastructure
{
    /// <summary>
    /// kernel32 のコンソール API (マウス入力・VT 出力用) の P/Invoke 定義。
    /// </summary>
    internal static class NativeConsole
    {
        public const int STD_INPUT_HANDLE = -10;
        public const int STD_OUTPUT_HANDLE = -11;

        // コンソール入力モード
        public const uint ENABLE_PROCESSED_INPUT = 0x0001;
        public const uint ENABLE_WINDOW_INPUT = 0x0008;
        public const uint ENABLE_MOUSE_INPUT = 0x0010;
        public const uint ENABLE_EXTENDED_FLAGS = 0x0080; // QuickEdit を無効化するため必要 (ENABLE_QUICK_EDIT_MODE を立てない)

        // コンソール出力モード
        public const uint ENABLE_VIRTUAL_TERMINAL_PROCESSING = 0x0004;

        // INPUT_RECORD.EventType
        public const ushort KEY_EVENT = 0x0001;
        public const ushort MOUSE_EVENT = 0x0002;

        // MOUSE_EVENT_RECORD.dwEventFlags
        public const uint MOUSE_MOVED = 0x0001;
        public const uint MOUSE_WHEELED = 0x0004;

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr GetStdHandle(int nStdHandle);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetConsoleMode(IntPtr hConsoleHandle, uint dwMode);

        [DllImport("kernel32.dll", EntryPoint = "ReadConsoleInputW", SetLastError = true)]
        public static extern bool ReadConsoleInput(IntPtr hConsoleInput, [Out] INPUT_RECORD[] lpBuffer, uint nLength, out uint lpNumberOfEventsRead);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteConsoleInput(IntPtr hConsoleInput, INPUT_RECORD[] lpBuffer, uint nLength, out uint lpNumberOfEventsWritten);

        internal static bool TryReadColors(IntPtr output, out int foreground, out int background)
        {
            var info = new ScreenBufferInfo
            {
                Size = (uint)Marshal.SizeOf(typeof(ScreenBufferInfo)),
                Colors = new uint[16]
            };

            foreground = 0;
            background = 0;
            if (!GetConsoleScreenBufferInfoEx(output, ref info))
            {
                return false;
            }

            foreground = ToRgb(info.Colors[info.Attributes & 15]);
            background = ToRgb(info.Colors[(info.Attributes >> 4) & 15]);
            return true;
        }

        private static int ToRgb(uint colorRef)
        {
            return (int)(((colorRef & 0xFF) << 16) | (colorRef & 0xFF00) | ((colorRef >> 16) & 0xFF));
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetConsoleScreenBufferInfoEx(IntPtr output, ref ScreenBufferInfo info);

        [StructLayout(LayoutKind.Sequential)]
        private struct ScreenBufferInfo
        {
            public uint Size;
            public COORD BufferSize;
            public COORD CursorPosition;
            public ushort Attributes;
            public short WindowLeft;
            public short WindowTop;
            public short WindowRight;
            public short WindowBottom;
            public COORD MaximumWindowSize;
            public ushort PopupAttributes;
            public int FullscreenSupported;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
            public uint[] Colors;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct COORD
        {
            public short X;
            public short Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEY_EVENT_RECORD
        {
            public int bKeyDown;
            public ushort wRepeatCount;
            public ushort wVirtualKeyCode;
            public ushort wVirtualScanCode;
            public ushort UnicodeChar;
            public uint dwControlKeyState;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSE_EVENT_RECORD
        {
            public COORD dwMousePosition;
            public uint dwButtonState;
            public uint dwControlKeyState;
            public uint dwEventFlags;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct INPUT_RECORD
        {
            [FieldOffset(0)]
            public ushort EventType;

            [FieldOffset(4)]
            public KEY_EVENT_RECORD KeyEvent;

            [FieldOffset(4)]
            public MOUSE_EVENT_RECORD MouseEvent;
        }
    }
}
