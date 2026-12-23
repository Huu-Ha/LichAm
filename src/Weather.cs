// Thời tiết từ Open-Meteo (https://open-meteo.com, dữ liệu CC BY 4.0, miễn phí cho việc không thương mại):
// chọn nơi, tải ngầm, lưu lại lần tải gần nhất để mất mạng vẫn xem được, vẽ hình thời tiết.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace LichAm
{
    public class WeatherData
    {
        public DateTime Fetched;
        public double Temp, Feels, Humidity;
        public int Code;
        public bool IsDay;
        public DateTime[] HourTime, DayTime;
        public double[] HourTemp, HourRain, DayCode, DayMax, DayMin, DayRain;

        /// Vị trí của giờ hiện tại trong dãy theo giờ, -1 nếu dữ liệu đã quá cũ.
        public int HourIndex(DateTime now)
        {
            for (int i = 0; i < HourTime.Length; i++)
                if (HourTime[i] <= now && now < HourTime[i].AddHours(1)) return i;
            return -1;
        }

        /// Đọc JSON của Open-Meteo. Thiếu phần nào thì trả về null.
        public static WeatherData Parse(string json, DateTime fetched)
        {
            try
            {
                string cur = Section(json, "current"), hour = Section(json, "hourly"), day = Section(json, "daily");
                WeatherData w = new WeatherData();
                w.Fetched = fetched;
                w.Temp = One(cur, "temperature_2m");
                w.Feels = One(cur, "apparent_temperature");
                w.Humidity = One(cur, "relative_humidity_2m");
                w.Code = (int)One(cur, "weather_code");
                w.IsDay = One(cur, "is_day") > 0;
                w.HourTime = Times(hour);
                w.HourTemp = Many(hour, "temperature_2m", w.HourTime.Length);
                w.HourRain = Many(hour, "precipitation_probability", w.HourTime.Length);
                w.DayTime = Times(day);
                w.DayCode = Many(day, "weather_code", w.DayTime.Length);
                w.DayMax = Many(day, "temperature_2m_max", w.DayTime.Length);
                w.DayMin = Many(day, "temperature_2m_min", w.DayTime.Length);
                w.DayRain = Many(day, "precipitation_probability_max", w.DayTime.Length);
                return w;
            }
            catch { return null; }
        }

        static string Section(string json, string name)
        {
            Match m = Regex.Match(json, "\"" + name + "\"\\s*:\\s*\\{([^}]*)\\}");
            if (!m.Success) throw new FormatException(name);
            return m.Groups[1].Value;
        }

        static double Num(string s)
        {
            double v;
            return double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0;   // null thì coi là 0
        }

        static double One(string s, string name)
        {
            Match m = Regex.Match(s, "\"" + name + "\"\\s*:\\s*(-?[0-9.]+)");
            if (!m.Success) throw new FormatException(name);
            return Num(m.Groups[1].Value);
        }

        static string[] List(string s, string name)
        {
            Match m = Regex.Match(s, "\"" + name + "\"\\s*:\\s*\\[([^\\]]+)\\]");
            if (!m.Success) throw new FormatException(name);
            return m.Groups[1].Value.Split(',');
        }

        static double[] Many(string s, string name, int count)
        {
            string[] p = List(s, name);
            if (p.Length != count) throw new FormatException(name);
            return Array.ConvertAll<string, double>(p, Num);
        }

        static DateTime[] Times(string s)
        {
            return Array.ConvertAll<string, DateTime>(List(s, "time"), delegate(string x) { return DateTime.Parse(x.Trim().Trim('"'), CultureInfo.InvariantCulture); });
        }
    }

    public static class Weather
    {
        // Tên thành phố, thị xã|vĩ độ|kinh độ. Cấu hình lưu theo tên nên thêm bớt, đổi thứ tự được.
        static readonly string[] Raw = {
            "Hà Nội|21.03|105.85", "TP. Hồ Chí Minh|10.78|106.70", "Hải Phòng|20.86|106.68", "Đà Nẵng|16.07|108.22", "Cần Thơ|10.03|105.78", "Huế|16.46|107.59",
            "Bà Rịa|10.50|107.17", "Bạc Liêu|9.29|105.72", "Bảo Lộc|11.55|107.81", "Bắc Giang|21.27|106.19", "Bắc Kạn|22.15|105.83", "Bắc Ninh|21.19|106.08",
            "Bến Tre|10.24|106.38", "Biên Hòa|10.95|106.82", "Buôn Ma Thuột|12.67|108.04", "Cà Mau|9.18|105.15", "Cao Bằng|22.67|106.26", "Cao Lãnh|10.46|105.63",
            "Đà Lạt|11.94|108.44", "Điện Biên Phủ|21.39|103.02", "Đông Hà|16.82|107.10", "Đồng Hới|17.47|106.62", "Đồng Xoài|11.53|106.89", "Gia Nghĩa|12.00|107.69",
            "Hà Giang|22.82|104.98", "Hạ Long|20.95|107.08", "Hà Tĩnh|18.34|105.91", "Hải Dương|20.94|106.33", "Hòa Bình|20.82|105.34", "Hưng Yên|20.65|106.05",
            "Kon Tum|14.35|108.00", "Lai Châu|22.39|103.46", "Lạng Sơn|21.85|106.76", "Lào Cai|22.49|103.97", "Long Xuyên|10.39|105.44", "Mỹ Tho|10.36|106.36",
            "Nam Định|20.42|106.17", "Nha Trang|12.24|109.19", "Ninh Bình|20.25|105.97", "Phan Rang|11.57|108.99", "Phan Thiết|10.93|108.10", "Phủ Lý|20.54|105.91",
            "Phú Quốc|10.22|103.96", "Pleiku|13.98|108.00", "Quảng Ngãi|15.12|108.80", "Quy Nhơn|13.78|109.22", "Rạch Giá|10.01|105.08", "Sóc Trăng|9.60|105.97",
            "Sơn La|21.33|103.91", "Tam Kỳ|15.57|108.47", "Tân An|10.54|106.41", "Tây Ninh|11.31|106.10", "Thái Bình|20.45|106.34", "Thái Nguyên|21.59|105.85",
            "Thanh Hóa|19.81|105.78", "Thủ Dầu Một|10.98|106.65", "Trà Vinh|9.93|106.34", "Tuy Hòa|13.09|109.31", "Tuyên Quang|21.82|105.21", "Vị Thanh|9.78|105.47",
            "Việt Trì|21.32|105.40", "Vinh|18.68|105.68", "Vĩnh Long|10.25|105.97", "Vĩnh Yên|21.31|105.60", "Vũng Tàu|10.35|107.08", "Yên Bái|21.72|104.91" };

        public const string Off = "-";      // người dùng chọn không hiện thời tiết
        public static string Place = "";    // rỗng: chưa chọn
        public static WeatherData Data;
        public static event EventHandler Changed;   // gọi từ luồng tải, nơi nhận tự chuyển về luồng giao diện
        static int busy;
        static readonly object gate = new object();   // đổi nơi và nhận số liệu không chen nhau
        static DateTime lastTry = DateTime.MinValue;

        public static bool HasPlace { get { return Place.Length > 0 && Place != Off; } }

        public static string[] Places
        {
            get { return Array.ConvertAll<string, string>(Raw, delegate(string s) { return s.Split('|')[0]; }); }
        }

        static string CacheFile
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"VN_LichAm" + Path.DirectorySeparatorChar + "thoi_tiet.txt"); }
        }

        public static void SetPlace(string name)
        {
            lock (gate) { Place = name ?? ""; Data = null; }
            lastTry = DateTime.MinValue;
            if (HasPlace) LoadCache();
            Refresh();
            if (Changed != null) Changed(null, EventArgs.Empty);
        }

        // Dòng đầu file là nơi và giờ tải, phần còn lại là JSON.
        static void LoadCache()
        {
            try
            {
                string s = File.ReadAllText(CacheFile, Encoding.UTF8);
                int nl = s.IndexOf('\n');
                string[] h = s.Substring(0, nl).Trim().Split('|');
                if (h[0] == Place) Data = WeatherData.Parse(s.Substring(nl), DateTime.Parse(h[1], CultureInfo.InvariantCulture));
            }
            catch { }
        }

        /// Tải ngầm nếu dữ liệu đã quá 30 phút. Lỗi mạng thì giữ số cũ, 2 phút sau mới thử lại.
        public static void Refresh()
        {
            if (!HasPlace) return;
            DateTime now = DateTime.Now;
            if (Data != null && (now - Data.Fetched).TotalMinutes < 30 && now >= Data.Fetched) return;
            if ((now - lastTry).TotalMinutes < 2 && now >= lastTry) return;
            string place = Place;
            string line = Array.Find(Raw, delegate(string s) { return s.StartsWith(place + "|"); });
            if (line == null || Interlocked.Exchange(ref busy, 1) == 1) return;
            lastTry = now;
            string[] p = line.Split('|');
            string url = "https://api.open-meteo.com/v1/forecast?latitude=" + p[1] + "&longitude=" + p[2] +
                "&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,is_day" +
                "&hourly=temperature_2m,precipitation_probability" +
                "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max" +
                "&timezone=Asia%2FBangkok&forecast_days=7";
            Thread t = new Thread(delegate()
            {
                bool again = false;
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    string json;
                    using (WebClient wc = new WebClient()) { wc.Encoding = Encoding.UTF8; json = wc.DownloadString(url); }
                    WeatherData w = WeatherData.Parse(json, DateTime.Now);
                    lock (gate)
                    {
                        again = place != Place;   // vừa đổi nơi trong lúc tải
                        if (!again && w != null) Data = w;
                    }
                    if (!again && w != null)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(CacheFile));
                        File.WriteAllText(CacheFile, place + "|" + w.Fetched.ToString("s") + "\n" + json, Encoding.UTF8);
                    }
                }
                catch { again = place != Place; }
                Interlocked.Exchange(ref busy, 0);
                if (again) { lastTry = DateTime.MinValue; Refresh(); }
                if (Changed != null) Changed(null, EventArgs.Empty);
            });
            t.IsBackground = true;
            t.Start();
        }

        public static string MoTa(int code)
        {
            if (code == 0) return "Trời quang";
            if (code == 1) return "Ít mây";
            if (code == 2) return "Mây rải rác";
            if (code == 3) return "Nhiều mây";
            if (code == 45 || code == 48) return "Sương mù";
            if (code >= 51 && code <= 57) return "Mưa phùn";
            if (code == 61 || code == 80) return "Mưa nhỏ";
            if (code == 63 || code == 81) return "Mưa vừa";
            if (code == 65 || code == 82) return "Mưa to";
            if (code == 66 || code == 67) return "Mưa lạnh";
            if ((code >= 71 && code <= 77) || code == 85 || code == 86) return "Tuyết";
            if (code >= 95) return "Dông";
            return "";
        }

        static readonly Color Sun = Color.FromArgb(245, 170, 30), Moon = Color.FromArgb(150, 160, 215), Rain = Color.FromArgb(40, 130, 215);

        /// Vẽ hình thời tiết vừa trong ô r.
        public static void DrawIcon(Graphics g, RectangleF r, int code, bool day, bool dark)
        {
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(r.Width / 32f, r.Height / 32f);   // vẽ trên khung 32 x 32
            bool wet = code >= 51, cloudy = code >= 2;
            if (code <= 2)
            {
                float cx = cloudy ? 11 : 16, cy = cloudy ? 11 : 16, rad = cloudy ? 5.5f : 7;
                if (day)
                {
                    using (SolidBrush b = new SolidBrush(Sun)) g.FillEllipse(b, cx - rad, cy - rad, 2 * rad, 2 * rad);
                    using (Pen p = new Pen(Sun, 2f))
                    {
                        p.StartCap = p.EndCap = LineCap.Round;
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4;
                            float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
                            g.DrawLine(p, cx + c * (rad + 2.5f), cy + s * (rad + 2.5f), cx + c * (rad + 5f), cy + s * (rad + 5f));
                        }
                    }
                }
                else
                {
                    using (GraphicsPath p = new GraphicsPath())
                    {
                        // Trăng khuyết: cung ngoài nối cung trong
                        float R = rad + 2.5f;
                        p.AddArc(cx - R, cy - R, 2 * R, 2 * R, 40, 280);
                        p.AddArc(cx - R + R * 0.62f, cy - R * 0.72f, 1.44f * R, 1.44f * R, 297, -234);
                        p.CloseFigure();
                        using (SolidBrush b = new SolidBrush(Moon)) g.FillPath(b, p);
                    }
                }
            }
            if (cloudy)
            {
                Color c = code == 2 ? (dark ? Color.FromArgb(200, 205, 212) : Color.FromArgb(172, 182, 194))
                                    : (dark ? Color.FromArgb(165, 172, 182) : Color.FromArgb(140, 150, 163));
                float y = wet || code == 45 || code == 48 ? -4 : 2;
                using (SolidBrush b = new SolidBrush(c))
                {
                    g.FillEllipse(b, 4, 13 + y, 11, 11);
                    g.FillEllipse(b, 9, 7 + y, 14, 14);
                    g.FillEllipse(b, 18, 12 + y, 11, 12);
                    g.FillRectangle(b, 9.5f, 16 + y, 14, 8);
                }
                if (code == 45 || code == 48)
                    using (Pen p = new Pen(c, 2f)) { g.DrawLine(p, 6, 23.5f, 26, 23.5f); g.DrawLine(p, 9, 27.5f, 23, 27.5f); }
                else if (code >= 95)
                    using (SolidBrush b = new SolidBrush(Sun))
                        g.FillPolygon(b, new PointF[] { new PointF(17, 18), new PointF(11, 26), new PointF(15.5f, 26), new PointF(13.5f, 32), new PointF(21, 23.5f), new PointF(16.5f, 23.5f), new PointF(19, 18) });
                else if ((code >= 71 && code <= 77) || code == 85 || code == 86)
                    using (SolidBrush b = new SolidBrush(Rain))
                        for (int i = 0; i < 3; i++) g.FillEllipse(b, 8 + i * 6, 23 + (i % 2) * 3, 3, 3);
                else if (wet)
                    using (Pen p = new Pen(Rain, 2.2f))
                    {
                        p.StartCap = p.EndCap = LineCap.Round;
                        bool heavy = code == 65 || code == 82 || code == 63 || code == 81;
                        for (int i = 0; i < 3; i++)
                        {
                            float x = 11 + i * 6;
                            g.DrawLine(p, x, 23, x - (heavy ? 2.5f : 1.2f), heavy ? 29.5f : 26);
                        }
                    }
            }
            g.Restore(st);
        }
    }
}
