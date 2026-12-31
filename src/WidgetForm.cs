// Widget lịch âm nằm trên màn hình nền: kéo đi đâu cũng được, chỉnh cỡ, nền và nội dung, nhớ vị trí.
// Không phụ thuộc thanh tác vụ nên dùng được cả khi taskbar Windows bị chương trình khác thay.
// Cửa sổ lớp (layered) vẽ cả nền trong suốt từng điểm ảnh; chế độ "nằm trên màn hình nền" tự nổi lên khi
// bấm Win+D hoặc nút Show desktop, giống cách Rainmeter làm (chỉ đọc cách làm, không chép code).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace LichAm
{
    public class WidgetForm : Form
    {
        public const int HienDongHo = 1, HienCanChi = 2, HienGioTot = 4, HienSuKien = 8, HienThoiTiet = 16;
        const int MacDinh = HienDongHo | HienCanChi | HienGioTot | HienSuKien | HienThoiTiet;
        static readonly string[] ThuDai = { "Chủ Nhật", "Thứ Hai", "Thứ Ba", "Thứ Tư", "Thứ Năm", "Thứ Sáu", "Thứ Bảy" };
        static readonly int[] DoDam = { 242, 200, 140, 1 };   // nền: đậm, vừa, nhạt, trong suốt (1: vẫn bấm, kéo được)
        static readonly string[] TenNen = { "Đậm", "Vừa", "Nhạt", "Trong suốt (chỉ chữ)" };
        static readonly int[] CoMau = { 80, 100, 130, 170, 220 };
        static readonly string[] TenCo = { "Nhỏ", "Vừa", "Lớn", "Rất lớn", "Cực lớn" };
        static readonly string[] TenKho = { "Gọn: một cột", "Rộng: thêm 7 ngày tới, ngày lễ, sự kiện", "Lớn: thêm biểu đồ thời tiết, dự báo 7 ngày" };
        static readonly Color SuKienMau = Color.FromArgb(0, 150, 200), TotMau = Color.FromArgb(40, 160, 70);

        public event EventHandler Clicked;   // bấm (không kéo) vào widget

        int co, hien, nen, kho;   // kho: 0 gọn (một cột), 1 rộng (thêm 7 ngày tới, sự kiện), 2 lớn (thêm biểu đồ thời tiết)
        bool keoGoc;              // đang kéo góc dưới phải để đổi khổ
        bool trenCung, khoa;
        float dpi = 1f;
        Point viTri;
        bool nhan, noi;   // nhan: đang giữ chuột trái; noi: đang nổi lên trên vì người dùng xem màn hình nền
        Point nhanTai;
        readonly Timer nhip = new Timer();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        IntPtr hookFg;
        // Đồng hồ chạy giây: phần còn lại của widget vẽ sẵn mỗi phút một lần (nenCache), mỗi giây chỉ vẽ thêm chữ giờ.
        Bitmap nenCache;
        DateTime nenLuc, lanXemThoiTiet;
        RectangleF oGio; Color mauGio; bool gioBong, boGio; float gioU;
        WinEventProc hookProc;   // giữ tham chiếu để bộ dọn rác không thu hồi

        public WidgetForm()
        {
            FormBorderStyle = FormBorderStyle.None;   // không nút thu nhỏ: Win+D, Win+M không giấu được
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "Widget lịch âm";
            co = Math.Max(60, Math.Min(300, Settings.Get("WidgetCo", 100)));
            hien = Settings.Get("WidgetHien", MacDinh);
            nen = Math.Max(0, Math.Min(3, Settings.Get("WidgetNen", 1)));
            kho = Math.Max(0, Math.Min(2, Settings.Get("WidgetKho", 2)));
            trenCung = Settings.Get("WidgetTrenCung", 0) == 1;
            khoa = Settings.Get("WidgetKhoa", 0) == 1;
            viTri = new Point(Settings.Get("WidgetX", int.MinValue), Settings.Get("WidgetY", int.MinValue));

            menu.Font = new Font("Segoe UI", 9.5f);
            menu.Opening += delegate { DungMenu(); };
            nhip.Tick += delegate { NhipDongHo(); DatNhip(); };
            Weather.Changed += delegate { VeSau(); };
            EventStore.Changed += delegate { VeSau(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x80 | 0x08000000;   // WS_EX_LAYERED | WS_EX_TOOLWINDOW (không hiện Alt+Tab) | WS_EX_NOACTIVATE
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        public bool Bat { get { return Settings.Get("Widget", 1) == 1; } }

        /// Bật hoặc tắt widget, nhớ lựa chọn cho lần mở máy sau.
        public void DatBat(bool bat)
        {
            Settings.Set("Widget", bat ? 1 : 0);
            if (bat) Hien(); else Hide();
        }

        public void Hien()
        {
            IntPtr h = Handle;   // tạo cửa sổ trước để đo DPI và vẽ trước khi hiện
            dpi = DoDpi();
            if (!TrongManHinh(viTri)) viTri = ChoMacDinh();
            Ve();
            Show();
            DatLop();
            if (hookFg == IntPtr.Zero)
            {
                hookProc = KhiDoiCuaSoChinh;
                hookFg = SetWinEventHook(3, 3, IntPtr.Zero, hookProc, 0, 0, 0);   // EVENT_SYSTEM_FOREGROUND, WINEVENT_OUTOFCONTEXT
            }
            DatNhip();
        }

        /// Màn hình đổi (rút màn hình phụ, đổi độ phân giải): widget ra ngoài thì đưa về chỗ mặc định.
        public void GiuTrongManHinh()
        {
            if (!Visible) return;
            if (!TrongManHinh(viTri)) { viTri = ChoMacDinh(); LuuViTri(); }
            dpi = DoDpi();
            Ve();
        }

        public void VeLai() { if (Visible) Ve(); }

        void VeSau()
        {
            try { if (IsHandleCreated) BeginInvoke((Action)VeLai); } catch { }
        }

        // Có đồng hồ thì nhịp đúng lúc sang giây mới, không thì mỗi phút một lần (đủ cho lúc qua ngày).
        void DatNhip()
        {
            nhip.Stop();
            if (!Visible) return;
            DateTime n = DateTime.Now;
            nhip.Interval = (hien & HienDongHo) != 0 ? Math.Max(100, 1000 - n.Millisecond + 20) : 60000;
            nhip.Start();
            if ((hien & HienThoiTiet) != 0 && (n - lanXemThoiTiet).TotalSeconds >= 50)
            {
                lanXemThoiTiet = n;
                Weather.Refresh();   // tự bỏ qua nếu số liệu còn mới
            }
        }

        // Cùng phút thì chỉ vẽ lại chữ giờ lên ảnh nền có sẵn (nhẹ), sang phút mới thì vẽ lại cả widget.
        void NhipDongHo()
        {
            if (!Visible) return;
            DateTime n = DateTime.Now;
            if (nenCache != null && n.Date == nenLuc.Date && n.Hour == nenLuc.Hour && n.Minute == nenLuc.Minute) VeGiay(n);
            else Ve();
        }

        // ---------- Vị trí ----------
        float U { get { return dpi * co / 100f; } }

        Point ChoMacDinh()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int w = (int)((kho == 0 ? 300 : 600) * U);
            return new Point(wa.Right - w - (int)(24 * dpi), wa.Top + (int)(24 * dpi));
        }

        bool TrongManHinh(Point p)
        {
            if (p.X == int.MinValue || p.Y == int.MinValue) return false;
            Rectangle r = new Rectangle(p, new Size(Math.Max(Width, 60), Math.Max(Height, 60)));
            foreach (Screen s in Screen.AllScreens)
            {
                Rectangle x = Rectangle.Intersect(s.WorkingArea, r);
                if (x.Width >= 40 && x.Height >= 40) return true;
            }
            return false;
        }

        // Thả gần mép vùng làm việc thì dính vào mép.
        void HitMep()
        {
            Rectangle b = new Rectangle(viTri, Size);
            Rectangle wa = Screen.FromRectangle(b).WorkingArea;
            int d = (int)(14 * dpi);
            int x = b.X, y = b.Y;
            if (Math.Abs(b.Left - wa.Left) < d) x = wa.Left;
            if (Math.Abs(b.Right - wa.Right) < d) x = wa.Right - b.Width;
            if (Math.Abs(b.Top - wa.Top) < d) y = wa.Top;
            if (Math.Abs(b.Bottom - wa.Bottom) < d) y = wa.Bottom - b.Height;
            if (x != b.X || y != b.Y) { viTri = new Point(x, y); Ve(); }
        }

        void LuuViTri()
        {
            Settings.Set("WidgetX", viTri.X);
            Settings.Set("WidgetY", viTri.Y);
        }

        // ---------- Lớp cửa sổ ----------
        // Trên cùng: luôn nổi trên các cửa sổ. Không thì nằm dưới mọi cửa sổ, chỉ nổi lên khi đang xem màn hình nền.
        void DatLop()
        {
            if (!IsHandleCreated) return;
            if (trenCung || noi) SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13);   // HWND_TOPMOST, NOSIZE|NOMOVE|NOACTIVATE
            else
            {
                SetWindowPos(Handle, (IntPtr)(-2), 0, 0, 0, 0, 0x13);   // HWND_NOTOPMOST
                IntPtr cho = ChoNamDuoi();
                if (cho != Handle) SetWindowPos(Handle, cho, 0, 0, 0, 0, 0x13);
            }
        }

        // Cửa sổ màn hình nền đang chứa biểu tượng: Progman, hoặc WorkerW khi Windows chuyển biểu tượng sang đó.
        internal static IntPtr ManHinhNen()
        {
            IntPtr p = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Progman", null);
            if (p != IntPtr.Zero && FindWindowEx(p, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return p;
            IntPtr w = IntPtr.Zero;
            while ((w = FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero)
                if (FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return w;
            return p;
        }

        // Chỗ đặt widget: ngay trên màn hình nền, dưới mọi cửa sổ khác. Không dùng HWND_BOTTOM vì màn hình nền
        // cũng tự xuống đáy: hai bên giành đáy thì có lúc widget nằm dưới màn hình nền, bị che rồi mới hiện lại
        // (thấy rõ khi bấm Làm mới màn hình nền). Trả về Handle nghĩa là widget đã đúng chỗ.
        IntPtr ChoNamDuoi()
        {
            IntPtr nen = ManHinhNen();
            if (nen == IntPtr.Zero) return (IntPtr)1;   // không có Explorer: HWND_BOTTOM
            IntPtr tren = GetWindow(nen, 3);               // GW_HWNDPREV: cửa sổ ngay trên màn hình nền
            if (tren == Handle) return Handle;
            if (tren == IntPtr.Zero) return IntPtr.Zero;   // HWND_TOP
            if ((GetWindowLong(tren, -20) & 8) != 0) return (IntPtr)(-2);   // trên đó chỉ có cửa sổ luôn trên cùng: HWND_NOTOPMOST
            return tren;   // chèn ngay dưới cửa sổ đó, tức là ngay trên màn hình nền
        }

        void KhiDoiCuaSoChinh(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time)
        {
            if (trenCung || !Visible) return;
            if (Control.FromHandle(hwnd) is ToolStripDropDown) return;   // menu chuột phải của widget: giữ nguyên lớp
            StringBuilder s = new StringBuilder(32);
            GetClassName(hwnd, s, 32);
            string lop = s.ToString();
            if (lop == "#32768") return;   // menu chuột phải của màn hình nền: giữ nguyên lớp, không nhảy lên xuống
            bool manHinhNen = lop == "WorkerW" || lop == "Progman";
            if (manHinhNen == noi) return;
            noi = manHinhNen;
            DatLop();
        }

        // ---------- Chuột ----------
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (TrongGoc(e.Location)) { keoGoc = true; Capture = true; return; }
            nhan = true; nhanTai = Cursor.Position;
        }

        // Góc dưới phải: kéo ra thì widget thêm nội dung (khổ rộng, khổ lớn), kéo vào thì gọn lại.
        bool TrongGoc(Point p)
        {
            int d = (int)(22 * U);
            return !khoa && p.X >= Width - d && p.Y >= Height - d;
        }

        void DatKho(int moi)
        {
            moi = Math.Max(0, Math.Min(2, moi));
            if (moi == kho) return;
            kho = moi;
            Settings.Set("WidgetKho", kho);
            Ve();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (keoGoc)
            {
                Point cp = Cursor.Position;
                float w = cp.X - Left, h = cp.Y - Top, u = U;
                DatKho(w < 440 * u ? 0 : h > 470 * u ? 2 : 1);
                return;
            }
            Cursor = TrongGoc(e.Location) ? Cursors.SizeNWSE : Cursors.Default;
            if (!nhan || khoa || e.Button != MouseButtons.Left) return;
            Point p = Cursor.Position;
            Size ds = SystemInformation.DragSize;
            if (Math.Abs(p.X - nhanTai.X) <= ds.Width && Math.Abs(p.Y - nhanTai.Y) <= ds.Height) return;
            nhan = false;
            ReleaseCapture();
            SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);   // WM_NCLBUTTONDOWN, HTCAPTION: Windows tự kéo, xong mới trả về
            viTri = Location;
            HitMep();
            LuuViTri();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (keoGoc) { keoGoc = false; Capture = false; return; }
            if (e.Button == MouseButtons.Left && nhan) { nhan = false; if (Clicked != null) Clicked(this, EventArgs.Empty); }
            else if (e.Button == MouseButtons.Right) menu.Show(Cursor.Position);
        }

        // Ctrl + lăn chuột: phóng to, thu nhỏ tự do.
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if ((ModifierKeys & Keys.Control) == 0) return;
            DatCo(co + (e.Delta > 0 ? 10 : -10));
        }

        void DatCo(int moi)
        {
            moi = Math.Max(60, Math.Min(300, moi));
            if (moi == co) return;
            co = moi;
            Settings.Set("WidgetCo", co);
            Ve();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }   // WM_MOUSEACTIVATE: MA_NOACTIVATE, bấm không giành quyền chọn
            if (m.Msg == 0x46 && !trenCung && !noi)                // WM_WINDOWPOSCHANGING: giữ nằm dưới cùng
            {
                WINDOWPOS wp = (WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(WINDOWPOS));
                if ((wp.flags & 0x4) == 0)   // không có SWP_NOZORDER: đổi thành ngay trên màn hình nền
                {
                    IntPtr cho = ChoNamDuoi();
                    if (cho == Handle) wp.flags |= 0x4; else wp.after = cho;
                    Marshal.StructureToPtr(wp, m.LParam, false);
                }
            }
            if (m.Msg == 0x2E0)   // WM_DPICHANGED: sang màn hình khác độ phóng chữ
            {
                float moi = (m.WParam.ToInt64() & 0xFFFF) / 96f;
                if (Math.Abs(moi - dpi) > 0.01f) { dpi = moi; viTri = Location; Ve(); }
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (hookFg != IntPtr.Zero) { UnhookWinEvent(hookFg); hookFg = IntPtr.Zero; }
            if (disposing) { nhip.Dispose(); menu.Dispose(); if (nenCache != null) nenCache.Dispose(); }
            base.Dispose(disposing);
        }

        // ---------- Menu chuột phải ----------
        void DungMenu()
        {
            menu.Items.Clear();
            menu.Items.Add("Mở lịch", null, delegate { if (Clicked != null) Clicked(this, EventArgs.Empty); }).Font = new Font("Segoe UI Semibold", 9.5f);
            ToolStripMenuItem nd = new ToolStripMenuItem("Nội dung hiện");
            ThemHien(nd, "Đồng hồ", HienDongHo);
            ThemHien(nd, "Can chi ngày, tháng", HienCanChi);
            ThemHien(nd, "Ngày hoàng đạo, giờ tốt", HienGioTot);
            ThemHien(nd, "Ngày lễ, sự kiện sắp tới", HienSuKien);
            ThemHien(nd, "Thời tiết", HienThoiTiet);
            menu.Items.Add(nd);
            ToolStripMenuItem mk = new ToolStripMenuItem("Khổ widget");
            for (int i = 0; i < TenKho.Length; i++)
            {
                int v = i;
                ToolStripMenuItem it = new ToolStripMenuItem(TenKho[i], null, delegate { DatKho(v); });
                it.Checked = kho == v;
                mk.DropDownItems.Add(it);
            }
            mk.DropDownItems.Add(new ToolStripSeparator());
            mk.DropDownItems.Add(new ToolStripMenuItem("Kéo góc dưới phải của widget ra hoặc vào để đổi khổ") { Enabled = false });
            menu.Items.Add(mk);
            ToolStripMenuItem mc = new ToolStripMenuItem("Cỡ chữ");
            for (int i = 0; i < CoMau.Length; i++)
            {
                int v = CoMau[i];
                ToolStripMenuItem it = new ToolStripMenuItem(TenCo[i] + " (" + v + "%)", null, delegate { DatCo(v); });
                it.Checked = co == v;
                mc.DropDownItems.Add(it);
            }
            mc.DropDownItems.Add(new ToolStripSeparator());
            mc.DropDownItems.Add(new ToolStripMenuItem("Giữ Ctrl và lăn chuột trên widget để phóng to, thu nhỏ (đang " + co + "%)") { Enabled = false });
            menu.Items.Add(mc);
            ToolStripMenuItem mn = new ToolStripMenuItem("Nền");
            for (int i = 0; i < TenNen.Length; i++)
            {
                int v = i;
                ToolStripMenuItem it = new ToolStripMenuItem(TenNen[i], null, delegate { nen = v; Settings.Set("WidgetNen", v); Ve(); });
                it.Checked = nen == v;
                mn.DropDownItems.Add(it);
            }
            menu.Items.Add(mn);
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem tc = new ToolStripMenuItem("Luôn nổi trên các cửa sổ", null, delegate
            {
                trenCung = !trenCung; noi = false; Settings.Set("WidgetTrenCung", trenCung ? 1 : 0); DatLop();
            });
            tc.Checked = trenCung;
            menu.Items.Add(tc);
            ToolStripMenuItem kh = new ToolStripMenuItem("Khoá vị trí", null, delegate { khoa = !khoa; Settings.Set("WidgetKhoa", khoa ? 1 : 0); Ve(); });
            kh.Checked = khoa;
            menu.Items.Add(kh);
            menu.Items.Add("Về góc phải màn hình", null, delegate { viTri = ChoMacDinh(); LuuViTri(); Ve(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Ẩn widget", null, delegate { DatBat(false); });
        }

        void ThemHien(ToolStripMenuItem cha, string ten, int bit)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(ten, null, delegate
            {
                hien ^= bit; Settings.Set("WidgetHien", hien); Ve(); DatNhip();
            });
            it.Checked = (hien & bit) != 0;
            cha.DropDownItems.Add(it);
        }

        // ---------- Vẽ ----------
        void Ve()
        {
            if (!IsHandleCreated) return;
            DateTime now = DateTime.Now;
            bool dongHo = (hien & HienDongHo) != 0;
            Bitmap b = TaoAnh(now, dongHo);   // có đồng hồ: ảnh chưa có chữ giờ, giữ lại làm nền cho từng giây
            if (nenCache != null) { nenCache.Dispose(); nenCache = null; }
            // Đổi khổ, đổi cỡ làm widget tràn ra ngoài màn hình thì đẩy vào trong.
            Rectangle wa = Screen.FromPoint(new Point(viTri.X + 20, viTri.Y + 20)).WorkingArea;
            int x = Math.Max(wa.Left, Math.Min(viTri.X, wa.Right - b.Width)), y = Math.Max(wa.Top, Math.Min(viTri.Y, wa.Bottom - b.Height));
            if (x != viTri.X || y != viTri.Y) { viTri = new Point(x, y); if (Visible) LuuViTri(); }
            if (dongHo) { nenCache = b; nenLuc = now; VeGiay(now); }
            else using (b) DatAnh(b);
        }

        void VeGiay(DateTime now)
        {
            using (Bitmap f = new Bitmap(nenCache))
            {
                using (Graphics g = Graphics.FromImage(f))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    VeGio(g, now.ToString("HH:mm:ss"), oGio, mauGio, gioU, gioBong);
                }
                DatAnh(f);
            }
        }

        static void VeGio(Graphics g, string gio, RectangleF r, Color mau, float u, bool bong)
        {
            using (Font f = F("Light", 26 * u)) ChuGiua(g, gio, f, mau, r, bong);
        }

        class Dong
        {
            public DateTime Ngay; public string Ten; public Color Mau;
            public Dong(DateTime d, string t, Color c) { Ngay = d; Ten = t; Mau = c; }
        }

        // Ngày lễ, sự kiện từ hôm nay tới soNgay ngày sau, gần trước xa sau.
        static List<Dong> SapToi(DateTime hom, Color le, int toiDa, int soNgay)
        {
            List<Dong> r = new List<Dong>();
            for (int n = 0; n <= soNgay && r.Count < toiDa; n++)
            {
                DateTime d = hom.AddDays(n);
                LunarDate l = Lunar.FromSolar(d);
                foreach (UserEvent ue in EventStore.On(d, l)) r.Add(new Dong(d, ue.Name, SuKienMau));
                foreach (string h in Holidays.Get(d, l)) r.Add(new Dong(d, h, le));
                if (n == 0 && l.Day == 15 && !r.Exists(delegate(Dong x) { return x.Ten.Contains("Rằm"); })) r.Add(new Dong(d, "Rằm tháng " + l.Month, le));
                if (n == 0 && l.Day == 1 && !(l.Month == 1 && !l.Leap)) r.Add(new Dong(d, "Mùng 1 tháng " + l.Month, le));
            }
            if (r.Count > toiDa) r.RemoveRange(toiDa, r.Count - toiDa);
            return r;
        }

        static string Khi(int n) { return n == 0 ? "Hôm nay" : n == 1 ? "Ngày mai" : "Còn " + n + " ngày"; }

        // Mọi thứ cần để vẽ một lần: tỉ lệ, màu, phông và danh sách việc vẽ (đo trước, vẽ sau khi biết cỡ ảnh).
        class Nen
        {
            public float u; public bool trong; public Theme th;
            public Color chu, phu, le;
            public Font fTieuDe, fSo, fThang, fChu, fNho, fDo, fRatNho;
            public readonly List<Action<Graphics>> ve = new List<Action<Graphics>>();
            public void Them(Action<Graphics> a) { ve.Add(a); }
        }

        static void ve_vach(Nen c, float x1, float x2, float y)
        {
            Color m = Color.FromArgb(c.trong ? 60 : 110, c.trong ? Color.White : c.th.Border);   // vạch mờ cho thoáng
            float u = c.u;
            c.Them(delegate(Graphics g) { using (Pen p = new Pen(m, Math.Max(1f, u))) g.DrawLine(p, x1, y, x2, y); });
        }

        /// Vẽ toàn bộ widget cho thời điểm now (dùng riêng được để chụp thử).
        internal Bitmap TaoAnh(DateTime now) { return TaoAnh(now, false); }

        // boGioChu: để trống chỗ đồng hồ (chữ giờ vẽ riêng mỗi giây).
        Bitmap TaoAnh(DateTime now, bool boGioChu)
        {
            boGio = boGioChu;
            Nen c = new Nen();
            float u = c.u = U;
            Theme th = c.th = Theme.Current();
            bool trong = c.trong = nen == 3;
            c.chu = trong ? Color.White : th.Text;
            c.phu = trong ? Color.FromArgb(225, 225, 225) : th.SubText;
            c.le = trong ? Color.FromArgb(255, 170, 120) : th.Holiday;
            c.fTieuDe = F("Semibold", 14 * u); c.fSo = F("Light", 48 * u); c.fThang = F("", 15.5f * u);   // nét mảnh, nhẹ
            c.fChu = F("", 13 * u); c.fNho = F("", 12 * u); c.fDo = F("Light", 24 * u); c.fRatNho = F("", 10.5f * u);

            float pad = 18 * u, wTrai = 300 * u, w = kho == 0 ? wTrai : 600 * u;
            WeatherData wx = Weather.Data;
            bool coThoiTiet = (hien & HienThoiTiet) != 0 && Weather.HasPlace && wx != null && (now - wx.Fetched).TotalHours < 6;
            bool bieuDo = kho == 2 && coThoiTiet;
            float yTrai = CotTrai(c, now, pad, wTrai - 2 * pad, pad - 2 * u, kho == 0, coThoiTiet && !bieuDo);
            float y = yTrai;
            if (kho > 0)
            {
                float xp = wTrai + 4 * u;
                c.Them(delegate(Graphics g) { using (Pen p = new Pen(Color.FromArgb(c.trong ? 50 : 90, c.trong ? Color.White : c.th.Border), Math.Max(1f, u))) g.DrawLine(p, wTrai - 6 * u, pad, wTrai - 6 * u, yTrai - 10 * u); });
                y = Math.Max(y, CotPhai(c, now.Date, xp, w - pad - xp, pad, kho == 2 ? 9 : 6));
            }
            if (bieuDo) y = PhanThoiTiet(c, now, wx, pad, w - 2 * pad, y);
            y += pad - 4 * u;

            int W = (int)Math.Ceiling(w), H = (int)Math.Ceiling(y);
            Bitmap bmp = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;   // ClearType không vẽ đúng trên nền trong suốt
                g.Clear(Color.Transparent);
                using (GraphicsPath p = Theme.RoundRect(new RectangleF(0.5f, 0.5f, W - 1.5f, H - 1.5f), 18 * u))
                {
                    using (SolidBrush b = new SolidBrush(trong ? Color.FromArgb(1, 0, 0, 0) : Color.FromArgb(DoDam[nen], th.Back))) g.FillPath(b, p);
                    if (!trong) using (Pen pen = new Pen(Color.FromArgb(Math.Min(255, DoDam[nen] + 20), th.Border), 1f)) g.DrawPath(pen, p);
                }
                foreach (Action<Graphics> a in c.ve) a(g);
                // Góc kéo đổi khổ: ba chấm mờ ở góc dưới phải
                if (!khoa)
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(trong ? 150 : 110, trong ? Color.White : th.SubText)))
                        for (int i = 0; i < 3; i++)
                            for (int j = 0; j <= i; j++)
                                g.FillEllipse(b, W - (7 + 4.5f * j) * u, H - (7 + 4.5f * (i - j)) * u, 2.2f * u, 2.2f * u);
            }
            foreach (Font f in new[] { c.fTieuDe, c.fSo, c.fThang, c.fChu, c.fNho, c.fDo, c.fRatNho }) f.Dispose();
            return bmp;
        }

        // Cột chính: giờ, thứ ngày, ngày âm lớn, can chi, giờ tốt; khổ gọn có thêm sự kiện và thời tiết ngắn.
        float CotTrai(Nen c, DateTime now, float x, float iw, float y, bool coSuKien, bool coThoiTiet)
        {
            float u = c.u; bool trong = c.trong; Theme th = c.th; Color chu = c.chu, phu = c.phu;
            DateTime hom = now.Date;
            LunarDate l = Lunar.FromSolar(hom);
            int jd = Lunar.JdFromDate(hom);
            bool dacBiet = l.Day == 1 || l.Day == 15;
            Color mauSo = dacBiet ? (th.Dark || trong ? Color.FromArgb(255, 110, 90) : Color.FromArgb(200, 50, 35)) : (trong ? Color.FromArgb(150, 205, 255) : th.Accent);

            if ((hien & HienDongHo) != 0)
            {
                // Đồng hồ ở giữa, chạy giây, nhỏ, màu nhạt, có vạch ngăn bên dưới để không lẫn với số ngày dương
                RectangleF r = new RectangleF(x, y, iw, 34 * u);
                oGio = r; mauGio = phu; gioBong = trong; gioU = u;
                if (!boGio) { string gio = now.ToString("HH:mm:ss"); c.Them(delegate(Graphics g) { VeGio(g, gio, r, phu, u, trong); }); }
                y += 34 * u;
                ve_vach(c, x, x + iw, y); y += 10 * u;
            }
            // Dương trên, âm dưới: hai số ngày cùng cỡ, chữ bên phải cùng một cột cho cân đối.
            string soDuong = hom.Day.ToString(), so = l.Day.ToString();
            float soW = Math.Max(Math.Max(DoRongSo(soDuong, c.fSo), DoRongSo(so, c.fSo)), 27 * u);
            float xr = x + soW + 12 * u, wr = x + iw - xr, lech = 9 * u;   // lech: số canh giữa theo hai dòng chữ đầu bên phải
            bool nghi = hom.DayOfWeek == DayOfWeek.Sunday || Holidays.IsDayOff(hom, l);
            Color mauDuong = nghi ? (trong ? Color.FromArgb(255, 150, 140) : th.Sunday) : chu;
            string thu = ThuDai[(int)hom.DayOfWeek], thangDuong = "Tháng " + hom.Month + " năm " + hom.Year;
            float yd = y;
            c.Them(delegate(Graphics g)
            {
                VeSo(g, soDuong, c.fSo, mauDuong, new PointF(x, yd - lech), trong);
                Chu(g, thu, c.fThang, mauDuong, new RectangleF(xr, yd + 4 * u, wr, 24 * u), trong);
                Chu(g, thangDuong, c.fChu, phu, new RectangleF(xr, yd + 28 * u, wr, 20 * u), trong);
            });
            y += 52 * u;
            ve_vach(c, x, x + iw, y); y += 10 * u;   // vạch mảnh ngăn dương, âm

            float ys = y;
            string thang = "Tháng " + l.Month + (l.Leap ? " nhuận" : "") + " âm lịch";
            string nam = "Năm " + Lunar.CanChiNam(l.Year) + (dacBiet ? (l.Day == 1 ? " · mùng 1" : " · ngày rằm") : "");
            bool cc = (hien & HienCanChi) != 0;
            string canChi = "Ngày " + Lunar.CanChiNgay(jd) + " · tháng " + Lunar.CanChiThang(l.Month, l.Year);
            c.Them(delegate(Graphics g)
            {
                VeSo(g, so, c.fSo, mauSo, new PointF(x, ys - lech), trong);
                float yy = ys + 4 * u;
                Chu(g, thang, c.fThang, chu, new RectangleF(xr, yy, wr, 24 * u), trong); yy += 24 * u;
                Chu(g, nam, c.fChu, phu, new RectangleF(xr, yy, wr, 20 * u), trong); yy += 20 * u;
                if (cc) Chu(g, canChi, c.fNho, phu, new RectangleF(xr, yy, wr, 36 * u), trong, true);
            });
            float cao = 4 * u + 24 * u + 20 * u + (cc ? DoCao(canChi, c.fNho, wr) : 0);
            y += Math.Max(48 * u, cao) + 6 * u;

            if ((hien & HienGioTot) != 0)
            {
                ve_vach(c, x, x + iw, y + 2 * u); y += 10 * u;
                bool tot = Almanac.HoangDao(jd, l);
                string ngay = (tot ? "Ngày hoàng đạo" : "Ngày hắc đạo") + " · " + Almanac.TenThan(jd, l);
                List<string> gs = Almanac.GioHoangDao(jd);
                for (int i = 0; i < gs.Count; i++) gs[i] = gs[i].Substring(0, gs[i].IndexOf(' '));   // "Tý (23–1h)" -> "Tý"
                string gio = "Giờ tốt: " + string.Join(", ", gs.ToArray());
                float y1 = y, h2 = DoCao(gio, c.fNho, iw);
                Color mt = tot ? (trong ? Color.FromArgb(130, 230, 140) : TotMau) : phu;
                c.Them(delegate(Graphics g)
                {
                    Chu(g, ngay, c.fChu, mt, new RectangleF(x, y1, iw, 20 * u), trong);
                    Chu(g, gio, c.fNho, phu, new RectangleF(x, y1 + 20 * u, iw, h2 + 2 * u), trong, true);
                });
                y += 20 * u + h2 + 4 * u;
            }

            // Khổ rộng: cột chính có chỗ, thêm tiết khí và số ngày đến Tết.
            if (!coSuKien)
            {
                ve_vach(c, x, x + iw, y + 2 * u); y += 10 * u;
                string tiet = "Tiết " + Almanac.TietKhi[Almanac.TietKhiIndex(jd)];
                DateTime tet = Lunar.ToSolar(1, 1, l.Year + 1, false);
                int conTet = (tet - hom).Days;
                string dongTet = "Tết " + Lunar.CanChiNam(l.Year + 1) + ": còn " + conTet + " ngày (" + tet.ToString("dd/MM/yyyy") + ")";
                float y1 = y;
                c.Them(delegate(Graphics g)
                {
                    Chu(g, tiet, c.fChu, chu, new RectangleF(x, y1, iw, 20 * u), trong);
                    Chu(g, dongTet, c.fNho, phu, new RectangleF(x, y1 + 20 * u, iw, 20 * u), trong);
                });
                y += 42 * u;
            }

            if (coSuKien && (hien & HienSuKien) != 0)
            {
                List<Dong> ds = SapToi(hom, c.le, 4, 30);
                if (ds.Count > 0)
                {
                    if ((hien & HienGioTot) == 0) { ve_vach(c, x, x + iw, y + 2 * u); y += 10 * u; } else y += 2 * u;
                    foreach (Dong d in ds) y = DongSuKien(c, d, hom, x, iw, y);
                }
            }

            if (coThoiTiet)
            {
                WeatherData wx = Weather.Data;
                ve_vach(c, x, x + iw, y + 2 * u); y += 10 * u;
                float y1 = y;
                string mota = Weather.MoTa(wx.Code), noiXem = Weather.Place, doC = Math.Round(wx.Temp) + "°";
                bool toi = th.Dark || trong;
                c.Them(delegate(Graphics g)
                {
                    Weather.DrawIcon(g, new RectangleF(x, y1, 34 * u, 34 * u), wx.Code, wx.IsDay, toi);
                    Chu(g, doC, c.fDo, chu, new RectangleF(x + 42 * u, y1 + 2 * u, 60 * u, 30 * u), trong);
                    Chu(g, mota, c.fChu, chu, new RectangleF(x + 100 * u, y1, iw - 100 * u, 18 * u), trong);
                    Chu(g, noiXem, c.fNho, phu, new RectangleF(x + 100 * u, y1 + 17 * u, iw - 100 * u, 18 * u), trong);
                });
                y += 38 * u;
            }
            return y;
        }

        float DongSuKien(Nen c, Dong d, DateTime hom, float x, float iw, float y)
        {
            float u = c.u; bool trong = c.trong;
            int n = (d.Ngay - hom).Days;
            string khi = Khi(n);
            Color chu = c.chu, phu = c.phu;
            c.Them(delegate(Graphics g)
            {
                using (SolidBrush br = new SolidBrush(d.Mau)) g.FillEllipse(br, x + 1 * u, y + 7 * u, 7 * u, 7 * u);
                Chu(g, khi, c.fNho, n == 0 ? chu : phu, new RectangleF(x + 14 * u, y + 1 * u, 74 * u, 20 * u), trong);
                Chu(g, d.Ten, c.fNho, chu, new RectangleF(x + 88 * u, y + 1 * u, iw - 88 * u, 20 * u), trong);
            });
            return y + 21 * u;
        }

        // Cột thêm của khổ rộng: 7 ngày tới (ngày âm, hoàng đạo, lễ) và các sự kiện xa hơn.
        float CotPhai(Nen c, DateTime hom, float x, float iw, float y, int soSuKien)
        {
            float u = c.u; bool trong = c.trong; Theme th = c.th; Color chu = c.chu, phu = c.phu;
            Color tot = trong ? Color.FromArgb(130, 230, 140) : TotMau, cn = trong ? Color.FromArgb(255, 150, 140) : th.Sunday;
            float yt = y;
            c.Them(delegate(Graphics g) { Chu(g, "7 ngày tới", c.fTieuDe, chu, new RectangleF(x, yt, iw, 22 * u), trong); });
            y += 26 * u;
            for (int n = 1; n <= 7; n++)
            {
                DateTime d = hom.AddDays(n);
                LunarDate l = Lunar.FromSolar(d);
                int jd = Lunar.JdFromDate(d);
                bool hd = Almanac.HoangDao(jd, l);
                List<string> ten = new List<string>();
                foreach (UserEvent ue in EventStore.On(d, l)) ten.Add(ue.Name);
                bool coSk = ten.Count > 0;
                ten.AddRange(Holidays.Get(d, l));
                if (l.Day == 1 || l.Day == 15) ten.Add(l.Day == 1 ? "Mùng 1" : "Rằm");
                string thu = ThuNgan[(int)d.DayOfWeek] + " " + d.ToString("dd/MM");
                string am = l.Day + "/" + l.Month + (l.Leap ? "n" : "");
                string ghi = string.Join(" · ", ten.ToArray());
                Color mGhi = coSk ? SuKienMau : c.le;
                bool chuNhat = d.DayOfWeek == DayOfWeek.Sunday || Holidays.IsDayOff(d, l);
                float y1 = y;
                c.Them(delegate(Graphics g)
                {
                    Chu(g, thu, c.fNho, chuNhat ? cn : chu, new RectangleF(x, y1, 70 * u, 20 * u), trong);
                    Chu(g, am, c.fNho, phu, new RectangleF(x + 70 * u, y1, 46 * u, 20 * u), trong);
                    if (hd) using (SolidBrush b = new SolidBrush(tot)) g.FillRectangle(b, x + 70 * u, y1 + 17 * u, 12 * u, 2 * u);
                    if (ghi.Length > 0) Chu(g, ghi, c.fNho, mGhi, new RectangleF(x + 118 * u, y1, iw - 118 * u, 20 * u), trong);
                });
                y += 21 * u;
            }
            if ((hien & HienSuKien) != 0)
            {
                // Sự kiện từ hôm nay đến 60 ngày tới (bỏ những cái đã nằm trong 7 ngày ở trên, trừ hôm nay).
                List<Dong> ds = SapToi(hom, c.le, 40, 60);
                ds.RemoveAll(delegate(Dong d) { int n = (d.Ngay - hom).Days; return n >= 1 && n <= 7; });
                if (ds.Count > soSuKien) ds.RemoveRange(soSuKien, ds.Count - soSuKien);
                if (ds.Count > 0)
                {
                    y += 6 * u;
                    float yh = y;
                    c.Them(delegate(Graphics g) { Chu(g, "Ngày lễ, sự kiện", c.fTieuDe, chu, new RectangleF(x, yh, iw, 22 * u), trong); });
                    y += 26 * u;
                    foreach (Dong d in ds) y = DongSuKien(c, d, hom, x, iw, y);
                }
            }
            return y;
        }

        static readonly string[] ThuNgan = { "CN", "T2", "T3", "T4", "T5", "T6", "T7" };
        static readonly Color NhietMau = Color.FromArgb(230, 120, 30), MuaMau = Color.FromArgb(40, 130, 215);

        // Phần thời tiết của khổ lớn: hiện tại, biểu đồ 24 giờ (nhiệt độ, khả năng mưa) và dự báo 7 ngày.
        float PhanThoiTiet(Nen c, DateTime now, WeatherData wx, float x, float iw, float y)
        {
            float u = c.u; bool trong = c.trong; Theme th = c.th; Color chu = c.chu, phu = c.phu;
            bool toi = th.Dark || trong;
            Color nhiet = trong ? Color.FromArgb(255, 170, 90) : NhietMau, mua = trong ? Color.FromArgb(120, 190, 255) : MuaMau;
            ve_vach(c, x, x + iw, y + 2 * u); y += 12 * u;

            float y0 = y;
            int hi = wx.HourIndex(now);
            string mota = Weather.MoTa(wx.Code) + " · " + Weather.Place;
            string phuDe = "Cảm giác " + Math.Round(wx.Feels) + "° · Ẩm " + Math.Round(wx.Humidity) + "%" + (hi >= 0 ? " · Mưa " + wx.HourRain[hi] + "%" : "") + " · Open-Meteo " + wx.Fetched.ToString("HH:mm");
            string doC = Math.Round(wx.Temp) + "°";
            c.Them(delegate(Graphics g)
            {
                Weather.DrawIcon(g, new RectangleF(x, y0, 38 * u, 38 * u), wx.Code, wx.IsDay, toi);
                Chu(g, doC, c.fDo, chu, new RectangleF(x + 46 * u, y0 + 3 * u, 60 * u, 30 * u), trong);
                Chu(g, mota, c.fChu, chu, new RectangleF(x + 104 * u, y0, iw - 104 * u, 20 * u), trong);
                Chu(g, phuDe, c.fNho, phu, new RectangleF(x + 104 * u, y0 + 19 * u, iw - 104 * u, 20 * u), trong);
            });
            y += 46 * u;

            // Biểu đồ 24 giờ: đường nhiệt độ ở trên, cột khả năng mưa ở dưới, chung trục giờ, ghi số mỗi 3 giờ.
            int first = hi, n = first < 0 ? 0 : Math.Min(25, wx.HourTime.Length - first);
            if (n >= 2)
            {
                float yTop = y + 16 * u, yTemp1 = y + 70 * u, yAxis = y + 112 * u, rainH = 30 * u;
                float x0 = x + 12 * u, step = (iw - 24 * u) / (n - 1);
                double lo = double.MaxValue, hiT = double.MinValue;
                for (int i = 0; i < n; i++) { double t = wx.HourTemp[first + i]; lo = Math.Min(lo, t); hiT = Math.Max(hiT, t); }
                if (hiT - lo < 4) { double mid = (hiT + lo) / 2; lo = mid - 2; hiT = mid + 2; }
                PointF[] pts = new PointF[n];
                for (int i = 0; i < n; i++) pts[i] = new PointF(x0 + i * step, (float)(yTemp1 - (wx.HourTemp[first + i] - lo) / (hiT - lo) * (yTemp1 - yTop)));
                double[] temp = wx.HourTemp, rain = wx.HourRain; DateTime[] gio = wx.HourTime;
                Color truc = trong ? Color.FromArgb(110, 255, 255, 255) : th.Border;
                c.Them(delegate(Graphics g)
                {
                    using (Pen p = new Pen(truc, Math.Max(1f, u))) g.DrawLine(p, x, yAxis, x + iw, yAxis);
                    for (int i = 0; i < n; i++)
                    {
                        float bw = Math.Max(2f, step - 3 * u), bh = (float)(rain[first + i] / 100 * rainH);
                        if (bh >= 1) using (SolidBrush b = new SolidBrush(mua)) g.FillRectangle(b, pts[i].X - bw / 2, yAxis - bh, bw, bh);
                    }
                    using (Pen p = new Pen(nhiet, Math.Max(2f, 2f * u))) { p.LineJoin = LineJoin.Round; g.DrawLines(p, pts); }
                    using (StringFormat giua = new StringFormat())
                    {
                        giua.Alignment = StringAlignment.Center;
                        for (int i = 0; i < n; i += 3)
                        {
                            using (SolidBrush b = new SolidBrush(nhiet)) g.FillEllipse(b, pts[i].X - 3 * u, pts[i].Y - 3 * u, 6 * u, 6 * u);
                            ChuGiua(g, Math.Round(temp[first + i]) + "°", c.fRatNho, chu, new RectangleF(pts[i].X - 20 * u, pts[i].Y - 18 * u, 40 * u, 16 * u), trong);
                            double r = rain[first + i];
                            if (r >= 10) ChuGiua(g, r + "%", c.fRatNho, mua, new RectangleF(pts[i].X - 20 * u, yAxis - (float)(r / 100 * rainH) - 15 * u, 40 * u, 14 * u), trong);
                            ChuGiua(g, i == 0 ? "Bây giờ" : gio[first + i].Hour + "h", c.fRatNho, phu, new RectangleF(pts[i].X - 24 * u, yAxis + 3 * u, 48 * u, 15 * u), trong);
                        }
                    }
                });
                y = yAxis + 22 * u;
            }

            // Dự báo các ngày: mỗi ngày một cột (thứ, hình, cao nhất, thấp nhất, mưa).
            List<int> ngay = new List<int>();
            for (int i = 0; i < wx.DayTime.Length && ngay.Count < 7; i++) if (wx.DayTime[i] >= now.Date) ngay.Add(i);
            if (ngay.Count > 0)
            {
                float cw = iw / ngay.Count, y1 = y + 4 * u;
                c.Them(delegate(Graphics g)
                {
                    for (int k = 0; k < ngay.Count; k++)
                    {
                        int i = ngay[k];
                        DateTime d = wx.DayTime[i];
                        float cx = x + k * cw;
                        string ten = d == now.Date ? "Hôm nay" : ThuNgan[(int)d.DayOfWeek] + " " + d.Day + "/" + d.Month;
                        ChuGiua(g, ten, c.fRatNho, d.DayOfWeek == DayOfWeek.Sunday ? (trong ? Color.FromArgb(255, 150, 140) : th.Sunday) : phu, new RectangleF(cx, y1, cw, 16 * u), trong);
                        Weather.DrawIcon(g, new RectangleF(cx + cw / 2 - 13 * u, y1 + 17 * u, 26 * u, 26 * u), (int)wx.DayCode[i], true, toi);
                        ChuGiua(g, Math.Round(wx.DayMax[i]) + "° / " + Math.Round(wx.DayMin[i]) + "°", c.fNho, chu, new RectangleF(cx, y1 + 45 * u, cw, 18 * u), trong);
                        ChuGiua(g, "Mưa " + wx.DayRain[i] + "%", c.fRatNho, mua, new RectangleF(cx, y1 + 63 * u, cw, 16 * u), trong);
                    }
                });
                y = y1 + 80 * u;
            }
            return y;
        }

        static void ChuGiua(Graphics g, string s, Font f, Color c, RectangleF r, bool bong)
        {
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap; sf.Trimming = StringTrimming.EllipsisCharacter;
                if (bong) using (SolidBrush b = new SolidBrush(Color.FromArgb(170, 0, 0, 0))) g.DrawString(s, f, b, new RectangleF(r.X + 1, r.Y + 1, r.Width, r.Height), sf);
                using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, r, sf);
            }
        }

        // Số ngày âm lớn: đo và vẽ cùng một kiểu (sát chữ, không cắt), vẽ ở một điểm chứ không trong khung.
        // Trước đây đo sát chữ nhưng vẽ trong khung có lề và cắt bớt chữ thừa nên ngày hai chữ số chỉ còn chữ đầu (23 thành 2).
        static StringFormat KieuSo()
        {
            StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone();
            sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            sf.Trimming = StringTrimming.None;
            return sf;
        }

        internal static float DoRongSo(string so, Font f)
        {
            using (Bitmap t = new Bitmap(1, 1)) using (Graphics g = Graphics.FromImage(t)) using (StringFormat sf = KieuSo())
            {
                g.TextRenderingHint = TextRenderingHint.AntiAlias;   // cùng kiểu với lúc vẽ
                return g.MeasureString(so, f, PointF.Empty, sf).Width;
            }
        }

        internal static void VeSo(Graphics g, string so, Font f, Color c, PointF p, bool bong)
        {
            using (StringFormat sf = KieuSo())
            {
                if (bong)
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
                    {
                        float d = Math.Max(1f, Math.Min(2.5f, f.Size / 20f));
                        g.DrawString(so, f, b, new PointF(p.X + d, p.Y + d), sf);
                    }
                using (SolidBrush b = new SolidBrush(c)) g.DrawString(so, f, b, p, sf);
            }
        }

        static Font F(string kieu, float px)
        {
            string ten = "Segoe UI" + (kieu.Length > 0 ? " " + kieu : "");
            return new Font(ten, Math.Max(6f, px), GraphicsUnit.Pixel);
        }

        static float DoCao(string s, Font f, float rong)
        {
            using (Bitmap t = new Bitmap(1, 1)) using (Graphics g = Graphics.FromImage(t))
                return g.MeasureString(s, f, (int)rong).Height;
        }

        // Chữ có bóng mờ khi nền trong suốt để đọc được trên mọi hình nền.
        static void Chu(Graphics g, string s, Font f, Color c, RectangleF r, bool bong, bool xuongDong = false)
        {
            using (StringFormat sf = new StringFormat())
            {
                if (!xuongDong) { sf.FormatFlags = StringFormatFlags.NoWrap; sf.Trimming = StringTrimming.EllipsisCharacter; }
                if (bong)
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
                    {
                        float d = Math.Max(1f, Math.Min(2.5f, f.Size / 20f));
                        g.DrawString(s, f, b, new RectangleF(r.X + d, r.Y + d, r.Width, r.Height), sf);
                    }
                using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, r, sf);
            }
        }

        void DatAnh(Bitmap b)
        {
            IntPtr man = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(man), hb = IntPtr.Zero, cu = IntPtr.Zero;
            try
            {
                hb = b.GetHbitmap(Color.FromArgb(0));
                cu = SelectObject(mem, hb);
                PT dich = new PT { x = viTri.X, y = viTri.Y }, goc = new PT();
                SZ co_ = new SZ { cx = b.Width, cy = b.Height };
                BLEND bl = new BLEND { op = 0, flags = 0, alpha = 255, format = 1 };   // AC_SRC_OVER, AC_SRC_ALPHA
                UpdateLayeredWindow(Handle, man, ref dich, ref co_, mem, ref goc, 0, ref bl, 2);   // ULW_ALPHA
                UpdateBounds(viTri.X, viTri.Y, b.Width, b.Height);   // WinForms không tự biết cửa sổ vừa đổi chỗ, đổi cỡ
            }
            finally
            {
                if (cu != IntPtr.Zero) SelectObject(mem, cu);
                if (hb != IntPtr.Zero) DeleteObject(hb);
                DeleteDC(mem);
                ReleaseDC(IntPtr.Zero, man);
            }
        }

        float DoDpi()
        {
            try { uint d = GetDpiForWindow(Handle); if (d > 0) return d / 96f; } catch { }
            using (Graphics g = CreateGraphics()) return g.DpiX / 96f;
        }

        // ---------- Win32 ----------
        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT p, ref SZ s, IntPtr src, ref PT ps, int key, ref BLEND b, int flags);
        [StructLayout(LayoutKind.Sequential)] struct PT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte op, flags, alpha, format; }
        [StructLayout(LayoutKind.Sequential)] struct WINDOWPOS { public IntPtr hwnd, after; public int x, y, cx, cy; public uint flags; }
    }
}
