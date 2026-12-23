// Chạy thử giao diện thật trên Windows: mở từng cửa sổ, giả lập bấm chuột, chụp ảnh để xem lại, thử tải thời tiết thật.
// Dùng sự kiện mẫu nên bỏ qua khi máy đang có danh sách sự kiện thật.
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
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
        try { Chay(); }
        finally { try { File.Delete(EventStore.LocalPath); } catch { } }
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

        EventsForm ds = new EventsForm(); ds.Show(); Chup(ds, "10-danh-sach"); ds.Hide();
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

    static int DeviceDpi(this Control c) { using (Graphics g = c.CreateGraphics()) return (int)g.DpiX; }
}
