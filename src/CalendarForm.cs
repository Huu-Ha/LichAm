// Cửa sổ lịch bật lên cạnh đồng hồ taskbar, vẽ tay toàn bộ.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LichAm
{
    public class CalendarForm : Form
    {
        static readonly string[] ThuDai = { "Chủ Nhật", "Thứ Hai", "Thứ Ba", "Thứ Tư", "Thứ Năm", "Thứ Sáu", "Thứ Bảy" };
        static readonly string[] ThuNgan = { "T2", "T3", "T4", "T5", "T6", "T7", "CN" };

        Theme th;
        float sc;
        DateTime viewMonth, selected, today;
        readonly DateTime[] cellDate = new DateTime[42];
        readonly LunarDate[] cellLunar = new LunarDate[42];
        readonly bool[] cellHoliday = new bool[42];
        readonly bool[] cellOff = new bool[42];
        readonly bool[] cellEvent = new bool[42];
        readonly bool[] cellGood = new bool[42];
        readonly Rectangle[] cellRect = new Rectangle[42];
        Rectangle rCard, rPrev, rNext, rToday, rConvert, rEvents, rAdd, rTitle, rGio, rUpdate, rWeather, rBack, rPlace;
        int pad, yInfo, ySep, yMonth, yWeek, yGrid, cellW, cellH, yLegend, yFooter;
        ContextMenuStrip cellMenu;
        DateTime menuDate;
        static readonly Color EventColor = Color.FromArgb(0, 150, 200);
        static readonly Color TempColor = Color.FromArgb(230, 120, 30), RainColor = Color.FromArgb(40, 130, 215);
        static readonly Color GoodColor = Color.FromArgb(40, 160, 70);
        string hover = "";
        int hoverCell = -1;
        // Dòng "Sắp tới" tính một lần cho mỗi ngày đang chọn, không tính lại mỗi lần vẽ.
        DateTime upcomingFor = DateTime.MinValue;
        List<InfoRow> upcomingRows;
        int infoRows = 7;         // số dòng dưới dòng hoàng đạo: giờ tốt (thu gọn 1 dòng, xổ ra 2 dòng) và ngày lễ, sự kiện
        bool gioOpen;             // giờ tốt đang xổ ra đủ
        int motif;                // hình rất mờ sau lưới ngày theo mùa lễ của tháng đang xem: 0 không, 1 Tết (cành mai), 2 Trung thu (trăng), 3 Giáng sinh (cây thông)
        int compact;              // màn hình thấp. 1: bớt dòng, ô ngày thấp hơn; 2: bỏ cả thời tiết
        DateTime toggledAt = DateTime.MinValue;
        bool weatherView;         // đang xem biểu đồ thời tiết ở chỗ lưới ngày

        // Một dòng ở vùng ngày lễ: chấm màu, ngày, tên, còn bao lâu.
        class InfoRow
        {
            public DateTime Date;
            public string Name;
            public Color Dot;
            public bool Today;
            public InfoRow(DateTime d, string n, Color c, bool today) { Date = d; Name = n; Dot = c; Today = today; }
        }

        Font fBig, fCardSmall, fTitle, fLunar, fSmall, fMonth, fMonthSub, fWeek, fCellNum, fCellLunar, fBtn, fIcon, fDegree;

        public DateTime LastHidden = DateTime.MinValue;
        public Rectangle ShownBounds = Rectangle.Empty;
        public event EventHandler ConvertRequested;
        public event EventHandler EventsRequested;
        public event Action<DateTime?> AddEventRequested;   // null: chưa chọn ngày, để người dùng gõ
        public event EventHandler PlaceRequested;
        public event EventHandler UpdateRequested;
        string updateText;          // khác null: có bản mới, chân lịch hiện dải bấm để cập nhật

        public CalendarForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            Text = "Lịch âm";
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            using (Graphics g = CreateGraphics()) sc = g.DpiX / 96f;
            fBig = Phong("Display Semibold", 26f);
            fCardSmall = Phong("Text", 8.5f);
            fTitle = Phong("Text Semibold", 11.5f);
            fLunar = Phong("Text Semibold", 10f);
            fSmall = Phong("Text", 9f);
            fMonth = Phong("Text Semibold", 11.5f);
            fMonthSub = Phong("Text", 8.5f);
            fWeek = Phong("Text Semibold", 8.5f);
            fCellNum = Phong("Text", 11f);
            fCellLunar = Phong("Small", 7.5f);
            fBtn = Phong("Text", 9f);
            fDegree = Phong("Display Semibold", 17f);
            fIcon = new Font("Segoe MDL2 Assets", 9f);

            BuildLayout();
            th = Theme.Current();
            BackColor = th.Back;
            today = DateTime.Today;
            SetView(today, today);

            cellMenu = new ContextMenuStrip();
            cellMenu.Font = new Font("Segoe UI", 9.5f);
            cellMenu.Opening += delegate
            {
                LunarDate l = Lunar.FromSolar(menuDate);
                cellMenu.Items[0].Text = "Thêm sự kiện vào " + menuDate.ToString("dd/MM") + " (" + l.Day + "/" + l.Month + " âm)...";
            };
            cellMenu.Items.Add("Thêm sự kiện", null, delegate { RequestAdd(menuDate); });
            cellMenu.Items.Add("Đổi ngày này sang âm/dương...", null, delegate { selected = menuDate; if (ConvertRequested != null) ConvertRequested(this, EventArgs.Empty); });
            cellMenu.Items.Add("Quản lý sự kiện...", null, delegate { HidePopup(); if (EventsRequested != null) EventsRequested(this, EventArgs.Empty); });

            Weather.Changed += delegate
            {
                try { if (IsHandleCreated) BeginInvoke((Action)delegate { if (!Visible) BuildLayout(); Invalidate(); }); } catch { }
            };
            EventStore.Changed += delegate { if (IsHandleCreated) BeginInvoke((Action)delegate { SetView(viewMonth, selected); }); };
        }

        public bool MenuOpen { get { return cellMenu != null && cellMenu.Visible; } }

        int S(float v) { return (int)Math.Round(v * sc); }

        // Windows 11 có Segoe UI Variable (nét hơn ở cỡ nhỏ), Windows 10 dùng Segoe UI như cũ.
        static HashSet<string> phongCo;
        static Font Phong(string kieu, float co)
        {
            if (phongCo == null)
            {
                phongCo = new HashSet<string>();
                try { foreach (FontFamily ff in FontFamily.Families) phongCo.Add(ff.Name); } catch { }
            }
            string ten = "Segoe UI Variable " + kieu;
            if (phongCo.Contains(ten)) return new Font(ten, co);
            return new Font(kieu.EndsWith("Semibold") ? "Segoe UI Semibold" : "Segoe UI", co);
        }

        void BuildLayout()
        {
            pad = S(16);
            int w = S(372);
            bool wx = Weather.Place != Weather.Off && compact < 2;
            infoRows = compact > 0 ? 4 : 7;
            rCard = new Rectangle(pad, pad, S(78), S(78));
            // Mũi tên đổi tháng ở góc trên phải, cạnh dòng thứ ngày. Bấm thẻ ngày lớn cũng về hôm nay.
            int tx = rCard.Right + S(14);
            rNext = new Rectangle(w - pad - S(26) + S(4), rCard.Y, S(26), S(26));
            rPrev = new Rectangle(rNext.Left - S(28), rNext.Top, S(26), S(26));
            rTitle = new Rectangle(tx, rCard.Y + S(2), rPrev.Left - S(4) - tx, S(24));
            yInfo = rCard.Bottom + S(10);
            rGio = new Rectangle(pad - S(6), yInfo + S(21), w - 2 * pad + S(12), S(19));
            ySep = yInfo + S(22) + infoRows * S(19) + S(3);   // giờ tốt và mỗi ngày lễ, sự kiện một dòng
            rWeather = Rectangle.Empty;
            if (wx)
            {
                rWeather = new Rectangle(pad - S(6), ySep + S(1), w - 2 * pad + S(12), S(44));
                ySep = rWeather.Bottom + S(3);
            }
            else weatherView = false;
            // Không còn dòng tiêu đề tháng: tháng đang xem đọc ở khối đầu (đổi tháng thì ngày chọn đổi theo).
            // yMonth chỉ dùng cho dòng đầu của biểu đồ thời tiết.
            yMonth = ySep + S(5);
            int bh = S(28);
            yWeek = ySep + S(8);
            yGrid = yWeek + S(26);
            cellW = (w - 2 * pad) / 7;
            cellH = S(compact > 0 ? 38 : 44);
            for (int i = 0; i < 42; i++)
                cellRect[i] = new Rectangle(pad + (i % 7) * cellW, yGrid + (i / 7) * cellH, cellW, cellH);
            yLegend = yGrid + 6 * cellH + S(6);
            yFooter = yLegend + S(24);
            rToday = new Rectangle(w - pad - S(72), yLegend - S(3), S(72), S(24));   // cuối dòng chú thích, luôn hiện
            rAdd = new Rectangle(pad - S(6), yFooter, S(124), S(30));
            rEvents = new Rectangle(rAdd.Right + S(6), yFooter, S(90), S(30));
            rConvert = new Rectangle(w - pad - S(124) + S(6), yFooter, S(124), S(30));
            rBack = new Rectangle(w - pad - S(78) + S(6), yMonth, S(78), bh);
            rPlace = new Rectangle(rBack.Left - S(76), rBack.Top, S(74), bh);
            int h = yFooter + S(30) + S(12);
            rUpdate = Rectangle.Empty;
            if (updateText != null)
            {
                rUpdate = new Rectangle(pad - S(6), h - S(4), w - 2 * pad + S(12), S(34));
                h = rUpdate.Bottom + S(12);
            }
            ClientSize = new Size(w, h);
        }

        /// Báo có bản mới (text là số bản, ví dụ "1.5") hoặc null để ẩn dải cập nhật.
        public void SetUpdate(string text)
        {
            if (text == updateText) return;
            updateText = text;
            if (!Visible) BuildLayout();   // đang mở thì đổi cỡ ở lần mở sau
            Invalidate();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;   // CS_DROPSHADOW
                cp.ExStyle |= 0x80;         // WS_EX_TOOLWINDOW: không hiện trong Alt+Tab
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.StyleWindow(Handle, th != null && th.Dark);
        }

        public void SetView(DateTime month, DateTime sel)
        {
            viewMonth = new DateTime(month.Year, month.Month, 1);
            selected = sel.Date;
            upcomingFor = DateTime.MinValue;   // sự kiện có thể vừa đổi
            int offset = ((int)viewMonth.DayOfWeek + 6) % 7;
            DateTime start = viewMonth.AddDays(-offset);
            for (int i = 0; i < 42; i++)
            {
                DateTime d = start.AddDays(i);
                cellDate[i] = d;
                cellLunar[i] = Lunar.FromSolar(d);
                cellHoliday[i] = Holidays.Get(d, cellLunar[i]).Count > 0;
                cellOff[i] = Holidays.IsDayOff(d, cellLunar[i]);
                cellEvent[i] = EventStore.On(d, cellLunar[i]).Count > 0;
                cellGood[i] = Almanac.HoangDao(Lunar.JdFromDate(d), cellLunar[i]);
            }
            motif = 0;
            for (int i = 0; i < 42; i++)
            {
                LunarDate l = cellLunar[i];
                if (cellDate[i].Month != viewMonth.Month || l.Leap) continue;
                if (l.Month == 1 && l.Day <= 15 || l.Month == 12 && l.Day >= 23) { motif = 1; break; }
                if (l.Month == 8 && l.Day == 15) motif = 2;
            }
            if (motif == 0 && viewMonth.Month == 12) motif = 3;
            Invalidate();
        }

        public void ShowNear(Rectangle anchor)
        {
            Theme nt = Theme.Current();
            th = nt;
            BackColor = th.Back;
            Native.StyleWindow(Handle, th.Dark);
            today = DateTime.Today;
            weatherView = false;
            SetView(today, today);
            Place(anchor);
            Popup();
        }

        public void ShowDate(DateTime d)
        {
            th = Theme.Current();
            BackColor = th.Back;
            Native.StyleWindow(Handle, th.Dark);
            today = DateTime.Today;
            weatherView = false;
            SetView(d, d);
            if (!Visible) Place(Rectangle.Empty);
            Popup();
        }

        DateTime shownAt = DateTime.MinValue;

        // Lịch đang mở và người dùng thật sự nhìn thấy (không bị che, không bị Win+D giấu).
        public bool ReallyShown
        {
            get { return Visible && WindowState != FormWindowState.Minimized && Native.OnTopAt(Handle, Bounds); }
        }

        void Popup()
        {
            Log.W("Popup: hien");
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            shownAt = DateTime.Now;
            Weather.Refresh();
            Show();
            Native.ForceForeground(Handle);
            Activate();
            ShownBounds = Bounds;
            Log.W("Popup: xong, Visible=" + Visible + " fg=" + (Native.GetForegroundWindow() == Handle));
        }

        void Place(Rectangle anchor)
        {
            Point p = anchor.IsEmpty ? Cursor.Position : new Point(anchor.Left + anchor.Width / 2, anchor.Top + anchor.Height / 2);
            Screen scr = Screen.FromPoint(p);
            Rectangle wa = scr.WorkingArea, b = scr.Bounds;
            int gap = S(12);
            // Màn hình thấp (máy tính xách tay phóng chữ 150%) thì dùng bố cục gọn để không tràn
            for (compact = 0; ; compact++)
            {
                BuildLayout();
                if (Height <= wa.Height - gap || compact == 2) break;
            }
            int x = wa.Right - Width - gap;
            int y = wa.Bottom - Height - gap;
            if (wa.Top > b.Top) y = wa.Top + gap;                 // taskbar ở trên
            if (wa.Left > b.Left) x = wa.Left + gap;              // taskbar bên trái
            // Thanh nằm chồng lên vùng làm việc (thanh thay taskbar, taskbar tự ẩn): đặt lịch ra ngoài thanh, không bị thanh che.
            if (!anchor.IsEmpty && anchor.Width > anchor.Height)
            {
                if (p.Y > b.Top + b.Height / 2) y = Math.Min(y, anchor.Top - Height - gap);
                else y = Math.Max(y, anchor.Bottom + gap);
            }
            Location = new Point(Math.Max(wa.Left, x), Math.Max(wa.Top, y));
        }

        public void HidePopup()
        {
            if (!Visible) return;
            Log.W("HidePopup tu: " + new System.Diagnostics.StackTrace().GetFrame(1).GetMethod().Name);
            Hide();
            LastHidden = DateTime.Now;
            ShownBounds = Rectangle.Empty;
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            // Bỏ qua lần mất chọn ngay sau khi vừa hiện (Windows chuyển quyền chọn qua lại), bấm ra ngoài đã có phần bắt chuột lo.
            if ((DateTime.Now - shownAt).TotalMilliseconds < 600) { Log.W("Deactivate bo qua (vua hien)"); return; }
            if (!MenuOpen) HidePopup();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; HidePopup(); }
            base.OnFormClosing(e);
        }

        // ---------- Vẽ ----------

        static string MoTaNgayAm(LunarDate l)
        {
            string ngay = l.Day <= 10 ? "Mùng " + l.Day : "Ngày " + l.Day;
            return ngay + " tháng " + l.Month + (l.Leap ? " nhuận" : "") + " năm " + Lunar.CanChiNam(l.Year);
        }

        void DrawText(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags flags)
        {
            TextRenderer.DrawText(g, s, f, r, c, flags | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        void FillRound(Graphics g, Rectangle r, float rad, Color c)
        {
            using (GraphicsPath p = Theme.RoundRect(r, rad)) using (SolidBrush br = new SolidBrush(c)) g.FillPath(br, p);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(th.Back);

            LunarDate sl = Lunar.FromSolar(selected);
            int jd = Lunar.JdFromDate(selected);

            // Thẻ màu chuyển nhẹ từ trên xuống; rê chuột thì sáng lên (bấm thẻ: về hôm nay)
            Color c0 = hover == "today" && !weatherView ? Blend(th.Accent, th.AccentText, 0.15) : th.Accent;
            using (GraphicsPath p = Theme.RoundRect(rCard, S(8)))
            using (LinearGradientBrush br = new LinearGradientBrush(Rectangle.Inflate(rCard, 0, 1), Blend(c0, Color.White, 0.14), Blend(c0, Color.Black, 0.08), 90f))
                g.FillPath(br, p);
            Rectangle rNum = new Rectangle(rCard.X, rCard.Y + S(2), rCard.Width, S(46));
            DrawText(g, selected.Day.ToString(), fBig, rNum, th.AccentText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            Rectangle rMon = new Rectangle(rCard.X, rCard.Bottom - S(31), rCard.Width, S(15));
            DrawText(g, "Tháng " + selected.Month, fCardSmall, rMon, th.AccentText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            string amThe = sl.Day + "/" + sl.Month + (sl.Leap ? "N" : "") + " âm";
            DrawText(g, amThe, fCellLunar, new Rectangle(rCard.X, rCard.Bottom - S(17), rCard.Width, S(13)), Blend(th.AccentText, th.Accent, 0.25), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            int tx = rTitle.X, tw = ClientSize.Width - tx - pad;
            DrawText(g, ThuDai[(int)selected.DayOfWeek] + ", " + selected.ToString("dd/MM/yyyy"), fTitle, rTitle, th.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            if (!weatherView)
            {
                DrawButton(g, rPrev, "\uE76B", fIcon, "prev");
                DrawButton(g, rNext, "\uE76C", fIcon, "next");
            }
            DrawText(g, MoTaNgayAm(sl), fLunar, new Rectangle(tx, rCard.Y + S(28), tw, S(22)), th.Accent, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            string cc = "Ngày " + Lunar.CanChiNgay(jd) + " · Tháng " + Lunar.CanChiThang(sl.Month, sl.Year);
            DrawText(g, cc, fSmall, new Rectangle(tx, rCard.Y + S(52), tw, S(20)), th.SubText, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

            // Ngày hoàng đạo/hắc đạo và tiết khí
            int iw = ClientSize.Width - 2 * pad;
            bool good = Almanac.HoangDao(jd, sl);
            string hd = (good ? "Ngày hoàng đạo (" : "Ngày hắc đạo (") + Almanac.TenThan(jd, sl) + ")";
            Size hdSize = TextRenderer.MeasureText(g, hd, fLunar, new Size(iw, S(20)), TextFormatFlags.NoPadding);
            DrawText(g, hd, fLunar, new Rectangle(pad, yInfo, iw, S(20)), good ? GoodColor : th.SubText, TextFormatFlags.Left);
            int tk = Almanac.TietKhiIndex(jd);
            string tiet = (Almanac.BatDauTiet(jd) ? " · Bắt đầu tiết " : " · Tiết ") + Almanac.TietKhi[tk];
            DrawText(g, tiet, fSmall, new Rectangle(pad + hdSize.Width, yInfo + S(1), iw - hdSize.Width, S(20)), th.SubText, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

            // Giờ hoàng đạo: thu gọn một dòng, bấm vào dòng (có mũi tên) để xổ ra đủ
            string gio = "Giờ tốt: " + string.Join(", ", Almanac.GioHoangDao(jd).ToArray());
            Rectangle rg = GioRect();
            if (hover == "gio") FillRound(g, rg, S(6), th.Hover);
            Rectangle gt = new Rectangle(pad, rg.Y + S(1), iw - S(20), rg.Height - S(2));
            DrawText(g, gio, fSmall, gt, th.SubText, TextFormatFlags.Left | (gioOpen ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter));
            DrawText(g, gioOpen ? "\uE70E" : "\uE70D", fIcon, new Rectangle(pad + iw - S(14), rGio.Y, S(14), rGio.Height), th.SubText, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            int infoMax = infoRows - (gioOpen ? 2 : 1);   // số dòng còn cho ngày lễ, sự kiện

            // Mỗi ngày lễ, sự kiện một dòng: của ngày đang chọn trước, rồi các ngày sắp tới, cuối cùng là Tết.
            List<InfoRow> rows = new List<InfoRow>();
            foreach (UserEvent ue in EventStore.On(selected, sl)) rows.Add(new InfoRow(selected, ue.Name, EventColor, true));
            List<string> hl = Holidays.Get(selected, sl);
            if (sl.Day == 15 && !hl.Exists(delegate(string s) { return s.Contains("Rằm"); })) hl.Add("Rằm");
            if (sl.Day == 1 && !(sl.Month == 1 && !sl.Leap)) hl.Add("Mùng 1");
            foreach (string h in hl) rows.Add(new InfoRow(selected, h, th.Holiday, true));
            if (rows.Count > 2) rows.RemoveRange(2, rows.Count - 2);
            int tetYear = sl.Year + 1;
            DateTime tet = Lunar.ToSolar(1, 1, tetYear, false);
            bool showTet = (tet - selected).Days <= 330 && rows.Count < infoMax;
            List<InfoRow> next = UpcomingRows();
            int room = infoMax - rows.Count - (showTet ? 1 : 0);
            List<InfoRow> later = new List<InfoRow>();
            for (int i = 0; i < next.Count && i < room; i++) later.Add(next[i]);
            if (showTet) later.Add(new InfoRow(tet, "Tết " + Lunar.CanChiNam(tetYear), th.Holiday, false));
            later.Sort(delegate(InfoRow a, InfoRow b) { return a.Date.CompareTo(b.Date); });
            rows.AddRange(later);
            int ly = GioRect().Bottom + S(1);
            int xDate = pad + S(12), xName = xDate + S(42);
            foreach (InfoRow r in rows)
            {
                Rectangle line = new Rectangle(pad, ly, iw, S(19));
                using (SolidBrush br = new SolidBrush(r.Dot)) g.FillEllipse(br, pad + S(1), ly + S(7), S(6), S(6));
                int n = (r.Date - DateTime.Today).Days;
                string khi = r.Today ? (n == 0 ? "hôm nay" : "") : n == 1 ? "ngày mai" : n > 1 ? "còn " + n + " ngày" : "";
                int kw = khi.Length > 0 ? TextRenderer.MeasureText(g, khi, fSmall, new Size(iw, S(19)), TextFormatFlags.NoPadding).Width + S(8) : 0;
                DrawText(g, r.Date.ToString("dd/MM"), fSmall, new Rectangle(xDate, ly, S(40), S(19)), th.SubText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                DrawText(g, r.Name, r.Today ? fLunar : fSmall, new Rectangle(xName, ly, line.Right - xName - kw, S(19)), th.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                if (khi.Length > 0) DrawText(g, khi, fSmall, new Rectangle(line.Right - kw, ly, kw, S(19)), n >= 0 && n <= 7 ? th.Accent : th.SubText, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);   // trong 7 ngày: màu nhấn
                ly += S(19);
            }

            using (Pen pen = new Pen(th.Border)) g.DrawLine(pen, pad, ySep, ClientSize.Width - pad, ySep);

            if (!rWeather.IsEmpty) DrawWeatherStrip(g);
            DrawFooter(g);
            if (weatherView) { DrawWeatherView(g); return; }

            // Hàng thứ
            for (int c = 0; c < 7; c++)
            {
                Rectangle r = new Rectangle(pad + c * cellW, yWeek, cellW, S(20));
                DrawText(g, ThuNgan[c], fWeek, r, c == 6 ? th.Sunday : th.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            DrawMotif(g);

            // Lưới ngày
            for (int i = 0; i < 42; i++)
            {
                DateTime d = cellDate[i];
                LunarDate l = cellLunar[i];
                Rectangle r = cellRect[i];
                Rectangle inner = Rectangle.Inflate(r, -S(2), -S(2));
                bool isToday = d == today, isSel = d == selected, other = d.Month != viewMonth.Month;
                if (isToday) FillRound(g, inner, S(6), th.Accent);
                else if (i == hoverCell) FillRound(g, inner, S(6), th.Hover);
                if (isSel && !isToday)
                    using (GraphicsPath p = Theme.RoundRect(new RectangleF(inner.X + 0.5f, inner.Y + 0.5f, inner.Width - 1, inner.Height - 1), S(6)))
                    using (Pen pen = new Pen(th.Accent, Math.Max(1.5f, 1.5f * sc))) g.DrawPath(pen, p);

                Color cn, cl;
                if (isToday) { cn = th.AccentText; cl = th.AccentText; }
                else
                {
                    cn = (d.DayOfWeek == DayOfWeek.Sunday || cellOff[i]) ? th.Sunday : th.Text;
                    cl = (l.Day == 1 || l.Day == 15) ? th.LunarFirst : th.SubText;
                    if (other) { cn = Blend(cn, th.Back, 0.55); cl = Blend(cl, th.Back, 0.55); }
                    else if (d < today) { cn = Blend(cn, th.Back, 0.3); cl = Blend(cl, th.Back, 0.25); }   // ngày đã qua nhạt đi
                }
                DrawText(g, d.Day.ToString(), fCellNum, new Rectangle(r.X, r.Y + S(compact > 0 ? 1 : 4), r.Width, S(compact > 0 ? 20 : 22)), cn, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                string ls = l.Day == 1 ? l.Day + "/" + l.Month + (l.Leap ? "N" : "") : l.Day.ToString();
                DrawText(g, ls, fCellLunar, new Rectangle(r.X, r.Y + S(compact > 0 ? 19 : 25), r.Width, S(14)), cl, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                if (cellHoliday[i])
                {
                    int dot = Math.Max(4, S(5));
                    Color dc = isToday ? th.AccentText : th.Holiday;
                    if (other && !isToday) dc = Blend(dc, th.Back, 0.55);
                    using (SolidBrush br = new SolidBrush(dc)) g.FillEllipse(br, inner.Right - dot - S(4), inner.Top + S(4), dot, dot);
                }
                if (cellEvent[i])
                {
                    int dot = Math.Max(4, S(5));
                    Color dc = isToday ? th.AccentText : EventColor;
                    if (other && !isToday) dc = Blend(dc, th.Back, 0.55);
                    using (SolidBrush br = new SolidBrush(dc)) g.FillEllipse(br, inner.Left + S(4), inner.Top + S(4), dot, dot);
                }
                if (cellGood[i])
                {
                    Color gc = isToday ? th.AccentText : GoodColor;
                    if (other && !isToday) gc = Blend(gc, th.Back, 0.6);
                    using (Pen pen = new Pen(gc, Math.Max(1.5f, 2f * sc)))
                        g.DrawLine(pen, r.X + r.Width / 2 - S(6), r.Bottom - S(4), r.X + r.Width / 2 + S(6), r.Bottom - S(4));
                }
            }

            // Chú thích
            int lx = pad;
            lx = DrawLegend(g, lx, th.Holiday, "Ngày lễ", false);
            lx = DrawLegend(g, lx, EventColor, "Sự kiện của bạn", false);
            DrawLegend(g, lx, GoodColor, "Hoàng đạo", true);

            // Nút về hôm nay luôn hiện: đang xem ngày khác thì tô màu nhấn, đang ở hôm nay thì nền nhạt
            bool khacNgay = selected != DateTime.Today;
            Color nen = khacNgay ? th.Accent : th.Hover, chu = khacNgay ? th.AccentText : th.Text;
            FillRound(g, rToday, S(6), hover == "today" ? Blend(nen, chu, 0.15) : nen);
            DrawText(g, "Hôm nay", fBtn, rToday, chu, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        // Hình rất mờ ở góc dưới phải lưới ngày, vẽ bằng nét (không dùng ảnh) nên không nặng máy.
        void DrawMotif(Graphics g)
        {
            if (motif == 0) return;
            int a = th.Dark ? 40 : 30;
            float m = S(150), x = pad + 7 * cellW - m, y = yGrid + 6 * cellH - m;
            Color vang = Color.FromArgb(a, 235, 170, 0), nau = Color.FromArgb(a, 130, 80, 40), xanh = Color.FromArgb(a, 40, 150, 70), do_ = Color.FromArgb(a, 210, 50, 50);
            if (motif == 1)
            {
                // Cành mai: một nhánh cong, hoa năm cánh dọc theo nhánh
                PointF p0 = new PointF(x + m * 0.02f, y + m * 0.98f), p1 = new PointF(x + m * 0.35f, y + m * 0.55f), p2 = new PointF(x + m * 0.6f, y + m * 0.45f), p3 = new PointF(x + m * 0.98f, y + m * 0.08f);
                using (Pen pen = new Pen(nau, S(4))) { pen.StartCap = pen.EndCap = LineCap.Round; g.DrawBezier(pen, p0, p1, p2, p3); }
                float[] tt = { 0.3f, 0.52f, 0.7f, 0.86f, 0.97f };
                float[] rr = { 12, 10, 13, 9, 7 };
                for (int i = 0; i < tt.Length; i++)
                {
                    float t = tt[i], u = 1 - t;
                    float cx = u * u * u * p0.X + 3 * u * u * t * p1.X + 3 * u * t * t * p2.X + t * t * t * p3.X;
                    float cy = u * u * u * p0.Y + 3 * u * u * t * p1.Y + 3 * u * t * t * p2.Y + t * t * t * p3.Y;
                    float r = S(rr[i]);
                    using (SolidBrush b = new SolidBrush(vang))
                        for (int k = 0; k < 5; k++)
                        {
                            double goc = (k * 72 + i * 20) * Math.PI / 180;
                            float px = cx + (float)Math.Cos(goc) * r * 0.55f, py = cy + (float)Math.Sin(goc) * r * 0.55f;
                            g.FillEllipse(b, px - r * 0.5f, py - r * 0.5f, r, r);
                        }
                    using (SolidBrush b = new SolidBrush(nau)) g.FillEllipse(b, cx - r * 0.2f, cy - r * 0.2f, r * 0.4f, r * 0.4f);
                }
            }
            else if (motif == 2)
            {
                // Trăng rằm và vài gợn mây
                float d = m * 0.62f;
                using (SolidBrush b = new SolidBrush(vang)) g.FillEllipse(b, x + m - d - m * 0.05f, y + m * 0.08f, d, d);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(a, 150, 150, 160)))
                {
                    g.FillEllipse(b, x + m * 0.15f, y + m * 0.62f, m * 0.35f, m * 0.16f);
                    g.FillEllipse(b, x + m * 0.32f, y + m * 0.56f, m * 0.3f, m * 0.2f);
                    g.FillEllipse(b, x + m * 0.45f, y + m * 0.64f, m * 0.32f, m * 0.14f);
                }
            }
            else
            {
                // Cây thông có ngôi sao
                float cx = x + m * 0.5f;
                using (SolidBrush b = new SolidBrush(nau)) g.FillRectangle(b, cx - m * 0.05f, y + m * 0.84f, m * 0.1f, m * 0.14f);
                using (SolidBrush b = new SolidBrush(xanh))
                    for (int k = 0; k < 3; k++)
                    {
                        float top = y + m * (0.12f + k * 0.2f), w = m * (0.22f + k * 0.12f), h = m * 0.34f;
                        g.FillPolygon(b, new[] { new PointF(cx, top), new PointF(cx - w, top + h), new PointF(cx + w, top + h) });
                    }
                using (SolidBrush b = new SolidBrush(do_))
                {
                    g.FillEllipse(b, cx - m * 0.16f, y + m * 0.5f, S(7), S(7));
                    g.FillEllipse(b, cx + m * 0.12f, y + m * 0.7f, S(7), S(7));
                }
                using (SolidBrush b = new SolidBrush(vang))
                {
                    PointF[] sao = new PointF[10];
                    for (int k = 0; k < 10; k++)
                    {
                        double goc = (-90 + k * 36) * Math.PI / 180;
                        float r = k % 2 == 0 ? m * 0.08f : m * 0.035f;
                        sao[k] = new PointF(cx + (float)Math.Cos(goc) * r, y + m * 0.1f + (float)Math.Sin(goc) * r);
                    }
                    g.FillPolygon(b, sao);
                }
            }
        }

        void DrawFooter(Graphics g)
        {
            DrawLink(g, rAdd, "\uE710", "Thêm sự kiện", "add", th.Accent, TextFormatFlags.Left);
            DrawLink(g, rEvents, "", "Danh sách", "events", th.Accent, TextFormatFlags.HorizontalCenter);
            DrawLink(g, rConvert, "", "Đổi âm ↔ dương", "convert", th.Accent, TextFormatFlags.Right);

            // Dải cập nhật: chỉ hiện khi có bản mới
            if (!rUpdate.IsEmpty)
            {
                FillRound(g, rUpdate, S(6), hover == "update" ? Blend(th.Accent, th.AccentText, 0.15) : th.Accent);
                Rectangle tr = Rectangle.Inflate(rUpdate, -S(12), 0);
                DrawText(g, "Có Lịch âm " + updateText + " mới", fSmall, tr, th.AccentText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                DrawText(g, "Cập nhật ngay  ›", fLunar, tr, th.AccentText, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
        }

        // ---------- Thời tiết ----------

        static string Do(double t) { return Math.Round(t) + "°"; }

        // Dải thời tiết hiện tại; bấm vào để xem biểu đồ.
        void DrawWeatherStrip(Graphics g)
        {
            if (hover == "weather" || weatherView) FillRound(g, rWeather, S(6), th.Hover);
            WeatherData w = Weather.Data;
            int x = pad, y = rWeather.Y, right = ClientSize.Width - pad;
            if (w == null)
            {
                Weather.DrawIcon(g, new RectangleF(x, y + S(7), S(30), S(30)), 2, true, th.Dark);
                DrawText(g, Weather.HasPlace ? "Chưa có thời tiết " + Weather.Place + ", đang chờ mạng..." : "Bấm để chọn nơi xem thời tiết", fSmall,
                    new Rectangle(x + S(40), y, right - x - S(40), rWeather.Height), th.SubText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                return;
            }
            Weather.DrawIcon(g, new RectangleF(x, y + S(6), S(32), S(32)), w.Code, w.IsDay, th.Dark);
            DrawText(g, Do(w.Temp), fDegree, new Rectangle(x + S(40), y, S(56), rWeather.Height), th.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            int hi = w.HourIndex(DateTime.Now);
            string sub = "Cảm giác " + Do(w.Feels) + " · Ẩm " + Math.Round(w.Humidity) + "%" + (hi >= 0 ? " · Mưa " + w.HourRain[hi] + "%" : "");
            bool cu = (DateTime.Now - w.Fetched).TotalHours > 3;   // mất mạng lâu: ghi rõ giờ của số liệu
            if (cu) sub = "Số liệu lúc " + w.Fetched.ToString("HH:mm dd/MM") + ", chưa tải lại được";
            int tx = x + S(92);
            DrawText(g, Weather.MoTa(w.Code) + " · " + Weather.Place, fLunar, new Rectangle(tx, y + S(4), right - tx - S(16), S(20)), th.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            DrawText(g, sub, fCardSmall, new Rectangle(tx, y + S(24), right - tx - S(16), S(18)), cu ? th.Holiday : th.SubText, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            DrawText(g, weatherView ? "\uE70E" : "\uE70D", fIcon, new Rectangle(right - S(14), y, S(14), rWeather.Height), th.SubText, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        // Biểu đồ 24 giờ tới và dự báo các ngày, vẽ vào chỗ lưới lịch.
        void DrawWeatherView(Graphics g)
        {
            WeatherData w = Weather.Data;
            int right = ClientSize.Width - pad;
            string tieuDe = "24 giờ tới";
            int tdw = TextRenderer.MeasureText(g, tieuDe, fMonth, new Size(rPlace.Left - pad, S(28)), TextFormatFlags.NoPadding).Width;
            DrawText(g, tieuDe, fMonth, new Rectangle(pad, yMonth, rPlace.Left - pad, S(28)), th.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            DrawButton(g, rPlace, "Đổi nơi", fBtn, "place");
            DrawButton(g, rBack, "Về lịch", fBtn, "back");
            if (w == null)
            {
                DrawText(g, "Chưa tải được số liệu, đang chờ mạng...", fSmall, new Rectangle(pad, yMonth + S(36), right - pad, S(20)), th.SubText, TextFormatFlags.Left);
                return;
            }
            bool cu = (DateTime.Now - w.Fetched).TotalHours > 3;
            int nx = pad + tdw + S(8);
            DrawText(g, "Open-Meteo " + w.Fetched.ToString(cu ? "HH:mm dd/MM" : "HH:mm"), fMonthSub, new Rectangle(nx, yMonth + S(2), rPlace.Left - S(4) - nx, S(28)), cu ? th.Holiday : th.SubText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            int bottom = yFooter - S(6), top = yMonth + S(32);
            int rowH = S(compact > 0 ? 18 : 20), days = 0;
            for (int i = 0; i < w.DayTime.Length; i++) if (w.DayTime[i] >= DateTime.Today) days++;
            int yDays = bottom - days * rowH;
            int first = w.HourIndex(DateTime.Now);
            int n = first < 0 ? 0 : Math.Min(25, w.HourTime.Length - first);
            if (n < 2)
                DrawText(g, "Số liệu đã cũ, cần có mạng để tải lại.", fSmall, new Rectangle(pad, top, right - pad, S(20)), th.SubText, TextFormatFlags.Left);
            else
            {
                // Trên: đường nhiệt độ. Dưới: cột khả năng mưa. Chung trục giờ, ghi số mỗi 3 giờ.
                int yAxis = yDays - S(26), rainH = S(32), yTemp0 = top + S(16), yTemp1 = yAxis - rainH - S(26);
                float x0 = pad + S(10), step = (right - S(10) - x0) / (float)(n - 1);
                double lo = double.MaxValue, hi = double.MinValue;
                for (int i = 0; i < n; i++) { double t = w.HourTemp[first + i]; lo = Math.Min(lo, t); hi = Math.Max(hi, t); }
                if (hi - lo < 4) { double mid = (hi + lo) / 2; lo = mid - 2; hi = mid + 2; }
                PointF[] pts = new PointF[n];
                for (int i = 0; i < n; i++) pts[i] = new PointF(x0 + i * step, (float)(yTemp1 - (w.HourTemp[first + i] - lo) / (hi - lo) * (yTemp1 - yTemp0)));
                using (Pen p = new Pen(TempColor, Math.Max(2f, 2f * sc))) { p.LineJoin = LineJoin.Round; g.DrawLines(p, pts); }
                using (Pen p = new Pen(th.Border)) g.DrawLine(p, pad, yAxis, right, yAxis);
                for (int i = 0; i < n; i++)
                {
                    double rain = w.HourRain[first + i];
                    float bw = Math.Max(2f, step - S(3)), bh = (float)(rain / 100 * rainH);
                    if (bh >= 1)
                        using (SolidBrush b = new SolidBrush(RainColor)) g.FillRectangle(b, pts[i].X - bw / 2, yAxis - bh, bw, bh);
                    if (i % 3 != 0) continue;
                    int cx = (int)pts[i].X;
                    using (SolidBrush b = new SolidBrush(TempColor)) g.FillEllipse(b, pts[i].X - S(3), pts[i].Y - S(3), S(6), S(6));
                    DrawText(g, Do(w.HourTemp[first + i]), fWeek, new Rectangle(cx - S(20), (int)pts[i].Y - S(19), S(40), S(16)), th.Text, TextFormatFlags.HorizontalCenter);
                    if (rain >= 10) DrawText(g, rain + "%", fCellLunar, new Rectangle(cx - S(20), yAxis - (int)bh - S(14), S(40), S(13)), RainColor, TextFormatFlags.HorizontalCenter);
                    DrawText(g, i == 0 ? "Giờ này" : w.HourTime[first + i].Hour + "h", fCellLunar, new Rectangle(cx - S(20) + (i == 0 ? S(8) : 0), yAxis + S(3), S(40), S(14)), th.SubText, TextFormatFlags.HorizontalCenter);
                }
            }

            double wlo = double.MaxValue, whi = double.MinValue;
            for (int i = 0; i < w.DayTime.Length; i++) { wlo = Math.Min(wlo, w.DayMin[i]); whi = Math.Max(whi, w.DayMax[i]); }
            int y = yDays;
            for (int i = 0; i < w.DayTime.Length; i++)
            {
                DateTime d = w.DayTime[i];
                if (d < DateTime.Today) continue;
                string ten = d == DateTime.Today ? "Hôm nay" : ThuNgan[((int)d.DayOfWeek + 6) % 7] + " " + d.ToString("dd/MM");
                DrawText(g, ten, fSmall, new Rectangle(pad, y, S(66), rowH), d.DayOfWeek == DayOfWeek.Sunday ? th.Sunday : th.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                Weather.DrawIcon(g, new RectangleF(pad + S(68), y + (rowH - S(18)) / 2f, S(18), S(18)), (int)w.DayCode[i], true, th.Dark);
                DrawText(g, w.DayRain[i] + "%", fCardSmall, new Rectangle(pad + S(92), y, S(40), rowH), RainColor, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                int bx = pad + S(178), bw = right - S(36) - bx;
                DrawText(g, Do(w.DayMin[i]), fSmall, new Rectangle(bx - S(38), y, S(32), rowH), th.SubText, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                DrawText(g, Do(w.DayMax[i]), fSmall, new Rectangle(right - S(30), y, S(30), rowH), th.Text, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                double span = Math.Max(1, whi - wlo);
                int a = bx + (int)((w.DayMin[i] - wlo) / span * bw), z = bx + (int)((w.DayMax[i] - wlo) / span * bw);
                FillRound(g, new Rectangle(bx, y + rowH / 2 - S(2), bw, S(5)), S(2), th.Hover);
                FillRound(g, new Rectangle(a, y + rowH / 2 - S(2), Math.Max(S(5), z - a), S(5)), S(2), TempColor);
                y += rowH;
            }
        }

        // Ngày lễ và sự kiện riêng trong 45 ngày sau ngày đang chọn, mỗi cái một dòng, gần trước xa sau
        // (bỏ qua mấy ngày Tết, Tết có dòng riêng). Chỉ tính lại khi đổi ngày chọn hoặc sự kiện thay đổi.
        List<InfoRow> UpcomingRows()
        {
            if (upcomingFor == selected && upcomingRows != null) return upcomingRows;
            upcomingFor = selected;
            upcomingRows = new List<InfoRow>();
            for (int n = 1; n <= 45 && upcomingRows.Count < 6; n++)
            {
                DateTime d = selected.AddDays(n);
                LunarDate l = Lunar.FromSolar(d);
                foreach (UserEvent ue in EventStore.On(d, l)) upcomingRows.Add(new InfoRow(d, ue.Name, EventColor, false));
                foreach (string h in Holidays.Get(d, l))
                    if (!h.Contains("Tết Nguyên Đán")) upcomingRows.Add(new InfoRow(d, h, th.Holiday, false));
            }
            return upcomingRows;
        }

        int DrawLegend(Graphics g, int x, Color c, string s, bool line)
        {
            int cy = yLegend + S(9);
            using (SolidBrush br = new SolidBrush(c))
            using (Pen pen = new Pen(c, Math.Max(1.5f, 2f * sc)))
            {
                if (line) g.DrawLine(pen, x, cy, x + S(10), cy);
                else g.FillEllipse(br, x + S(2), cy - S(3), S(6), S(6));
            }
            Size sz = TextRenderer.MeasureText(g, s, fCellLunar, new Size(S(200), S(18)), TextFormatFlags.NoPadding);
            DrawText(g, s, fCellLunar, new Rectangle(x + S(14), yLegend, sz.Width + S(2), S(18)), th.SubText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            return x + S(14) + sz.Width + S(16);
        }

        void DrawButton(Graphics g, Rectangle r, string s, Font f, string key)
        {
            if (hover == key) FillRound(g, r, S(6), th.Hover);
            DrawText(g, s, f, r, th.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        void DrawLink(Graphics g, Rectangle r, string icon, string s, string key, Color c, TextFormatFlags align)
        {
            if (hover == key) FillRound(g, r, S(6), th.Hover);
            Rectangle tr = Rectangle.Inflate(r, -S(6), 0);
            if (icon.Length > 0)
            {
                DrawText(g, icon, fIcon, new Rectangle(tr.X, tr.Y, S(18), tr.Height), c, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                tr = new Rectangle(tr.X + S(22), tr.Y, tr.Width - S(22), tr.Height);
            }
            DrawText(g, s, fSmall, tr, c, align | TextFormatFlags.VerticalCenter);
        }

        static Color Blend(Color a, Color b, double t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        // ---------- Chuột, bàn phím ----------

        Rectangle GioRect() { return gioOpen ? new Rectangle(rGio.X, rGio.Y, rGio.Width, S(38)) : rGio; }

        string HitButton(Point p)
        {
            if (weatherView)
            {
                if (rBack.Contains(p)) return "back";
                if (rPlace.Contains(p)) return "place";
            }
            else
            {
                if (rPrev.Contains(p)) return "prev";
                if (rNext.Contains(p)) return "next";
                if (rCard.Contains(p) || rToday.Contains(p)) return "today";
                if (GioRect().Contains(p)) return "gio";
            }
            if (rWeather.Contains(p)) return "weather";
            if (rAdd.Contains(p)) return "add";
            if (rConvert.Contains(p)) return "convert";
            if (rEvents.Contains(p)) return "events";
            if (rUpdate.Contains(p)) return "update";
            return "";
        }

        int HitCell(Point p)
        {
            if (weatherView) return -1;
            for (int i = 0; i < 42; i++) if (cellRect[i].Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string h = HitButton(e.Location);
            int c = HitCell(e.Location);
            Cursor = (h.Length > 0 || c >= 0) ? Cursors.Hand : Cursors.Default;
            if (h != hover || c != hoverCell) { hover = h; hoverCell = c; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover.Length > 0 || hoverCell >= 0) { hover = ""; hoverCell = -1; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right)
            {
                int rc = HitCell(e.Location);
                if (rc >= 0) { menuDate = cellDate[rc]; Select(menuDate); cellMenu.Show(this, e.Location); }
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            // Vừa bấm chuyển lịch và thời tiết mà bấm đúp thì bỏ cú thứ hai, kẻo trúng nút khác ở cùng chỗ
            bool vuaChuyen = (DateTime.Now - toggledAt).TotalMilliseconds < 600;
            toggledAt = DateTime.MinValue;
            if (e.Clicks == 2 && vuaChuyen) return;
            string h = HitButton(e.Location);
            // Bấm đúp vào một ngày: thêm sự kiện vào ngày đó (cú bấm đầu đã chọn ngày)
            if (e.Clicks == 2 && h.Length == 0 && HitCell(e.Location) >= 0) { RequestAdd(selected); return; }
            if (h == "add") { RequestAdd(null); return; }
            if (h == "weather" && !Weather.HasPlace || h == "place") { HidePopup(); if (PlaceRequested != null) PlaceRequested(this, EventArgs.Empty); return; }
            if (h == "weather" || h == "back") { weatherView = !weatherView; toggledAt = DateTime.Now; hover = ""; hoverCell = -1; Invalidate(); return; }
            if (h == "events") { HidePopup(); if (EventsRequested != null) EventsRequested(this, EventArgs.Empty); return; }
            if (h == "update") { HidePopup(); if (UpdateRequested != null) UpdateRequested(this, EventArgs.Empty); return; }
            if (h == "gio") { gioOpen = !gioOpen; Invalidate(); return; }
            if (h == "prev") Select(selected.AddMonths(-1));   // ngày chọn đi theo tháng, khối đầu cho biết đang xem tháng nào
            else if (h == "next") Select(selected.AddMonths(1));
            else if (h == "today") { today = DateTime.Today; SetView(today, today); }
            else if (h == "convert") { if (ConvertRequested != null) ConvertRequested(this, EventArgs.Empty); }
            else
            {
                int c = HitCell(e.Location);
                if (c >= 0) Select(cellDate[c]);
            }
        }

        void RequestAdd(DateTime? d)
        {
            HidePopup();
            // Xử lý xong cú bấm rồi mới mở hộp, để lịch đóng hẳn trước
            BeginInvoke((Action)delegate { if (AddEventRequested != null) AddEventRequested(d); });
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (weatherView) return;
            Select(selected.AddMonths(e.Delta > 0 ? -1 : 1));
        }

        void Select(DateTime d)
        {
            if (d.Month != viewMonth.Month || d.Year != viewMonth.Year) SetView(d, d);
            else { selected = d; Invalidate(); }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (weatherView && keyData != Keys.Escape && keyData != (Keys.Control | Keys.N)) return base.ProcessCmdKey(ref msg, keyData);
            switch (keyData)
            {
                case Keys.Escape: if (weatherView) { weatherView = false; Invalidate(); } else HidePopup(); return true;
                case Keys.Control | Keys.N: RequestAdd(null); return true;
                case Keys.Left: Select(selected.AddDays(-1)); return true;
                case Keys.Right: Select(selected.AddDays(1)); return true;
                case Keys.Up: Select(selected.AddDays(-7)); return true;
                case Keys.Down: Select(selected.AddDays(7)); return true;
                case Keys.PageUp: Select(selected.AddMonths(-1)); return true;
                case Keys.PageDown: Select(selected.AddMonths(1)); return true;
                case Keys.Home: today = DateTime.Today; SetView(today, today); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        public DateTime Selected { get { return selected; } }
    }
}
