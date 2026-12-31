// Chạy thử giao diện thật trên Windows: mở từng cửa sổ, giả lập bấm chuột, chụp ảnh để xem lại, thử tải thời tiết thật.
// Dùng sự kiện mẫu nên bỏ qua khi máy đang có danh sách sự kiện thật.
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using LichAm;

static class ChupGiaoDien
{
    const BindingFlags Rieng = BindingFlags.NonPublic | BindingFlags.Instance;
    static string dir;
    static int fail;

    static void Ok(bool ok, string s) { Console.WriteLine((ok ? "OK   " : "SAI  ") + s); if (!ok) fail++; }
    static T Lay<T>(object o, string ten) { return (T)o.GetType().GetField(ten, Rieng).GetValue(o); }
    static void Dat(object o, string ten, object v) { o.GetType().GetField(ten, Rieng).SetValue(o, v); }
    static void Goi(object o, string ten, params object[] a) { o.GetType().GetMethod(ten, Rieng).Invoke(o, a); }
    static void Cho(int ms) { for (int i = 0; i < ms / 20; i++) { Application.DoEvents(); Thread.Sleep(20); } }

    static void Chup(Form f, string ten)
    {
        f.Refresh(); Cho(200);
        using (Bitmap b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, new Rectangle(Point.Empty, f.Size)); b.Save(Path.Combine(dir, ten + ".png")); }
    }

    static void Bam(CalendarForm c, string vung, int lan)
    {
        Rectangle r = Lay<Rectangle>(c, vung);
        Goi(c, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, lan, r.X + r.Width / 2, r.Y + r.Height / 2, 0));
    }

    static WeatherData Mau()
    {
        StringBuilder t = new StringBuilder(), n = new StringBuilder(), m = new StringBuilder(), d = new StringBuilder();
        for (int i = 0; i < 168; i++)
        {
            string c = i > 0 ? "," : "";
            t.Append(c + "\"" + DateTime.Today.AddHours(i).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture) + "\"");
            n.Append(c + (18.2 - 3 * Math.Cos((i % 24 - 2.5) * Math.PI / 12)).ToString("0.0", CultureInfo.InvariantCulture));
            m.Append(c + (int)Math.Max(0, 100 * Math.Sin(i / 5.0)));
        }
        for (int i = 0; i < 7; i++) d.Append((i > 0 ? "," : "") + "\"" + DateTime.Today.AddDays(i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\"");
        return WeatherData.Parse("{\"current\":{\"temperature_2m\":21.2,\"apparent_temperature\":20.6,\"relative_humidity_2m\":78,\"weather_code\":61,\"is_day\":1},\"hourly\":{\"time\":[" + t + "],\"temperature_2m\":[" + n + "],\"precipitation_probability\":[" + m +
            "]},\"daily\":{\"time\":[" + d + "],\"weather_code\":[61,3,2,0,45,95,65],\"temperature_2m_max\":[21,23,24,26,22,20,19],\"temperature_2m_min\":[15,14,15,17,16,15,13],\"precipitation_probability_max\":[60,10,5,0,20,85,100]}}", DateTime.Now);
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (File.Exists(EventStore.LocalPath)) { Console.WriteLine("BỎ QUA: máy này đang có danh sách sự kiện thật"); return 0; }
        dir = args[0];
        Directory.CreateDirectory(dir);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try { Chay(); PhongChu(); if (args.Length > 1) { BamDongHo(args[1]); DoRam(args[1]); } }
        finally { try { File.Delete(EventStore.LocalPath); } catch { } XoaCaiDatWidget(); }
        Console.WriteLine(fail == 0 ? "GIAO DIỆN ĐÚNG" : "GIAO DIỆN CÓ " + fail + " LỖI");
        return fail;
    }

    static void Chay()
    {
        LunarDate nay = Lunar.FromSolar(DateTime.Today);
        for (int i = 1; i <= 3; i++) EventStore.Replace(null, UserEvent.FromLine("DUONG|" + DateTime.Today.Day + "|" + DateTime.Today.Month + "|3|Sự kiện hôm nay số " + i));
        EventStore.Replace(null, UserEvent.FromLine("AM|15|8|3|Giỗ ông"));

        CalendarForm c = new CalendarForm();
        DateTime? xin = DateTime.MinValue;
        int lanXin = 0, chonNoi = 0;
        c.AddEventRequested += delegate(DateTime? d) { xin = d; lanXin++; };
        c.PlaceRequested += delegate { chonNoi++; };
        c.ShowNear(Rectangle.Empty); Chup(c, "1-chua-chon-noi");
        Ok(Screen.PrimaryScreen.WorkingArea.Contains(c.Bounds), "Lịch nằm gọn trong màn hình " + Screen.PrimaryScreen.WorkingArea.Size + ", lịch " + c.Size);
        Bam(c, "rWeather", 1); Ok(chonNoi == 1 && !c.Visible, "Chưa chọn nơi thì bấm thời tiết ra hộp chọn nơi");

        Weather.Place = "Thanh Hóa"; Weather.Data = Mau();
        c.ShowNear(Rectangle.Empty); Chup(c, "2-lich");
        Bam(c, "rWeather", 1); Ok(Lay<bool>(c, "weatherView"), "Bấm thời tiết thì ra biểu đồ"); Chup(c, "3-thoi-tiet");
        DateTime thang = Lay<DateTime>(c, "viewMonth");
        Bam(c, "rBack", 1); Bam(c, "rBack", 2);
        Ok(!Lay<bool>(c, "weatherView") && Lay<DateTime>(c, "viewMonth") == thang, "Bấm đúp Về lịch không làm nhảy tháng");
        Rectangle o = Lay<Rectangle[]>(c, "cellRect")[17];
        DateTime ngay = Lay<DateTime[]>(c, "cellDate")[17];
        for (int i = 1; i <= 2; i++) Goi(c, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, i, o.X + 5, o.Y + 5, 0));
        Cho(100); Ok(lanXin == 1 && xin == ngay && !c.Visible, "Bấm đúp ô ngày: thêm đúng ngày đó, lịch đóng lại");
        c.ShowNear(Rectangle.Empty); Bam(c, "rAdd", 1); Cho(100); Ok(lanXin == 2 && xin == null, "Nút Thêm sự kiện: để trống ngày cho gõ");
        c.ShowNear(Rectangle.Empty); Bam(c, "rNext", 1);
        Ok(Lay<DateTime>(c, "selected") == DateTime.Today.AddMonths(1) && Lay<DateTime>(c, "viewMonth").Month == DateTime.Today.AddMonths(1).Month, "Mũi tên sang tháng sau: ngày chọn đi theo tháng");
        Chup(c, "2b-thang-sau");
        Bam(c, "rCard", 1); Ok(Lay<DateTime>(c, "selected") == DateTime.Today, "Bấm thẻ ngày: về hôm nay");
        Bam(c, "rNext", 1); Bam(c, "rToday", 1); Ok(Lay<DateTime>(c, "selected") == DateTime.Today, "Bấm nút Hôm nay: về hôm nay");
        Bam(c, "rPrev", 1); Ok(Lay<DateTime>(c, "selected") == DateTime.Today.AddMonths(-1), "Mũi tên về tháng trước");
        Bam(c, "rGio", 1); Ok(Lay<bool>(c, "gioOpen"), "Bấm dòng giờ tốt: xổ ra"); Chup(c, "2c-gio-tot-xo-ra");
        Bam(c, "rGio", 1); Ok(!Lay<bool>(c, "gioOpen"), "Bấm lần nữa: thu gọn");

        foreach (int muc in new[] { 1, 2 })
        {
            c.ShowNear(Rectangle.Empty); Dat(c, "compact", muc); Goi(c, "BuildLayout"); Chup(c, "4-man-hinh-thap-" + muc);
            Ok(c.Height <= (muc == 1 ? 640 : 600) * c.DeviceDpi() / 96, "Bố cục màn hình thấp mức " + muc + ": " + c.Height);
        }
        Weather.Data.Fetched = DateTime.Now.AddHours(-5);
        c.ShowNear(Rectangle.Empty); Chup(c, "5-mat-mang");
        Theme toi = Theme.Current(); toi.Dark = true; toi.Back = Color.FromArgb(32, 32, 32); toi.Text = Color.White; toi.SubText = Color.FromArgb(160, 160, 160);
        toi.Hover = Color.FromArgb(56, 56, 56); toi.Border = Color.FromArgb(70, 70, 70); toi.Accent = Color.FromArgb(90, 170, 240); toi.AccentText = Color.Black;
        Weather.Data.Fetched = DateTime.Now; Dat(c, "th", toi); Dat(c, "weatherView", true); Chup(c, "6-nen-toi");
        c.HidePopup();
        Widget();

        string err;
        EventEditDialog d1 = new EventEditDialog(null, null); d1.Show();
        Lay<TextBox>(d1, "name").Text = "Giỗ ông"; Lay<TextBox>(d1, "date").Text = "15/8";
        UserEvent e1 = d1.Result(out err); Ok(e1 != null && e1.ToLine() == "AM|15|8|3|Giỗ ông", "Gõ 15/8 âm"); Chup(d1, "7-them-am");
        Lay<RadioButton>(d1, "duong").Checked = true; Lay<TextBox>(d1, "date").Text = "20/8/2099";
        e1 = d1.Result(out err); Ok(e1 != null && !e1.IsLunar && e1.Year == 2099, "Gõ kèm năm dương lịch là việc một lần"); Chup(d1, "8-them-duong");
        Lay<TextBox>(d1, "date").Text = "31/6"; Ok(d1.Result(out err) == null && err.Length > 0 && !Lay<Button>(d1, "ok").Enabled, "Ngày không có thật thì không cho lưu"); Chup(d1, "9-ngay-sai");
        d1.Close();
        DateTime nhuan = new DateTime(2028, 7, 1);   // tháng 5 nhuận Mậu Thân
        EventEditDialog d2 = new EventEditDialog(null, nhuan); Lay<CheckBox>(d2, "yearly").Checked = false;
        UserEvent e2 = d2.Result(out err); Ok(Lunar.FromSolar(nhuan).Leap && e2 != null && e2.Next(DateTime.Today) == nhuan, "Ngày trong tháng nhuận, việc một lần giữ đúng ngày đã bấm");
        EventEditDialog d3 = new EventEditDialog(null, new DateTime(2098, 1, 8)); Lay<RadioButton>(d3, "duong").Checked = true;
        Ok(Lay<TextBox>(d3, "date").Text == "8/1/2098", "Đổi âm sang dương thì ngày đổi theo");

        EventStore.Replace(null, UserEvent.FromLine("NAM2099|DUONG|20|12|3|Hạn nộp hồ sơ"));
        EventsForm ds = new EventsForm(); ds.Show(); Chup(ds, "10-danh-sach");
        ListView bang = Lay<ListView>(ds, "list"); string cat = "";
        for (int i = 1; i < 4; i++)
        {
            int co = bang.Columns[i].Width;
            bang.AutoResizeColumn(i, ColumnHeaderAutoResizeStyle.ColumnContent);   // Windows tự tính bề rộng đủ cho chữ dài nhất
            if (bang.Columns[i].Width > co) cat += " cột " + i + " cần " + bang.Columns[i].Width + ", có " + co;
        }
        Ok(cat == "", "Danh sách sự kiện: cột ngày không bị cắt chữ" + cat); ds.Hide();
        PlaceDialog noi = new PlaceDialog(); noi.Show(); Chup(noi, "11-chon-noi"); Ok(noi.Place == "Thanh Hóa", "Hộp chọn nơi nhớ nơi đang dùng"); noi.Hide();

        // Thời tiết thật. Máy không có mạng thì chỉ báo, không coi là lỗi chương trình.
        Weather.SetPlace("Hà Nội");
        for (int i = 0; i < 150 && Weather.Data == null; i++) Cho(200);
        if (Weather.Data == null) Console.WriteLine("CHÚ Ý: không tải được thời tiết thật (mạng hoặc Open-Meteo từ chối)");
        else
        {
            WeatherData w = Weather.Data;
            Ok(w.HourTime.Length == 168 && w.DayTime.Length == 7 && w.Temp > -10 && w.Temp < 50 && Weather.MoTa(w.Code).Length > 0, "Thời tiết thật Hà Nội: " + w.Temp + " độ, " + Weather.MoTa(w.Code));
        }
    }

    static void XoaCaiDatWidget()
    {
        try
        {
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\VN_LichAm", true))
                if (k != null) foreach (string n in k.GetValueNames()) if (n.StartsWith("Widget")) k.DeleteValue(n, false);
        }
        catch { }
    }

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint op);

    // Chụp màn hình có cả cửa sổ lớp (layered) như widget: cần cờ CAPTUREBLT, Graphics.CopyFromScreen không nhận cờ này.
    static Bitmap ChupManHinh(Rectangle r)
    {
        Bitmap b = new Bitmap(r.Width, r.Height);
        IntPtr man = GetDC(IntPtr.Zero);
        using (Graphics g = Graphics.FromImage(b))
        {
            IntPtr hdc = g.GetHdc();
            BitBlt(hdc, 0, 0, r.Width, r.Height, man, r.X, r.Y, 0x00CC0020 | 0x40000000);   // SRCCOPY | CAPTUREBLT
            g.ReleaseHdc(hdc);
        }
        ReleaseDC(IntPtr.Zero, man);
        return b;
    }

    // Ảnh widget đặt trên nền giả hình nền màn hình để xem nền mờ, trong suốt.
    // Số ngày âm lớn của widget phải hiện đủ chữ số và nằm trong bề rộng đã đo, ở mọi cỡ chữ, độ phóng màn hình.
    static void SoNgayDuChuSo()
    {
        string sai = "";
        foreach (float u in new[] { 0.6f, 0.8f, 1f, 1.25f, 1.5f, 1.75f, 2f, 2.5f, 3f, 4.5f })
            using (Font f = new Font("Segoe UI Light", 48 * u, GraphicsUnit.Pixel))
                for (int ngay = 1; ngay <= 30; ngay++)
                {
                    string so = ngay.ToString();
                    float rong = WidgetForm.DoRongSo(so, f);
                    Rectangle ca = KhungSo(so, f, u), dau = KhungSo(so.Substring(0, 1), f, u);
                    bool du = so.Length == 1 || ca.Width > dau.Width * 1.5;
                    if (!du || ca.Right > 10 * u + rong + 2 * u) sai += " " + so + "@" + u + " (vẽ " + ca.Width + ", đo " + Math.Round(rong) + ")";
                }
        Ok(sai == "", "Widget: số ngày âm hiện đủ chữ số, không lấn sang chữ bên cạnh" + sai);
    }

    static Rectangle KhungSo(string so, Font f, float u)
    {
        using (Bitmap b = new Bitmap((int)(200 * u), (int)(100 * u), System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        {
            using (Graphics g = Graphics.FromImage(b))
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.Clear(Color.Transparent);
                WidgetForm.VeSo(g, so, f, Color.Black, new PointF(10 * u, 0), false);
            }
            int x0 = b.Width, x1 = -1, y0 = b.Height, y1 = -1;
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                    if (b.GetPixel(x, y).A > 40) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
            return x1 < 0 ? Rectangle.Empty : Rectangle.FromLTRB(x0, y0, x1 + 1, y1 + 1);
        }
    }

    static void ChupWidget(WidgetForm w, string ten)
    {
        using (Bitmap b = w.TaoAnh(DateTime.Now))
        using (Bitmap o = new Bitmap(b.Width + 60, b.Height + 60))
        using (Graphics g = Graphics.FromImage(o))
        {
            using (System.Drawing.Drawing2D.LinearGradientBrush br = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(Point.Empty, o.Size), Color.FromArgb(40, 90, 140), Color.FromArgb(200, 150, 90), 45f))
                g.FillRectangle(br, 0, 0, o.Width, o.Height);
            g.DrawImage(b, 30, 30);
            o.Save(Path.Combine(dir, ten + ".png"));
        }
    }

    static void Widget()
    {
        XoaCaiDatWidget();
        Ok(new WidgetForm().TaoAnh(DateTime.Now).Width > 500, "Lần đầu chạy: widget ở khổ lớn (hai cột)");
        Settings.Set("WidgetKho", 0);   // các bước sau thử ở khổ gọn cho vừa màn hình máy thử
        WidgetForm w = new WidgetForm();
        int bam = 0;
        w.Clicked += delegate { bam++; };
        Ok(w.Bat, "Widget bật sẵn ở lần chạy đầu");
        w.Hien(); Cho(300);
        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        Ok(w.Visible && wa.Contains(w.Bounds) && w.Width > 200 && w.Height > 150, "Widget hiện ở góc phải, gọn trong màn hình: " + w.Bounds);
        Ok((GetWindowLong(w.Handle, -20) & 8) == 0, "Mặc định widget nằm dưới các cửa sổ (không luôn trên cùng)");
        IntPtr nen = WidgetForm.ManHinhNen();
        if (nen == IntPtr.Zero) Console.WriteLine("CHÚ Ý: máy thử không có màn hình nền Explorer, bỏ qua thử thứ tự lớp");
        else
        {
            Goi(w, "DatLop"); Goi(w, "DatLop");   // gọi lại nhiều lần như khi bấm, làm mới màn hình nền
            bool tren = false;
            for (IntPtr h = GetWindow(w.Handle, 2); h != IntPtr.Zero; h = GetWindow(h, 2)) if (h == nen) { tren = true; break; }
            Ok(tren, "Widget nằm trên màn hình nền, không bị màn hình nền che");
        }
        using (Bitmap b = ChupManHinh(new Rectangle(w.Left - 20, w.Top - 20, w.Width + 40, w.Height + 40)))
        {
            b.Save(Path.Combine(dir, "13-widget-tren-man-hinh.png"));
            Color giua = b.GetPixel(20 + w.Width / 2, 20 + w.Height / 2), ngoai = b.GetPixel(5, 5);
            Ok(giua != ngoai, "Widget vẽ thật lên màn hình (điểm giữa " + giua + ", ngoài " + ngoai + ")");
        }
        ChupWidget(w, "13a-widget-nen-vua");
        Goi(w, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 30, 30, 0));
        Goi(w, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, 30, 30, 0));
        Ok(bam == 1, "Bấm vào widget: mở lịch");
        int rong = w.Width;
        Goi(w, "DatCo", 150); Cho(200);
        Ok(Math.Abs(w.Width - rong * 1.5) <= 3 && Settings.Get("WidgetCo", 0) == 150, "Chỉnh cỡ 150%: rộng " + rong + " -> " + w.Width + ", nhớ cỡ");
        ChupWidget(w, "13b-widget-co-150");
        Goi(w, "DatCo", 100);
        Dat(w, "nen", 3); ChupWidget(w, "13c-widget-trong-suot");
        Dat(w, "nen", 0); Dat(w, "hien", 0); ChupWidget(w, "13d-widget-gon");
        Ok(w.TaoAnh(DateTime.Now).Height < w.Height, "Tắt bớt nội dung thì widget thấp lại");
        Dat(w, "hien", 31); Dat(w, "nen", 1);

        // Khổ: rộng thêm cột 7 ngày tới, lớn thêm biểu đồ thời tiết
        int caoGon = w.Height;
        Goi(w, "DatKho", 1); Cho(200);
        int caoRong = w.Height;
        Ok(w.Width >= 590 && Settings.Get("WidgetKho", -1) == 1, "Khổ rộng: hai cột, rộng " + w.Width + ", cao " + caoRong + " (gọn cao " + caoGon + ")");
        ChupWidget(w, "13e-widget-kho-rong");
        Goi(w, "DatKho", 2); Cho(200);
        Ok(w.Height > caoRong + 150, "Khổ lớn: thêm biểu đồ thời tiết và dự báo 7 ngày, cao " + w.Height);
        Ok(wa.Contains(w.Bounds) || w.Height > wa.Height, "Khổ lớn vẫn nằm trong màn hình: " + w.Bounds);
        ChupWidget(w, "13f-widget-kho-lon");
        using (Bitmap b = ChupManHinh(w.Bounds)) b.Save(Path.Combine(dir, "13g-widget-kho-lon-tren-man-hinh.png"));
        Dat(w, "nen", 3); ChupWidget(w, "13h-widget-kho-lon-trong-suot"); Dat(w, "nen", 1);
        SoNgayDuChuSo();
        foreach (DateTime d in new[] { new DateTime(2026, 12, 31, 16, 20, 0), new DateTime(2027, 1, 1, 0, 5, 0) })
            using (Bitmap b = w.TaoAnh(d)) b.Save(Path.Combine(dir, "13i-widget-" + d.ToString("dd-MM-yyyy") + ".png"));
        Goi(w, "DatKho", 0); Cho(200);
        // Kéo góc dưới phải ra thì khổ to lên
        Goi(w, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, w.Width - 5, w.Height - 5, 0));
        SetCursorPos(w.Left + 640, w.Top + 300); Cho(50);
        Goi(w, "OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, 640, 300, 0));
        Goi(w, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, 640, 300, 0));
        Ok(Settings.Get("WidgetKho", -1) == 1 && w.Width >= 590 && bam == 1, "Kéo góc dưới phải ra: chuyển sang khổ rộng, không mở lịch");
        Goi(w, "DatKho", 0); Cho(200);

        Point moi = new Point(wa.Left + 100, wa.Top + 120);
        Dat(w, "viTri", moi); Goi(w, "LuuViTri"); Goi(w, "Ve"); Cho(200);
        Ok(w.Location == moi, "Đặt widget chỗ khác: " + w.Location);
        WidgetForm w2 = new WidgetForm(); w2.Hien(); Cho(200);
        Ok(w2.Location == moi, "Mở lại: widget về đúng chỗ cũ " + w2.Location);
        w2.Dispose();
        Settings.Set("WidgetX", -30000); Settings.Set("WidgetY", -30000);
        WidgetForm w3 = new WidgetForm(); w3.Hien(); Cho(200);
        Ok(wa.Contains(w3.Bounds), "Chỗ cũ nằm ngoài màn hình (rút màn hình phụ): widget về góc phải " + w3.Bounds);
        w3.Dispose();
        w.DatBat(false); Cho(100);
        Ok(!w.Visible && !w.Bat, "Ẩn widget: tắt hẳn, lần sau mở máy cũng không hiện");
        w.Dispose();
        XoaCaiDatWidget();
    }

    // Đo bộ nhớ của đúng file exe phát hành khi chạy nền: bật widget và tắt widget.
    static void DoRam(string exe)
    {
        Console.WriteLine("File exe: " + (new FileInfo(exe).Length / 1024) + " KB");
        foreach (int bat in new[] { 1, 0 })
        {
            Settings.Set("Widget", bat);
            System.Diagnostics.Process p = System.Diagnostics.Process.Start(exe, "--auto");
            try
            {
                Cho(15000);
                p.Refresh();
                Console.WriteLine("RAM " + (bat == 1 ? "bật widget" : "tắt widget") + ": working set " + (p.WorkingSet64 >> 20) + " MB, riêng (private) " + (p.PrivateMemorySize64 >> 20) + " MB, đỉnh " + (p.PeakWorkingSet64 >> 20) + " MB");
                if (bat == 1)
                {
                    TimeSpan t0 = p.TotalProcessorTime;
                    Cho(10000); p.Refresh();
                    double ms = (p.TotalProcessorTime - t0).TotalMilliseconds;
                    Console.WriteLine("CPU bật widget, đồng hồ chạy giây: " + Math.Round(ms) + " ms trong 10 giây (" + Math.Round(ms / 100, 2) + "% một nhân)");
                    Ok(ms < 1000, "Widget chạy giây vẫn nhẹ: dưới 10% một nhân");
                    bool co = false;
                    EnumWindows(delegate(IntPtr h, IntPtr l)
                    {
                        int pid; GetWindowThreadProcessId(h, out pid);
                        StringBuilder s = new StringBuilder(100); GetWindowText(h, s, 100);
                        if (pid == p.Id && IsWindowVisible(h) && s.ToString() == "Widget lịch âm") co = true;
                        return true;
                    }, IntPtr.Zero);
                    Ok(co, "File exe chạy nền: widget hiện trên màn hình");
                    using (Bitmap b = ChupManHinh(Screen.PrimaryScreen.Bounds)) b.Save(Path.Combine(dir, "14-man-hinh-co-widget.png"));
                }
            }
            finally { try { p.Kill(); p.WaitForExit(5000); } catch { } }
        }
        XoaCaiDatWidget();
    }

    // Màn hình Full HD phóng chữ 100%, 125%, 150%: lịch vừa màn hình, chữ ở các nút không bị cắt.
    static void PhongChu()
    {
        foreach (float k in new[] { 1f, 1.25f, 1.5f })
        {
            CalendarForm c = new CalendarForm();
            float goc = Lay<float>(c, "sc");
            foreach (FieldInfo f in typeof(CalendarForm).GetFields(Rieng))
                if (f.FieldType == typeof(Font)) { Font cu = (Font)f.GetValue(c); f.SetValue(c, new Font(cu.FontFamily, cu.Size * k / goc, cu.Style)); }
            Dat(c, "sc", k);
            int cao = 1080 - (int)(48 * k) - (int)(12 * k), muc = 0, h = 0;
            for (; muc <= 2; muc++)
            {
                Dat(c, "compact", muc); Goi(c, "BuildLayout");
                h = Lay<int>(c, "yFooter") + (int)(42 * k);   // không dùng c.Height: Windows chặn cửa sổ theo cỡ màn hình đang chạy
                if (h <= cao) break;
            }
            Ok(muc < 2, "Full HD " + k * 100 + "%: vừa màn hình, còn thời tiết (mức gọn " + muc + ", cao " + h + "/" + cao + ")");
            Font nho = Lay<Font>(c, "fSmall"), nut = Lay<Font>(c, "fBtn"), tieuDe = Lay<Font>(c, "fTitle");
            string[,] chu = { { "rAdd", "Thêm sự kiện", "34" }, { "rEvents", "Danh sách", "12" }, { "rConvert", "Đổi âm ↔ dương", "12" },
                { "rPlace", "Đổi nơi", "4" }, { "rBack", "Về lịch", "4" }, { "rToday", "Hôm nay", "4" }, { "rTitle", "Chủ Nhật, 28/12/2026", "0" } };
            for (int i = 0; i < chu.GetLength(0); i++)
            {
                Font fo = i < 3 ? nho : i < 6 ? nut : tieuDe;
                int can = TextRenderer.MeasureText(chu[i, 1], fo, Size.Empty, TextFormatFlags.NoPadding).Width, co = Lay<Rectangle>(c, chu[i, 0]).Width - (int)(int.Parse(chu[i, 2]) * k);
                Ok(can <= co, "  chữ \"" + chu[i, 1] + "\" cần " + can + ", có " + co);
            }
            int chuThich = Lay<int>(c, "pad") + (int)(74 * k);   // ba dấu màu và khoảng cách của dòng chú thích
            foreach (string s in new[] { "Ngày lễ", "Sự kiện của bạn", "Hoàng đạo" }) chuThich += TextRenderer.MeasureText(s, Lay<Font>(c, "fCellLunar"), Size.Empty, TextFormatFlags.NoPadding).Width;
            Ok(chuThich < Lay<Rectangle>(c, "rToday").Left, "  dòng chú thích tới " + chuThich + ", nút Hôm nay từ " + Lay<Rectangle>(c, "rToday").Left);
            c.Dispose();
        }
    }

    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, uint d, IntPtr e);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, Duyet f, IntPtr l);
    delegate bool Duyet(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(Duyet f, IntPtr l);

    static bool DangHien(int pid)
    {
        bool co = false;
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            int p; GetWindowThreadProcessId(h, out p);
            StringBuilder s = new StringBuilder(100); GetWindowText(h, s, 100);
            if (p == pid && IsWindowVisible(h) && s.ToString() == "Lịch âm") co = true;
            return true;
        }, IntPtr.Zero);
        return co;
    }

    static string TrenCung()
    {
        IntPtr h = GetForegroundWindow();
        StringBuilder c = new StringBuilder(200), t = new StringBuilder(200); GetClassName(h, c, 200); GetWindowText(h, t, 200);
        int p; GetWindowThreadProcessId(h, out p);
        string ten = ""; try { ten = System.Diagnostics.Process.GetProcessById(p).ProcessName; } catch { }
        return ten + " / " + c + " / " + t;
    }

    static void BamChuot(int x, int y)
    {
        SetCursorPos(x, y); Cho(200);
        mouse_event(2, 0, 0, 0, IntPtr.Zero); Cho(60); mouse_event(4, 0, 0, 0, IntPtr.Zero); Cho(1500);
    }

    // Chạy đúng file exe phát hành, bấm vào đồng hồ thật trên thanh tác vụ.
    static void BamDongHo(string exe)
    {
        IntPtr tb = FindWindow("Shell_TrayWnd", null);
        Console.WriteLine("Thanh tác vụ: " + (tb != IntPtr.Zero ? "có" : "không") + ", explorer: " + System.Diagnostics.Process.GetProcessesByName("explorer").Length + ", trên cùng: " + TrenCung() + ", phiên tương tác: " + Environment.UserInteractive);
        if (tb == IntPtr.Zero)
        {
            System.Diagnostics.Process.Start("explorer.exe");
            for (int i = 0; i < 100 && (tb = FindWindow("Shell_TrayWnd", null)) == IntPtr.Zero; i++) Cho(200);
            Console.WriteLine("Mở explorer: " + (tb != IntPtr.Zero ? "đã có thanh tác vụ" : "vẫn không có"));
            Cho(5000);
        }
        if (tb != IntPtr.Zero)
        {
            EnumChildWindows(tb, delegate(IntPtr h, IntPtr l) { StringBuilder s = new StringBuilder(100); GetClassName(h, s, 100); Console.WriteLine("  con: " + s + " hiện=" + IsWindowVisible(h)); return true; }, IntPtr.Zero);
            try
            {
                foreach (System.Windows.Automation.AutomationElement e in System.Windows.Automation.AutomationElement.FromHandle(tb).FindAll(System.Windows.Automation.TreeScope.Descendants,
                    new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Button)))
                    Console.WriteLine("  nút: " + e.Current.ClassName + " | " + e.Current.Name.Replace("\n", " ") + " | " + e.Current.BoundingRectangle);
            }
            catch (Exception ex) { Console.WriteLine("  UIA: " + ex.Message); }
        }
        ClockHook do_ = new ClockHook(); do_.Enabled = false; do_.Start();   // chỉ để dò vị trí đồng hồ
        for (int i = 0; i < 100 && do_.MainClock.IsEmpty; i++) Cho(200);
        Rectangle r = do_.MainClock; do_.Dispose();
        if (r.IsEmpty) { Console.WriteLine("CHÚ Ý: máy này không có đồng hồ trên thanh tác vụ, bỏ qua phần bấm đồng hồ"); return; }
        int x = r.X + r.Width / 2, y = r.Y + r.Height / 2;
        Console.WriteLine("Đồng hồ ở " + r + ", Windows " + Environment.OSVersion.Version);
        BamChuot(x, y); Console.WriteLine("Chưa chạy Lịch âm, bấm đồng hồ ra: " + TrenCung());
        SendKeys.SendWait("{ESC}"); Cho(1000);
        System.Diagnostics.Process p = System.Diagnostics.Process.Start(exe, "--auto");
        try
        {
            Cho(12000);
            Ok(!p.HasExited && !DangHien(p.Id), "File exe chạy nền, chưa tự hiện lịch");
            BamChuot(x, y); string tren = TrenCung();
            Ok(DangHien(p.Id), "Bấm đồng hồ: Lịch âm hiện ra");
            Ok(tren.StartsWith(System.Diagnostics.Process.GetProcessById(p.Id).ProcessName), "Lịch Windows không bật lên cùng, trên cùng là: " + tren);
            using (Bitmap b = new Bitmap(Screen.PrimaryScreen.Bounds.Width, Screen.PrimaryScreen.Bounds.Height))
            { using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(0, 0, 0, 0, b.Size); b.Save(Path.Combine(dir, "12-man-hinh.png")); }
            BamChuot(x, y); Ok(!DangHien(p.Id), "Bấm đồng hồ lần nữa: lịch đóng");
            for (int i = 0; i < 6; i++) BamChuot(x, y);
            Ok(!DangHien(p.Id) && !p.HasExited, "Bấm liên tục 6 lần: mở đóng đúng nhịp");
            BamChuot(x, y); BamChuot(200, 200); Ok(!DangHien(p.Id), "Bấm ra ngoài: lịch đóng");
        }
        finally { try { p.Kill(); } catch { } }
    }

    static int DeviceDpi(this Control c) { using (Graphics g = c.CreateGraphics()) return (int)g.DpiX; }
}
