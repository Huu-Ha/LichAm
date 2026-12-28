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
        static readonly Color SuKienMau = Color.FromArgb(0, 150, 200), TotMau = Color.FromArgb(40, 160, 70);

        public event EventHandler Clicked;   // bấm (không kéo) vào widget

        int co, hien, nen;
        bool trenCung, khoa;
        float dpi = 1f;
        Point viTri;
        bool nhan, noi;   // nhan: đang giữ chuột trái; noi: đang nổi lên trên vì người dùng xem màn hình nền
        Point nhanTai;
        readonly Timer nhip = new Timer();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        IntPtr hookFg;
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
            trenCung = Settings.Get("WidgetTrenCung", 0) == 1;
            khoa = Settings.Get("WidgetKhoa", 0) == 1;
            viTri = new Point(Settings.Get("WidgetX", int.MinValue), Settings.Get("WidgetY", int.MinValue));

            menu.Font = new Font("Segoe UI", 9.5f);
            menu.Opening += delegate { DungMenu(); };
            nhip.Tick += delegate { VeLai(); DatNhip(); };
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

        // Có đồng hồ thì vẽ lại đúng lúc sang phút mới, không thì mỗi phút một lần (đủ cho lúc qua ngày).
        void DatNhip()
        {
            nhip.Stop();
            if (!Visible) return;
            DateTime n = DateTime.Now;
            nhip.Interval = (hien & HienDongHo) != 0 ? Math.Max(200, 60000 - (n.Second * 1000 + n.Millisecond) + 50) : 60000;
            nhip.Start();
            if ((hien & HienThoiTiet) != 0) Weather.Refresh();   // tự bỏ qua nếu số liệu còn mới
        }

        // ---------- Vị trí ----------
        float U { get { return dpi * co / 100f; } }

        Point ChoMacDinh()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int w = (int)(300 * U);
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
                SetWindowPos(Handle, (IntPtr)1, 0, 0, 0, 0, 0x13);      // HWND_BOTTOM
            }
        }

        void KhiDoiCuaSoChinh(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time)
        {
            if (trenCung || !Visible) return;
            StringBuilder s = new StringBuilder(32);
            GetClassName(hwnd, s, 32);
            string lop = s.ToString();
            bool manHinhNen = lop == "WorkerW" || lop == "Progman";
            if (manHinhNen == noi) return;
            noi = manHinhNen;
            DatLop();
        }

        // ---------- Chuột ----------
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { nhan = true; nhanTai = Cursor.Position; }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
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
                if ((wp.flags & 0x4) == 0) { wp.after = (IntPtr)1; Marshal.StructureToPtr(wp, m.LParam, false); }   // không có SWP_NOZORDER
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
            if (disposing) { nhip.Dispose(); menu.Dispose(); }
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
            ToolStripMenuItem mc = new ToolStripMenuItem("Cỡ");
            for (int i = 0; i < CoMau.Length; i++)
            {
                int v = CoMau[i];
                ToolStripMenuItem it = new ToolStripMenuItem(TenCo[i] + " (" + v + "%)", null, delegate { DatCo(v); });
                it.Checked = co == v;
                mc.DropDownItems.Add(it);
            }
            mc.DropDownItems.Add(new ToolStripSeparator());
            mc.DropDownItems.Add(new ToolStripMenuItem("Giữ Ctrl và lăn chuột trên widget để chỉnh tự do (đang " + co + "%)") { Enabled = false });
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
            ToolStripMenuItem kh = new ToolStripMenuItem("Khoá vị trí", null, delegate { khoa = !khoa; Settings.Set("WidgetKhoa", khoa ? 1 : 0); });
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
            using (Bitmap b = TaoAnh(DateTime.Now)) DatAnh(b);
        }

        class Dong
        {
            public DateTime Ngay; public string Ten; public Color Mau;
            public Dong(DateTime d, string t, Color c) { Ngay = d; Ten = t; Mau = c; }
        }

        // Ngày lễ, sự kiện hôm nay và 30 ngày tới, gần trước xa sau.
        static List<Dong> SapToi(DateTime hom, Color le, int toiDa)
        {
            List<Dong> r = new List<Dong>();
            for (int n = 0; n <= 30 && r.Count < toiDa; n++)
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

        /// Vẽ toàn bộ widget cho thời điểm now (dùng riêng được để chụp thử).
        internal Bitmap TaoAnh(DateTime now)
        {
            float u = U;
            Theme th = Theme.Current();
            bool trong = nen == 3;
            Color chu = trong ? Color.White : th.Text, phu = trong ? Color.FromArgb(225, 225, 225) : th.SubText;
            Color le = trong ? Color.FromArgb(255, 170, 120) : th.Holiday;
            DateTime hom = now.Date;
            LunarDate l = Lunar.FromSolar(hom);
            int jd = Lunar.JdFromDate(hom);
            bool dacBiet = l.Day == 1 || l.Day == 15;
            Color mauSo = dacBiet ? (th.Dark || trong ? Color.FromArgb(255, 110, 90) : Color.FromArgb(200, 50, 35)) : (trong ? Color.FromArgb(150, 205, 255) : th.Accent);

            float w = 300 * u, pad = 16 * u, iw = w - 2 * pad;
            Font fGio = F("Semibold", 38 * u), fTieuDe = F("Semibold", 15 * u), fSo = F("Semibold", 64 * u), fThang = F("Semibold", 16 * u),
                fChu = F("", 13 * u), fNho = F("", 12 * u), fDo = F("Semibold", 20 * u);
            List<Action<Graphics>> ve = new List<Action<Graphics>>();
            float y = pad - 2 * u;

            // Đồng hồ và thứ, ngày dương
            if ((hien & HienDongHo) != 0)
            {
                string gio = now.ToString("HH:mm");
                float yg = y;
                ve.Add(delegate(Graphics g) { Chu(g, gio, fGio, chu, new RectangleF(pad - 3 * u, yg, iw, 52 * u), trong); });
                y += 50 * u;
            }
            string tieuDe = ThuDai[(int)hom.DayOfWeek] + ", " + hom.ToString("dd/MM/yyyy");
            float yt = y;
            ve.Add(delegate(Graphics g) { Chu(g, tieuDe, fTieuDe, chu, new RectangleF(pad, yt, iw, 22 * u), trong); });
            y += 26 * u;

            // Khối ngày âm: số lớn bên trái, tháng, năm, can chi bên phải
            string so = l.Day.ToString();
            float soW;
            using (Bitmap t = new Bitmap(1, 1)) using (Graphics g = Graphics.FromImage(t)) soW = Math.Max(g.MeasureString(so, fSo, PointF.Empty, StringFormat.GenericTypographic).Width, 34 * u);
            float ys = y, xr = pad + soW + 14 * u, wr = w - pad - xr;
            string thang = "Tháng " + l.Month + (l.Leap ? " nhuận" : "") + " âm lịch";
            string nam = "Năm " + Lunar.CanChiNam(l.Year) + (dacBiet ? (l.Day == 1 ? " · mùng 1" : " · ngày rằm") : "");
            bool cc = (hien & HienCanChi) != 0;
            string canChi = "Ngày " + Lunar.CanChiNgay(jd) + " · tháng " + Lunar.CanChiThang(l.Month, l.Year);
            ve.Add(delegate(Graphics g)
            {
                Chu(g, so, fSo, mauSo, new RectangleF(pad - 4 * u, ys - 8 * u, soW + 12 * u, 80 * u), trong);
                float yy = ys + 4 * u;
                Chu(g, thang, fThang, chu, new RectangleF(xr, yy, wr, 24 * u), trong); yy += 24 * u;
                Chu(g, nam, fChu, phu, new RectangleF(xr, yy, wr, 20 * u), trong); yy += 20 * u;
                if (cc) Chu(g, canChi, fNho, phu, new RectangleF(xr, yy, wr, 36 * u), trong, true);
            });
            float cao = 4 * u + 24 * u + 20 * u + (cc ? DoCao(canChi, fNho, wr) : 0);
            y += Math.Max(72 * u, cao) + 6 * u;

            bool coVach = false;
            Action vach = delegate
            {
                float yv = y + 2 * u;
                ve.Add(delegate(Graphics g) { using (Pen p = new Pen(Color.FromArgb(trong ? 110 : 255, trong ? Color.White : th.Border), Math.Max(1f, u))) g.DrawLine(p, pad, yv, w - pad, yv); });
                y += 10 * u; coVach = true;
            };

            // Hoàng đạo và giờ tốt
            if ((hien & HienGioTot) != 0)
            {
                vach();
                bool tot = Almanac.HoangDao(jd, l);
                string ngay = (tot ? "Ngày hoàng đạo" : "Ngày hắc đạo") + " · " + Almanac.TenThan(jd, l);
                List<string> gs = Almanac.GioHoangDao(jd);
                for (int i = 0; i < gs.Count; i++) gs[i] = gs[i].Substring(0, gs[i].IndexOf(' '));   // bỏ phần giờ: "Tý (23–1h)" -> "Tý"
                string gio = "Giờ tốt: " + string.Join(", ", gs.ToArray());
                float y1 = y, h2 = DoCao(gio, fNho, iw);
                Color mt = tot ? (trong ? Color.FromArgb(130, 230, 140) : TotMau) : phu;
                ve.Add(delegate(Graphics g)
                {
                    Chu(g, ngay, fChu, mt, new RectangleF(pad, y1, iw, 20 * u), trong);
                    Chu(g, gio, fNho, phu, new RectangleF(pad, y1 + 20 * u, iw, h2 + 2 * u), trong, true);
                });
                y += 20 * u + h2 + 4 * u;
            }

            // Ngày lễ, sự kiện sắp tới
            if ((hien & HienSuKien) != 0)
            {
                List<Dong> ds = SapToi(hom, le, 4);
                if (ds.Count > 0)
                {
                    if (!coVach || (hien & HienGioTot) == 0) vach(); else y += 2 * u;
                    foreach (Dong d in ds)
                    {
                        int n = (d.Ngay - hom).Days;
                        string khi = n == 0 ? "Hôm nay" : n == 1 ? "Ngày mai" : "Còn " + n + " ngày";
                        float y1 = y; Dong x = d;
                        ve.Add(delegate(Graphics g)
                        {
                            using (SolidBrush br = new SolidBrush(x.Mau)) g.FillEllipse(br, pad + 1 * u, y1 + 7 * u, 7 * u, 7 * u);
                            Chu(g, khi, fNho, n == 0 ? chu : phu, new RectangleF(pad + 14 * u, y1 + 1 * u, 74 * u, 20 * u), trong);
                            Chu(g, x.Ten, fNho, chu, new RectangleF(pad + 88 * u, y1 + 1 * u, iw - 88 * u, 20 * u), trong);
                        });
                        y += 21 * u;
                    }
                }
            }

            // Thời tiết hiện tại (số liệu trong 6 giờ gần nhất)
            WeatherData wx = Weather.Data;
            if ((hien & HienThoiTiet) != 0 && Weather.HasPlace && wx != null && (now - wx.Fetched).TotalHours < 6)
            {
                vach();
                float y1 = y;
                string mota = Weather.MoTa(wx.Code), noiXem = Weather.Place, doC = Math.Round(wx.Temp) + "°";
                bool toi = th.Dark || trong;
                ve.Add(delegate(Graphics g)
                {
                    Weather.DrawIcon(g, new RectangleF(pad, y1, 34 * u, 34 * u), wx.Code, wx.IsDay, toi);
                    Chu(g, doC, fDo, chu, new RectangleF(pad + 42 * u, y1 + 2 * u, 60 * u, 30 * u), trong);
                    Chu(g, mota, fChu, chu, new RectangleF(pad + 100 * u, y1, iw - 100 * u, 18 * u), trong);
                    Chu(g, noiXem, fNho, phu, new RectangleF(pad + 100 * u, y1 + 17 * u, iw - 100 * u, 18 * u), trong);
                });
                y += 38 * u;
            }
            y += pad - 4 * u;

            int W = (int)Math.Ceiling(w), H = (int)Math.Ceiling(y);
            Bitmap bmp = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;   // ClearType không vẽ đúng trên nền trong suốt
                g.Clear(Color.Transparent);
                using (GraphicsPath p = Theme.RoundRect(new RectangleF(0.5f, 0.5f, W - 1.5f, H - 1.5f), 12 * u))
                {
                    using (SolidBrush b = new SolidBrush(trong ? Color.FromArgb(1, 0, 0, 0) : Color.FromArgb(DoDam[nen], th.Back))) g.FillPath(b, p);
                    if (!trong) using (Pen pen = new Pen(Color.FromArgb(Math.Min(255, DoDam[nen] + 20), th.Border), 1f)) g.DrawPath(pen, p);
                }
                foreach (Action<Graphics> a in ve) a(g);
            }
            foreach (Font f in new[] { fGio, fTieuDe, fSo, fThang, fChu, fNho, fDo }) f.Dispose();
            return bmp;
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
