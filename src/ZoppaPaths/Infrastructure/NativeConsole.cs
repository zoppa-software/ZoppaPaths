using System;
using System.Runtime.InteropServices;

namespace ZoppaPaths.Infrastructure
{
    /// <summary>
    /// kernel32 のコンソール API (マウス入力・VT 出力用) の P/Invoke 定義。
    /// </summary>
    internal static class NativeConsole
    {
        /// <summary>標準入力のハンドルを指定する識別子。</summary>
        public const int STD_INPUT_HANDLE = -10;
        /// <summary>標準出力のハンドルを指定する識別子。</summary>
        public const int STD_OUTPUT_HANDLE = -11;

        // コンソール入力モード
        /// <summary>Ctrl+C などの制御入力をシステム側で処理する。</summary>
        public const uint ENABLE_PROCESSED_INPUT = 0x0001;
        /// <summary>画面バッファーのサイズ変更を入力イベントとして受け取る。</summary>
        public const uint ENABLE_WINDOW_INPUT = 0x0008;
        /// <summary>マウスの操作を入力イベントとして受け取る。</summary>
        public const uint ENABLE_MOUSE_INPUT = 0x0010;
        /// <summary>QuickEdit の設定変更を有効にする。QuickEdit を無効にする場合は、このフラグを立てて ENABLE_QUICK_EDIT_MODE を外す。</summary>
        public const uint ENABLE_EXTENDED_FLAGS = 0x0080;

        // コンソール出力モード
        /// <summary>出力中の仮想ターミナル制御シーケンスを処理する。</summary>
        public const uint ENABLE_VIRTUAL_TERMINAL_PROCESSING = 0x0004;

        // INPUT_RECORD.EventType
        /// <summary>キー入力を表すイベント種別。</summary>
        public const ushort KEY_EVENT = 0x0001;
        /// <summary>マウス入力を表すイベント種別。</summary>
        public const ushort MOUSE_EVENT = 0x0002;

        // MOUSE_EVENT_RECORD.dwEventFlags
        /// <summary>マウスポインターが移動したことを表す。</summary>
        public const uint MOUSE_MOVED = 0x0001;
        /// <summary>マウスの縦ホイールが回転したことを表す。</summary>
        public const uint MOUSE_WHEELED = 0x0004;

        /// <summary>指定した標準ストリームのハンドルを取得する。</summary>
        /// <param name="nStdHandle">取得する標準ストリームの識別子。</param>
        /// <returns>標準ハンドル。未設定の場合は 0、失敗時は -1。</returns>
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr GetStdHandle(int nStdHandle);

        /// <summary>入力バッファーまたは画面バッファーの現在のモードを取得する。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

        /// <summary>入力バッファーまたは画面バッファーのモードを設定する。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetConsoleMode(IntPtr hConsoleHandle, uint dwMode);

        /// <summary>入力バッファーから Unicode の入力イベントを読み取り、読み取った件数を出力引数に格納する。</summary>
        /// <param name="hConsoleInput">コンソール入力バッファーのハンドル。</param>
        /// <param name="lpBuffer">読み取った入力レコードの格納先。</param>
        /// <param name="nLength">格納先に収容できるレコード数。</param>
        /// <param name="lpNumberOfEventsRead">実際に読み取ったレコード数。</param>
        /// <returns>読み取りに成功した場合は <see langword="true"/>。</returns>
        [DllImport("kernel32.dll", EntryPoint = "ReadConsoleInputW", SetLastError = true)]
        public static extern bool ReadConsoleInput(IntPtr hConsoleInput, [Out] INPUT_RECORD[] lpBuffer, uint nLength, out uint lpNumberOfEventsRead);

        /// <summary>入力バッファーにイベントを書き込み、書き込んだ件数を出力引数に格納する。</summary>
        /// <param name="hConsoleInput">コンソール入力バッファーのハンドル。</param>
        /// <param name="lpBuffer">書き込む入力レコード。</param>
        /// <param name="nLength">書き込むレコード数。</param>
        /// <param name="lpNumberOfEventsWritten">実際に書き込んだレコード数。</param>
        /// <returns>書き込みに成功した場合は <see langword="true"/>。</returns>
        [DllImport("kernel32.dll", EntryPoint = "WriteConsoleInputW", ExactSpelling = true, SetLastError = true)]
        public static extern bool WriteConsoleInput(IntPtr hConsoleInput, INPUT_RECORD[] lpBuffer, uint nLength, out uint lpNumberOfEventsWritten);

        /// <summary>画面バッファーの文字属性とパレットから、前景色と背景色を 0xRRGGBB 形式で取得する。</summary>
        /// <param name="output">コンソール画面バッファーのハンドル。</param>
        /// <param name="foreground">取得した前景色。取得できなかった場合は 0。</param>
        /// <param name="background">取得した背景色。取得できなかった場合は 0。</param>
        /// <returns>色を取得できた場合は <see langword="true"/>。</returns>
        internal static bool TryReadColors(IntPtr output, out int foreground, out int background)
        {
            // 画面バッファーの拡張情報を取得する。取得に失敗した場合は 0xRRGGBB の色を返さない
            var info = new ScreenBufferInfo
            {
                Size = (uint)Marshal.SizeOf(typeof(ScreenBufferInfo)),
                Colors = new uint[16]
            };

            // 取得に失敗した場合は 0xRRGGBB の色を返さない
            foreground = 0;
            background = 0;
            if (!GetConsoleScreenBufferInfoEx(output, ref info))
            {
                return false;
            }

            // 文字属性の下位 4 ビットが前景色、続く 4 ビットが背景色のパレット番号。
            foreground = ToRgb(info.Colors[info.Attributes & 15]);
            background = ToRgb(info.Colors[(info.Attributes >> 4) & 15]);
            return true;
        }

