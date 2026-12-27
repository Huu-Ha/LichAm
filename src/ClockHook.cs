// Bắt cú bấm chuột trái vào đồng hồ taskbar để mở lịch âm thay cho khay lịch của Windows.
// Vị trí đồng hồ được dò ở luồng nền: Windows 10 dùng cửa sổ TrayClockWClass/ClockButton,
// Windows 11 dùng UI Automation (nút SystemTray.OmniButton trong Shell_TrayWnd). Dò đầy đủ khá tốn máy nên
// chỉ dò lại khi taskbar đổi chỗ hoặc đổi cỡ, khi đổi màn hình, khi bấm vào taskbar mà không trúng đồng hồ,
// và 15 giây một lần cho chắc; còn lại mỗi 2 giây chỉ xem nhanh vị trí taskbar.
// Lúc bấm, chương trình xem lại cửa sổ nằm trên cùng ở điểm bấm có đúng là taskbar không: xem video toàn
// màn hình, trình chiếu, chơi game, cửa sổ video nhỏ nổi trên cùng hay taskbar tự ẩn thì chỗ đồng hồ là của
// cửa sổ khác (ví dụ nút cài đặt YouTube), cú bấm phải để nguyên cho cửa sổ đó.
// Dock của rustyfiles (trình quản lý file thay Explorer) có thể thay taskbar Windows bằng thanh riêng có đồng hồ riêng,
// taskbar Windows bị ẩn. Đồng hồ Dock không cho dò vị trí, nhưng khi tắt mục "Dùng lịch của rustyfiles" trong
// Cài đặt › Dock thì bấm vào đồng hồ Dock sẽ gửi phím Win+N (Windows 10: Win+A) giả lập. Phím giả lập đến ngay sau
// cú bấm vào Dock thì nuốt phím đó và mở lịch âm. Phím Win+N người dùng tự bấm không phải phím giả lập nên vẫn để nguyên.
// Vùng đồng hồ chỉ lấy đúng phần chữ giờ và ngày, và trừ ra mọi nút khác nằm chồng lên nó (loa, mạng, pin,
// chuông thông báo, nút thu nhỏ hết cửa sổ), để bấm các biểu tượng cạnh đồng hồ không mở nhầm lịch.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;