        /// <summary>画面バッファーの拡張情報を取得する。呼び出し前に構造体のサイズを設定する。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetConsoleScreenBufferInfoEx(IntPtr output, ref ScreenBufferInfo info);

        /// <summary>Win32 の COLORREF（0x00BBGGRR）を 0xRRGGBB に変換する。</summary>
        private static int ToRgb(uint colorRef)
        {
            return (int)(((colorRef & 0xFF) << 16) | (colorRef & 0xFF00) | ((colorRef >> 16) & 0xFF));
        }

        /// <summary>コンソールの文字セル単位の座標を表す。</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct COORD
        {
            /// <summary>文字セルの列番号。</summary>
            public short X;
            /// <summary>文字セルの行番号。</summary>
            public short Y;
        }

        /// <summary>キーの押下・解放、仮想キーコード、文字、修飾キーの状態を保持する。</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct KEY_EVENT_RECORD
        {
            /// <summary>Win32 の BOOL。キーを押したときは 0 以外、離したときは 0。</summary>
            public int bKeyDown;
            /// <summary>このイベントにまとめられたキー入力の回数。</summary>
            public ushort wRepeatCount;
            /// <summary>入力文字とは独立した仮想キーコード。</summary>
            public ushort wVirtualKeyCode;
            /// <summary>キーに対応するハードウェアのスキャンコード。</summary>
            public ushort wVirtualScanCode;
            /// <summary>入力文字の UTF-16 コード単位。文字入力を伴わない場合は 0。</summary>
            public ushort UnicodeChar;
            /// <summary>Ctrl、Alt、Shift などの状態を表すビットフラグ。</summary>
            public uint dwControlKeyState;
        }

        /// <summary>マウスの位置、ボタンと修飾キーの状態、イベントの種類を保持する。座標は画面バッファー基準。</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSE_EVENT_RECORD
        {
            /// <summary>画面バッファー上のマウス位置。</summary>
            public COORD dwMousePosition;
            /// <summary>下位ワードはボタン状態。ホイールイベントでは上位ワードが符号付きの回転量。</summary>
            public uint dwButtonState;
            /// <summary>Ctrl、Alt、Shift などの状態を表すビットフラグ。</summary>
            public uint dwControlKeyState;
            /// <summary>移動、ホイール、ダブルクリックなどのイベント種別。</summary>
            public uint dwEventFlags;
        }

        /// <summary>入力イベントの種類と詳細を保持する。詳細の構造体は EventType に応じて読み分ける。</summary>
        [StructLayout(LayoutKind.Explicit)]
        public struct INPUT_RECORD
        {
            [FieldOffset(0)]
            public ushort EventType;

            // Win32 の共用体に合わせ、イベント詳細は同じ位置に重ねる。
            [FieldOffset(4)]
            public KEY_EVENT_RECORD KeyEvent;

            [FieldOffset(4)]
            public MOUSE_EVENT_RECORD MouseEvent;
        }

        /// <summary>Win32 の CONSOLE_SCREEN_BUFFER_INFOEX に対応する。Colors は構造体内の 16 色パレット。</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct ScreenBufferInfo
        {
            // Win32 構造体との互換性のため、フィールドの順序と型を維持する。
            /// <summary>呼び出し前に設定する構造体のバイト数。</summary>
            public uint Size;
            /// <summary>画面バッファーの幅と高さ。単位は文字セル。</summary>
            public COORD BufferSize;
            /// <summary>画面バッファー内のカーソル位置。</summary>
            public COORD CursorPosition;
            /// <summary>現在の文字属性。下位 8 ビットに前景色と背景色のパレット番号を含む。</summary>
            public ushort Attributes;
            /// <summary>表示ウィンドウの左端の列番号。画面バッファー基準。</summary>
            public short WindowLeft;
            /// <summary>表示ウィンドウの上端の行番号。画面バッファー基準。</summary>
            public short WindowTop;
            /// <summary>表示ウィンドウの右端の列番号。画面バッファー基準。</summary>
            public short WindowRight;
            /// <summary>表示ウィンドウの下端の行番号。画面バッファー基準。</summary>
            public short WindowBottom;
            /// <summary>現在の画面バッファー、フォント、画面サイズで表示できるウィンドウの最大寸法。単位は文字セル。</summary>
            public COORD MaximumWindowSize;
            /// <summary>コンソールのポップアップに使う文字属性。</summary>
            public ushort PopupAttributes;
            /// <summary>全画面モードのサポートを示す Win32 の BOOL。サポートされる場合は 0 以外。</summary>
            public int FullscreenSupported;

            /// <summary>パレットのインデックス順に並んだ 16 個の COLORREF 値。</summary>
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
            public uint[] Colors;
        }
    }
}