namespace LichAm
{
    public class ClockHook : IDisposable
    {
        delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);
        delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc fn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc fn, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc fn, IntPtr lParam);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] struct INPUTU { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public INPUTU u; }

        const int WH_MOUSE_LL = 14;
        const uint GA_ROOT = 2;
        const int WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_RBUTTONDOWN = 0x204, WM_MBUTTONDOWN = 0x207;
        const int WH_KEYBOARD_LL = 13;
        const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
        const uint LLKHF_INJECTED = 0x10;
        const int VK_LWIN = 0x5B, VK_MASK = 0xE8;   // 0xE8: mã phím không gán cho phím nào, dùng để Windows không mở Start
        const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOPMOST = 0x8;
        static readonly IntPtr MaskMark = (IntPtr)0x4C41;   // đánh dấu phím Lịch âm tự gửi để bỏ qua khi nó quay lại

        readonly LowLevelMouseProc proc;
        IntPtr hook = IntPtr.Zero;
        // Mỗi đồng hồ đi kèm cửa sổ taskbar chứa nó, để lúc bấm xem lại taskbar đó có đang hiện không.
        // Excl là các nút khác nằm chồng lên vùng đồng hồ, bấm vào đó thì để nguyên cho Windows.
        class Clock { public Rectangle Rect; public IntPtr Tray; public Rectangle[] Excl = new Rectangle[0]; }
        volatile Clock[] clocks = new Clock[0];
        volatile Rectangle[] trayRects = new Rectangle[0];
        volatile bool running = true;
        bool swallowUp;
        Thread scanner;
        readonly AutoResetEvent rescan = new AutoResetEvent(false);
        static readonly Regex timeRx = new Regex(@"\d{1,2}[:.]\d{2}");
        static readonly Regex dateRx = new Regex(@"\d{1,4}[/.\-]\d{1,2}([/.\-]\d{1,4})?");

        public volatile bool Enabled = true;
        public Func<Rectangle> PopupBounds;        // vùng cửa sổ lịch đang mở (Empty nếu đang ẩn)
        public event Action<Rectangle> ClockClicked;
        public event Action<Rectangle> DockClockClicked;   // bấm đồng hồ Dock rustyfiles, kèm vùng thanh Dock vừa bấm
        public event Action OutsideClick;

        public ClockHook()
        {
            proc = HookProc;
            kbProc = KbProc;
        }

        // ---------- Dock của rustyfiles ----------
        readonly LowLevelMouseProc kbProc;
        IntPtr kbHook = IntPtr.Zero;
        volatile uint[] dockPids = new uint[0];   // tiến trình rustyfiles đang có thanh Dock
        static readonly int dockKey = WindowsBuild() >= 22000 ? 0x4E : 0x41;   // Windows 11: N, Windows 10: A
        // Các biến dưới chỉ dùng trên luồng bắt chuột (phần bắt chuột và bắt phím cùng chạy trên luồng đó).
        int dockClickTick;
        bool dockClicked, injWinDown, swallowKeyUp, swallowWinUp;
        Rectangle dockClickRect;

        static int WindowsBuild()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    return int.Parse((string)k.GetValue("CurrentBuildNumber"));
            }
            catch { return Environment.OSVersion.Version.Build; }
        }

        static bool IsBar(IntPtr h)
        {
            int ex = GetWindowLong(h, GWL_EXSTYLE);
            return (ex & WS_EX_TOOLWINDOW) != 0 && (ex & WS_EX_NOACTIVATE) != 0;
        }

        /// Vùng thanh Dock rustyfiles ở điểm này (Empty nếu không phải Dock), để đặt lịch ngay trên thanh.
        public Rectangle DockRectAt(Point p)
        {
            uint[] pids = dockPids;
            if (pids.Length == 0) return Rectangle.Empty;
            POINT pt; pt.X = p.X; pt.Y = p.Y;
            IntPtr top = WindowFromPoint(pt);
            if (top == IntPtr.Zero) return Rectangle.Empty;
            IntPtr root = GetAncestor(top, GA_ROOT);
            if (root == IntPtr.Zero) root = top;
            uint pid;
            GetWindowThreadProcessId(root, out pid);
            if (Array.IndexOf(pids, pid) < 0 || !IsBar(root)) return Rectangle.Empty;
            RECT r;
            if (!GetWindowRect(root, out r)) return Rectangle.Empty;
            return Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
        }

        // Tìm tiến trình rustyfiles đang hiện thanh Dock (cửa sổ công cụ, không nhận chọn, nằm trên cùng).
        static uint[] FindDock()
        {
            List<uint> pids = new List<uint>();
            Process[] ps = Process.GetProcessesByName("rustyfiles");
            foreach (Process p in ps) { try { pids.Add((uint)p.Id); } catch { } p.Dispose(); }
            if (pids.Count == 0) return new uint[0];
            bool bar = false;
            EnumWindows(delegate(IntPtr h, IntPtr lp)
            {
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (pids.Contains(pid) && IsWindowVisible(h) && IsBar(h) && (GetWindowLong(h, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0) { bar = true; return false; }
                return true;
            }, IntPtr.Zero);
            return bar ? pids.ToArray() : new uint[0];
        }

        // Gắn phần bắt phím khi có Dock, gỡ khi không còn (chạy trên luồng bắt chuột).
        void WatchKeyboard(bool reinstall)
        {
            bool want = dockPids.Length > 0;
            if (kbHook != IntPtr.Zero && (!want || reinstall)) { UnhookWindowsHookEx(kbHook); kbHook = IntPtr.Zero; }
            if (want && kbHook == IntPtr.Zero)
            {
                kbHook = SetWindowsHookEx(WH_KEYBOARD_LL, kbProc, GetModuleHandle(null), 0);
                Log.W("Dock rustyfiles: bat phim " + (kbHook != IntPtr.Zero ? "OK" : "LOI"));
            }
        }

        IntPtr KbProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0)
                {
                    int vk = Marshal.ReadInt32(lParam, 0);
                    uint flags = (uint)Marshal.ReadInt32(lParam, 8);
                    IntPtr extra = Marshal.ReadIntPtr(lParam, 16);
                    int msg = wParam.ToInt32();
                    bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN, up = msg == WM_KEYUP || msg == WM_SYSKEYUP;
                    if ((flags & LLKHF_INJECTED) != 0 && extra != MaskMark)
                    {
                        if (vk == VK_LWIN) injWinDown = down;
                        if (vk == dockKey && down && injWinDown && Enabled && dockClicked && unchecked(Environment.TickCount - dockClickTick) < 1500)
                        {
                            Log.W("Dock rustyfiles: bam dong ho");
                            dockClicked = false;
                            swallowKeyUp = true;
                            swallowWinUp = true;
                            if (DockClockClicked != null) DockClockClicked(dockClickRect);
                            return (IntPtr)1;   // không cho Windows mở bảng thông báo
                        }
                        if (vk == dockKey && up && swallowKeyUp) { swallowKeyUp = false; return (IntPtr)1; }
                        if (vk == VK_LWIN && up && swallowWinUp)
                        {
                            // Phím Win nhả ra mà giữa chừng không có phím nào thì Windows mở Start: gửi một phím không dùng
                            // vào giữa rồi mới nhả phím Win.
                            swallowWinUp = false;
                            SendMaskThenWinUp();
                            return (IntPtr)1;
                        }
                    }
                }
            }
            catch { }
            return CallNextHookEx(kbHook, nCode, wParam, lParam);
        }

        static void SendMaskThenWinUp()
        {
            INPUT[] k = new INPUT[3];
            k[0].u.ki.vk = VK_MASK;
            k[1].u.ki.vk = VK_MASK; k[1].u.ki.flags = 2;          // KEYEVENTF_KEYUP
            k[2].u.ki.vk = VK_LWIN; k[2].u.ki.flags = 2 | 1;      // KEYEVENTF_KEYUP | KEYEVENTF_EXTENDEDKEY
            for (int i = 0; i < 3; i++) { k[i].type = 1; k[i].u.ki.extra = MaskMark; }   // INPUT_KEYBOARD
            SendInput(3, k, Marshal.SizeOf(typeof(INPUT)));
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
        [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint min, uint max);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG m);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG m);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread, uint msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern UIntPtr SetTimer(IntPtr h, UIntPtr id, uint ms, IntPtr fn);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        Thread hookThread;
        volatile uint hookThreadId;

        // Phần bắt chuột chạy trên luồng riêng chỉ để nhận sự kiện chuột. Giao diện có bận vẽ thì
        // Windows vẫn nhận được trả lời ngay, không bỏ qua cú bấm và không tự gỡ phần bắt chuột.
        public void Start()
        {
            ManualResetEvent ready = new ManualResetEvent(false);
            hookThread = new Thread(delegate()
            {
                hookThreadId = GetCurrentThreadId();
                InstallHook();
                GetCursorPos(out lastCursor);
                SetTimer(IntPtr.Zero, UIntPtr.Zero, 1000, IntPtr.Zero);   // WM_TIMER về luồng này, không gắn với cửa sổ nào
                ready.Set();
                MSG m;
                while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0)
                {
                    if (m.message == 0x0113 && m.hwnd == IntPtr.Zero) { WatchHook(); continue; }   // WM_TIMER
                    TranslateMessage(ref m);
                    DispatchMessage(ref m);
                }
                if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
                if (kbHook != IntPtr.Zero) { UnhookWindowsHookEx(kbHook); kbHook = IntPtr.Zero; }
            });
            hookThread.IsBackground = true;
            hookThread.Priority = ThreadPriority.AboveNormal;
            hookThread.Start();
            ready.WaitOne(3000);

            scanner = new Thread(ScanLoop);
            scanner.IsBackground = true;
            scanner.SetApartmentState(ApartmentState.MTA);
            scanner.Start();
        }

        void InstallHook()
        {
            hook = SetWindowsHookEx(WH_MOUSE_LL, proc, GetModuleHandle(null), 0);
            Log.W("Hook: cai " + (hook != IntPtr.Zero ? "OK" : "LOI"));
        }

        // Windows âm thầm gỡ phần bắt chuột nếu có lúc nó trả lời chậm (máy bận, ngủ dậy), không báo gì cho chương trình.
        // Mỗi giây xem một lần: con trỏ đã dời chỗ mà phần bắt chuột không được gọi lần nào thì gắn lại.
        // Gắn lại khi nó vẫn còn sống cũng không hại gì. Các biến này chỉ dùng trên luồng bắt chuột.
        POINT lastCursor;
        bool hookCalled;

        void WatchHook()
        {
            POINT p;
            WatchKeyboard(false);
            if (!GetCursorPos(out p)) return;   // đang khoá màn hình
            bool moved = p.X != lastCursor.X || p.Y != lastCursor.Y;
            bool lost = hook == IntPtr.Zero || (moved && !hookCalled);
            lastCursor = p;
            hookCalled = false;
            if (!lost) return;
            Log.W("Hook: bi Windows go, gan lai");
            if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
            swallowUp = false;   // cú nhả chuột đang chờ đã trôi qua, không nuốt nhầm cú nhả lần sau
            InstallHook();
            WatchKeyboard(true);
        }

        public bool Hooked { get { return hook != IntPtr.Zero; } }
        public void Rescan() { rescan.Set(); }

        /// Đồng hồ trên taskbar chính (Empty nếu chưa dò được), dùng để đặt lịch khi mở bằng phím tắt.
        public Rectangle MainClock
        {
            get { Clock[] c = clocks; return c.Length > 0 ? c[0].Rect : Rectangle.Empty; }
        }

        public Rectangle ClockAt(Point p)
        {
            Clock[] c = clocks;
            for (int i = 0; i < c.Length; i++)
                if (c[i].Rect.Contains(p) && !InAny(c[i].Excl, p) && TrayShownAt(c[i].Tray, p)) return c[i].Rect;
            return Rectangle.Empty;
        }

        static bool InAny(Rectangle[] rs, Point p)
        {
            for (int i = 0; i < rs.Length; i++) if (rs[i].Contains(p)) return true;
            return false;
        }

        // Luồng bắt chuột không có cửa sổ nào, nên WindowFromPoint không gửi tin nhắn sang tiến trình khác
        // (Windows chỉ hỏi WM_NCHITTEST các cửa sổ cùng luồng), phần bắt chuột vẫn trả lời Windows ngay.
        static bool TrayShownAt(IntPtr tray, Point p)
        {
            // Taskbar tự ẩn đã trượt ra ngoài màn hình: vị trí đồng hồ dò lúc trước không còn đúng.
            RECT tr;
            if (tray == IntPtr.Zero || !GetWindowRect(tray, out tr) || !Rectangle.FromLTRB(tr.L, tr.T, tr.R, tr.B).Contains(p)) return false;

            // Cửa sổ khác đang nằm trên taskbar ở điểm bấm: video toàn màn hình, trình chiếu, game, cửa sổ nổi.
            POINT pt; pt.X = p.X; pt.Y = p.Y;
            IntPtr top = WindowFromPoint(pt);
            if (top == IntPtr.Zero) return false;
            IntPtr root = GetAncestor(top, GA_ROOT);
            if (root == IntPtr.Zero) root = top;
            if (root == tray) return true;
            // Taskbar Windows 11 có thể vẽ một phần bằng cửa sổ phụ, cửa sổ đó chạy cùng luồng với taskbar.
            if (GetWindowThreadProcessId(root, IntPtr.Zero) == GetWindowThreadProcessId(tray, IntPtr.Zero)) return true;
            Log.W("Hook: dong ho dang bi che boi " + ClassOf(root));
            return false;
        }

        IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            hookCalled = true;
            try
            {
                if (nCode >= 0)
                {
                    int msg = wParam.ToInt32();
                    if (msg == WM_LBUTTONDOWN || msg == WM_LBUTTONUP || msg == WM_RBUTTONDOWN || msg == WM_MBUTTONDOWN)
                    {
                        Point p = new Point(Marshal.ReadInt32(lParam, 0), Marshal.ReadInt32(lParam, 4));
                        if ((msg == WM_LBUTTONDOWN || msg == WM_LBUTTONUP) && dockPids.Length > 0)
                        {
                            Rectangle dr = DockRectAt(p);
                            if (!dr.IsEmpty) { dockClicked = true; dockClickTick = Environment.TickCount; dockClickRect = dr; }
                            else if (msg == WM_LBUTTONDOWN) dockClicked = false;
                        }
                        if (msg == WM_LBUTTONUP)
                        {
                            if (swallowUp) { swallowUp = false; return (IntPtr)1; }
                        }
                        else
                        {
                            Rectangle clock = Enabled && msg == WM_LBUTTONDOWN ? ClockAt(p) : Rectangle.Empty;
                            if (!clock.IsEmpty)
                            {
                                Log.W("Hook: bam dong ho");
                                swallowUp = true;
                                if (ClockClicked != null) ClockClicked(clock);
                                return (IntPtr)1;   // nuốt cú bấm để Windows không mở khay lịch gốc
                            }
                            // Bấm vào taskbar mà không trúng đồng hồ: có thể đồng hồ vừa dời chỗ, dò lại ngay.
                            if (Enabled && msg == WM_LBUTTONDOWN)
                            {
                                Rectangle[] t = trayRects;
                                for (int i = 0; i < t.Length; i++) if (t[i].Contains(p)) { rescan.Set(); break; }
                            }
                            Rectangle pb = PopupBounds != null ? PopupBounds() : Rectangle.Empty;
                            if (!pb.IsEmpty && !pb.Contains(p) && OutsideClick != null) OutsideClick();
                        }
                    }
                }
            }
            catch { }
            return CallNextHookEx(hook, nCode, wParam, lParam);
        }

        void ScanLoop()
        {
            string lastSig = null;
            DateTime lastFull = DateTime.MinValue;
            bool forced = true;
            while (running)
            {
                try
                {
                    uint[] dp = FindDock();
                    if (dp.Length != dockPids.Length) Log.W("Dock rustyfiles: " + (dp.Length > 0 ? "co" : "khong"));
                    dockPids = dp;
                    Rectangle[] tr = TrayRects();
                    string sig = string.Join(";", Array.ConvertAll(tr, delegate(Rectangle r) { return r.ToString(); }));
                    double age = (DateTime.Now - lastFull).TotalSeconds;
                    if (forced || sig != lastSig || age >= 15 || (clocks.Length == 0 && age >= 5))
                    {
                        clocks = FindClocks();
                        lastFull = DateTime.Now;
                    }
                    trayRects = tr;
                    lastSig = sig;
                }
                catch { }
                forced = rescan.WaitOne(2000);
            }
        }

        static Rectangle[] TrayRects()
        {
            List<Rectangle> r = new List<Rectangle>();
            foreach (IntPtr t in TrayWindows())
            {
                RECT rc;
                if (GetWindowRect(t, out rc)) r.Add(Rectangle.FromLTRB(rc.L, rc.T, rc.R, rc.B));
            }
            return r.ToArray();
        }

        static string ClassOf(IntPtr h)
        {
            StringBuilder sb = new StringBuilder(128);
            GetClassName(h, sb, sb.Capacity);
            return sb.ToString();
        }

        static List<IntPtr> TrayWindows()
        {
            List<IntPtr> r = new List<IntPtr>();
            // Có thể có nhiều cửa sổ Shell_TrayWnd: chương trình thay taskbar (như Dock rustyfiles) tạo một cửa sổ ẩn cùng tên
            // để nhận icon khay, và cửa sổ đó đứng trước taskbar thật. Lấy mọi cửa sổ đang hiện, bỏ cửa sổ ẩn.
            IntPtr main = IntPtr.Zero;
            while ((main = FindWindowEx(IntPtr.Zero, main, "Shell_TrayWnd", null)) != IntPtr.Zero)
                if (IsWindowVisible(main)) r.Add(main);
            IntPtr sec = IntPtr.Zero;
            while ((sec = FindWindowEx(IntPtr.Zero, sec, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) r.Add(sec);
            return r;
        }

        static Clock[] FindClocks()
        {
            List<Clock> found = new List<Clock>();
            List<IntPtr> trays = TrayWindows();

            // Windows 10: đồng hồ là cửa sổ con thật.
            foreach (IntPtr tray in trays)
            {
                IntPtr owner = tray;
                List<KeyValuePair<IntPtr, Rectangle>> kids = new List<KeyValuePair<IntPtr, Rectangle>>();
                List<Clock> mine = new List<Clock>();
                EnumChildWindows(tray, delegate(IntPtr h, IntPtr lp)
                {
                    RECT rc;
                    if (!IsWindowVisible(h) || !GetWindowRect(h, out rc) || rc.R <= rc.L) return true;
                    Rectangle r = Rectangle.FromLTRB(rc.L, rc.T, rc.R, rc.B);
                    string c = ClassOf(h);
                    if (c == "TrayClockWClass" || c == "ClockButton") mine.Add(new Clock { Rect = r, Tray = owner });
                    else kids.Add(new KeyValuePair<IntPtr, Rectangle>(h, r));
                    return true;
                }, IntPtr.Zero);
                foreach (Clock ck in mine)
                {
                    // Cửa sổ con khác chồng lên đồng hồ mà không bao trọn nó (nút loa, mạng, thu nhỏ cửa sổ...).
                    List<Rectangle> ex = new List<Rectangle>();
                    foreach (KeyValuePair<IntPtr, Rectangle> k in kids)
                        if (k.Value.IntersectsWith(ck.Rect) && !k.Value.Contains(ck.Rect)) ex.Add(k.Value);
                    ck.Excl = ex.ToArray();
                    found.Add(ck);
                }
            }
            if (found.Count > 0) { LogClocks("Win32", found); return found.ToArray(); }

            // Windows 11: taskbar XAML, tìm nút đồng hồ bằng UI Automation.
            foreach (IntPtr tray in trays)
            {
                AutomationElement el;
                try { el = AutomationElement.FromHandle(tray); } catch { continue; }
                AutomationElementCollection btns = el.FindAll(TreeScope.Descendants,
                    new OrCondition(
                        new PropertyCondition(AutomationElement.ClassNameProperty, "SystemTray.OmniButton"),
                        // Bản Windows mới tách riêng: đồng hồ là OmniButtonLeft, loa và chuông thông báo là OmniButtonRight
                        new PropertyCondition(AutomationElement.ClassNameProperty, "SystemTray.OmniButtonLeft")));
                AutomationElement clockEl = null, rightEl = null;
                Rectangle best = Rectangle.Empty;
                foreach (AutomationElement b in btns)
                {
                    Rectangle r = RectOf(b);
                    if (r.IsEmpty) continue;
                    if (timeRx.IsMatch(b.Current.Name ?? "") && (clockEl == null || HasTimeText(b))) clockEl = b;
                    if (best.IsEmpty || r.Right > best.Right) { best = r; rightEl = b; }
                }
                if (clockEl == null)
                    foreach (AutomationElement b in btns) if (!RectOf(b).IsEmpty && HasTimeText(b)) { clockEl = b; break; }
                if (clockEl == null) clockEl = rightEl;
                if (clockEl == null) continue;

                Rectangle btn = RectOf(clockEl);
                Rectangle clock = TextArea(clockEl, btn);
                // Mọi nút khác chồng lên vùng đồng hồ (kể cả nút nằm bên trong nút đồng hồ) đều bị trừ ra.
                List<Rectangle> ex = new List<Rectangle>();
                AutomationElementCollection all = el.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
                foreach (AutomationElement b in all)
                {
                    if (Automation.Compare(b, clockEl)) continue;
                    Rectangle r = RectOf(b);
                    if (!r.IsEmpty && r.IntersectsWith(clock) && !r.Contains(clock)) ex.Add(r);
                }
                found.Add(new Clock { Rect = clock, Tray = tray, Excl = ex.ToArray() });
            }
            LogClocks("UIA", found);
            return found.ToArray();
        }

        static Rectangle RectOf(AutomationElement e)
        {
            try
            {
                System.Windows.Rect r = e.Current.BoundingRectangle;
                if (r.IsEmpty || r.Width < 1 || r.Height < 1) return Rectangle.Empty;
                return new Rectangle((int)r.X, (int)r.Y, (int)Math.Ceiling(r.Width), (int)Math.Ceiling(r.Height));
            }
            catch { return Rectangle.Empty; }
        }

        static AutomationElementCollection Texts(AutomationElement e)
        {
            return e.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
        }

        static bool HasTimeText(AutomationElement e)
        {
            try
            {
                foreach (AutomationElement t in Texts(e)) if (timeRx.IsMatch(t.Current.Name ?? "")) return true;
            }
            catch { }
            return false;
        }

        // Vùng đồng hồ = phần chữ giờ và ngày trong nút (cao bằng nút), thêm chút lề cho dễ bấm.
        // Nút gộp cả biểu tượng loa, mạng, chuông thì phần biểu tượng nằm ngoài vùng này.
        static Rectangle TextArea(AutomationElement e, Rectangle btn)
        {
            Rectangle u = Rectangle.Empty;
            try
            {
                foreach (AutomationElement t in Texts(e))
                {
                    string n = t.Current.Name ?? "";
                    if (!timeRx.IsMatch(n) && !dateRx.IsMatch(n)) continue;
                    Rectangle r = RectOf(t);
                    if (r.IsEmpty || !r.IntersectsWith(btn)) continue;
                    u = u.IsEmpty ? r : Rectangle.Union(u, r);
                }
            }
            catch { }
            if (u.IsEmpty) return btn;
            int pad = Math.Max(4, btn.Height / 6);
            int l = Math.Max(btn.Left, u.Left - pad), rgt = Math.Min(btn.Right, u.Right + pad);
            return Rectangle.FromLTRB(l, btn.Top, rgt, btn.Bottom);
        }

        static void LogClocks(string how, List<Clock> cs)
        {
            foreach (Clock c in cs)
            {
                string ex = string.Join(" ", Array.ConvertAll(c.Excl, delegate(Rectangle r) { return r.ToString(); }));
                Log.W("Dong ho (" + how + "): " + c.Rect + " tru ra: " + (ex.Length > 0 ? ex : "khong"));
            }
        }

        public void Dispose()
        {
            running = false;
            rescan.Set();
            if (hookThreadId != 0) PostThreadMessage(hookThreadId, 0x0012, IntPtr.Zero, IntPtr.Zero);   // WM_QUIT
        }
    }
}
