// Sự kiện riêng của người dùng theo âm hoặc dương lịch: lặp lại hằng năm (ngày giỗ, sinh nhật...) hoặc chỉ một lần.
// Lưu ở %APPDATA%\VN_LichAm\su_kien.txt, mỗi dòng: AM|ngày|tháng|nhắc trước|tên  (hoặc DUONG|...)
// Sự kiện một lần có thêm năm ở đầu: NAM2027|AM|ngày|tháng|nhắc trước|tên. Bản 1.6 trở về trước bỏ qua dòng này.
// Bật đồng bộ thì file chính là LichAm_su_kien.txt ở ngay ngoài cùng OneDrive, file ở %APPDATA% là bản dự phòng.
// Không dùng thư mục riêng: máy nào chỉ chọn đồng bộ một số thư mục thì OneDrive không tự đưa thư mục mới về máy đó.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace LichAm
{
    public class UserEvent
    {
        public bool IsLunar = true;
        public int Day = 1, Month = 1, Remind = 3;
        public int Year;   // 0: lặp hằng năm; khác 0: chỉ một lần vào năm này (sự kiện âm lịch thì là năm âm)
        public string Name = "";
        public static readonly DateTime Never = DateTime.MaxValue.Date;

        public string DateText
        {
            get { return Day + "/" + Month + (Year > 0 ? "/" + Year : "") + (IsLunar ? " âm lịch" : " dương lịch"); }
        }

        public string ToLine()
        {
            return (Year > 0 ? "NAM" + Year + "|" : "") + (IsLunar ? "AM" : "DUONG") + "|" + Day + "|" + Month + "|" + Remind + "|" + Name.Replace("\r", " ").Replace("\n", " ");
        }

        /// Đọc một dòng trong file, sai định dạng thì trả về null.
        public static UserEvent FromLine(string line)
        {
            UserEvent e = new UserEvent();
            Match m = Regex.Match(line, @"^\s*NAM(\d{4})\|");
            if (m.Success) { e.Year = int.Parse(m.Groups[1].Value); line = line.Substring(m.Length); }
            string[] p = line.Split(new char[] { '|' }, 5);
            if (p.Length < 5) return null;
            e.IsLunar = p[0].Trim().ToUpperInvariant() != "DUONG";
            if (!int.TryParse(p[1], out e.Day) || !int.TryParse(p[2], out e.Month) || !int.TryParse(p[3], out e.Remind)) return null;
            if (e.Month < 1 || e.Month > 12 || e.Day < 1 || e.Day > (e.IsLunar ? 30 : 31)) return null;
            e.Name = p[4].Trim();
            return e;
        }

        /// Đọc ngày gõ tay: 15/8, 15-8, 15.8, 15 8, có thể thêm năm 2027 hoặc 27. Không ghi năm thì y = 0.
        public static bool ParseDate(string s, out int d, out int m, out int y)
        {
            d = m = y = 0;
            Match k = Regex.Match(s, @"^\s*(\d{1,2})\s*[/\-. ]\s*(\d{1,2})(?:\s*[/\-. ]\s*(\d{4}|\d{2}))?\s*$");
            if (!k.Success) return false;
            d = int.Parse(k.Groups[1].Value);
            m = int.Parse(k.Groups[2].Value);
            if (k.Groups[3].Success) { y = int.Parse(k.Groups[3].Value); if (y < 100) y += 2000; }
            return d >= 1 && d <= 31 && m >= 1 && m <= 12 && (y == 0 || (y >= 1900 && y <= 2199));
        }

        public bool OccursOn(DateTime d, LunarDate l)
        {
            if (Year > 0 && Year != (IsLunar ? l.Year : d.Year)) return false;
            if (IsLunar)
            {
                if (l.Leap || l.Month != Month) return false;   // giỗ rơi vào tháng nhuận thì làm ở tháng thường
                if (l.Day == Day) return true;
                // Ngày 30 mà tháng năm đó thiếu thì làm vào ngày 29.
                return Day == 30 && l.Day == 29 && Lunar.MonthLength(l.Month, l.Year, false) == 29;
            }
            if (d.Month != Month) return false;
            if (d.Day == Day) return true;
            return Month == 2 && Day == 29 && d.Day == 28 && !DateTime.IsLeapYear(d.Year);
        }

        // Ngày dương gần nhất (kể cả hôm nay) mà sự kiện diễn ra. Sự kiện một lần đã qua thì trả về Never.
        public DateTime Next(DateTime from)
        {
            from = from.Date;
            if (Year > 0)
            {
                DateTime once = IsLunar ? Lunar.ToSolar(Math.Min(Day, Lunar.MonthLength(Month, Year, false)), Month, Year, false)
                                        : new DateTime(Year, Month, Math.Min(Day, DateTime.DaysInMonth(Year, Month)));
                return once >= from ? once : Never;
            }
            if (IsLunar)
            {
                int ly = Lunar.FromSolar(from).Year;
                for (int y = ly - 1; y <= ly + 2; y++)
                {
                    int len = Lunar.MonthLength(Month, y, false);
                    DateTime d = Lunar.ToSolar(Math.Min(Day, len), Month, y, false);
                    if (d >= from) return d;
                }
                return from.AddYears(1);
            }
            for (int y = from.Year; y <= from.Year + 1; y++)
            {
                int dd = Math.Min(Day, DateTime.DaysInMonth(y, Month));
                DateTime d = new DateTime(y, Month, dd);
                if (d >= from) return d;
            }
            return from.AddYears(1);
        }
    }

    public static class EventStore
    {
        static List<UserEvent> items;
        static DateTime stamp;          // giờ ghi của file lúc đọc hoặc ghi gần nhất
        static string syncDir;          // thư mục OneDrive, null: không đồng bộ
        static bool dirty;              // có sửa đổi chưa ghi được sang OneDrive
        public static event EventHandler Changed;
        const string FileName = "su_kien.txt";
        const string SharedName = "LichAm_su_kien";   // file chung ngoài cùng OneDrive, chưa kể đuôi .txt
        const string OldFolder = "VN_LichAm";         // bản 1.7.0 đến 1.7.3 để file chung trong thư mục này

        public static string LocalPath
        {
            get { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VN_LichAm"), FileName); }
        }

        public static string FilePath { get { return syncDir != null ? SharedPath(syncDir) : LocalPath; } }

        static string SharedPath(string dir) { return Path.Combine(dir, (IsOldDir(dir) ? "su_kien" : SharedName) + ".txt"); }

        /// Thư mục đồng bộ kiểu cũ (OneDrive\VN_LichAm).
        public static bool IsOldDir(string dir)
        {
            return string.Equals(Path.GetFileName(dir.TrimEnd('\\')), OldFolder, StringComparison.OrdinalIgnoreCase);
        }

        /// Chuyển danh sách từ thư mục kiểu cũ ra file ngoài cùng OneDrive, trả về thư mục đồng bộ mới.
        /// Thư mục cũ để nguyên cho máy chưa cập nhật. Lỗi giữa chừng thì ném lỗi, lần sau gọi lại.
        public static string MoveFromOldDir(string oldDir)
        {
            string root = Path.GetDirectoryName(oldDir.TrimEnd('\\'));
            if (Directory.Exists(oldDir))
            {
                string f = SharedPath(oldDir);
                if (File.Exists(f)) Read(f);   // OneDrive đang giữ file thì dừng ở đây, không chuyển bằng danh sách cũ trên máy
                SetSync(oldDir, false);
                Refresh();
            }
            SetSync(root, true);
            return root;
        }

        public static List<UserEvent> All
        {
            get { if (items == null) Load(); return items; }
        }

        static List<UserEvent> Read(string path)
        {
            List<UserEvent> r = new List<UserEvent>();
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                UserEvent e = UserEvent.FromLine(line);
                if (e != null) r.Add(e);
            }
            return r;
        }

        // Thêm vào a các sự kiện của b mà a chưa có.
        static bool Merge(List<UserEvent> a, List<UserEvent> b)
        {
            bool added = false;
            foreach (UserEvent e in b)
                if (!a.Exists(delegate(UserEvent x) { return x.ToLine() == e.ToLine(); })) { a.Add(e); added = true; }
            return added;
        }

        public static bool Syncing { get { return syncDir != null; } }

        public static void Load()
        {
            items = new List<UserEvent>();
            if (syncDir == null) { TryRead(LocalPath, items); return; }
            List<UserEvent> local = new List<UserEvent>();
            bool hasLocal = TryRead(LocalPath, local);
            DateTime t = File.GetLastWriteTimeUtc(FilePath);
            if (!TryRead(FilePath, items))
            {
                // File chung chưa có hoặc chưa đọc được: tạm dùng bản dự phòng, Refresh sẽ gộp lại sau
                items = local;
                dirty = hasLocal;
                return;
            }
            stamp = t;
            // Lần trước sửa mà chưa ghi được sang OneDrive thì bản dự phòng mới hơn: gộp phần đó vào
            if (hasLocal && File.GetLastWriteTimeUtc(LocalPath) > t.AddSeconds(3) && Merge(items, local)) dirty = true;
        }

        static bool TryRead(string path, List<UserEvent> into)
        {
            try
            {
                if (!File.Exists(path)) return false;
                into.AddRange(Read(path));
                return true;
            }
            catch { return false; }
        }

        /// Bật đồng bộ (dir là thư mục OneDrive) hoặc tắt (null). merge: gộp danh sách đang có của máy này vào danh sách chung.
        public static void SetSync(string dir, bool merge)
        {
            // Thư mục OneDrive không còn (đã thoát tài khoản, đổi chỗ) thì báo lỗi, không tự tạo thư mục giả
            if (dir != null && !Directory.Exists(dir)) throw new DirectoryNotFoundException("Không thấy thư mục " + dir);
            List<UserEvent> list = new List<UserEvent>();
            if (merge)
            {
                List<UserEvent> old = All;
                if (dir != null)
                {
                    string f = SharedPath(dir);
                    if (File.Exists(f)) list = Read(f);   // đọc lỗi thì dừng ở đây, không ghi đè lên danh sách của máy kia
                }
                Merge(list, old);
            }
            syncDir = dir;
            dirty = false;
            stamp = DateTime.MinValue;
            if (merge)
            {
                items = list;
                if (dir != null && File.Exists(FilePath)) stamp = File.GetLastWriteTimeUtc(FilePath);
                Save();
            }
            else
            {
                Load();
                if (Changed != null) Changed(null, EventArgs.Empty);
            }
        }

        /// Máy khác vừa sửa danh sách qua OneDrive thì đọc lại; lần ghi trước bị lỗi thì ghi lại. Gọi định kỳ và trước mỗi lần sửa.
        public static void Refresh()
        {
            if (syncDir == null || items == null) return;
            bool changed = false;
            try
            {
                if (File.Exists(FilePath) && File.GetLastWriteTimeUtc(FilePath) != stamp)
                {
                    DateTime t = File.GetLastWriteTimeUtc(FilePath);
                    List<UserEvent> moi = Read(FilePath);
                    if (dirty) Merge(moi, items);   // máy này còn phần chưa ghi được
                    items = moi;
                    stamp = t;
                    changed = true;
                    if (!dirty) try { File.Copy(FilePath, LocalPath, true); } catch { }
                }
                // Hai máy cùng sửa một lúc: OneDrive để riêng một file "LichAm_su_kien-TÊNMÁY.txt". Gộp vào rồi bỏ file đó.
                foreach (string f in Directory.GetFiles(syncDir, Path.GetFileNameWithoutExtension(FilePath) + "-*.txt"))
                {
                    if (Merge(items, Read(f))) changed = true;
                    Write();
                    if (!dirty) File.Delete(f);
                }
                if (dirty) Write();
            }
            catch { }
            if (changed && Changed != null) Changed(null, EventArgs.Empty);
        }

        // Ghi bản dự phòng trên máy trước, rồi ghi sang OneDrive. OneDrive đang giữ file thì để dirty, Refresh ghi lại sau.
        static void Write()
        {
            List<string> lines = new List<string>();
            foreach (UserEvent e in items) lines.Add(e.ToLine());
            Directory.CreateDirectory(Path.GetDirectoryName(LocalPath));
            File.WriteAllLines(LocalPath, lines.ToArray(), new UTF8Encoding(true));
            if (syncDir == null) return;
            dirty = true;
            try
            {
                // File chung có nội dung máy này chưa đọc được: không ghi đè
                if (File.Exists(FilePath) && File.GetLastWriteTimeUtc(FilePath) != stamp) return;
                File.WriteAllLines(FilePath, lines.ToArray(), new UTF8Encoding(true));
                stamp = File.GetLastWriteTimeUtc(FilePath);
                dirty = false;
            }
            catch { }
        }

        static void Save()
        {
            Write();
            if (Changed != null) Changed(null, EventArgs.Empty);
        }

        /// Thay old bằng moi. old null: thêm mới; moi null: xoá.
        public static void Replace(UserEvent old, UserEvent moi)
        {
            if (items == null) Load();
            Refresh();
            List<UserEvent> list = items;
            int i = old == null ? -1 : list.FindIndex(delegate(UserEvent x) { return x.ToLine() == old.ToLine(); });
            if (i >= 0) { if (moi != null) list[i] = moi; else list.RemoveAt(i); }
            else if (moi != null) list.Add(moi);
            Save();
        }

        public static List<UserEvent> On(DateTime d, LunarDate l)
        {
            List<UserEvent> r = new List<UserEvent>();
            foreach (UserEvent e in All) if (e.OccursOn(d, l)) r.Add(e);
            return r;
        }

        /// Tạo nội dung file lịch .ics để nhập vào Google Calendar, Outlook, lịch điện thoại.
        /// Sự kiện dương lịch dùng lặp hằng năm; sự kiện âm lịch không có luật lặp trong .ics nên ghi sẵn từng năm.
        public static string ToIcs(List<UserEvent> events, DateTime from, int years)
        {
            StringBuilder sb = new StringBuilder();
            Line(sb, "BEGIN:VCALENDAR");
            Line(sb, "VERSION:2.0");
            Line(sb, "PRODID:-//VN_LichAm//Lich am Viet Nam//VI");
            Line(sb, "CALSCALE:GREGORIAN");
            Line(sb, "X-WR-CALNAME:Lịch âm - sự kiện của tôi");
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
            int k = 0;
            foreach (UserEvent e in events)
            {
                k++;
                bool yearly = e.Year == 0 && !e.IsLunar && !(e.Month == 2 && e.Day == 29);
                DateTime start = from.Date;
                DateTime end = from.Date.AddYears(years);
                while (true)
                {
                    DateTime d = e.Next(start);
                    if (d >= end) break;
                    Line(sb, "BEGIN:VEVENT");
                    Line(sb, "UID:licham-" + k + "-" + d.ToString("yyyyMMdd") + "@vn-licham");
                    Line(sb, "DTSTAMP:" + stamp);
                    Line(sb, "DTSTART;VALUE=DATE:" + d.ToString("yyyyMMdd"));
                    Line(sb, "DTEND;VALUE=DATE:" + d.AddDays(1).ToString("yyyyMMdd"));
                    Line(sb, "SUMMARY:" + Esc(e.Name + (e.IsLunar ? " (" + e.Day + "/" + e.Month + " âm lịch)" : "")));
                    if (yearly) Line(sb, "RRULE:FREQ=YEARLY");
                    Line(sb, "TRANSP:TRANSPARENT");
                    Line(sb, "BEGIN:VALARM");
                    Line(sb, "ACTION:DISPLAY");
                    Line(sb, "DESCRIPTION:" + Esc(e.Name));
                    Line(sb, e.Remind > 0 ? "TRIGGER:-P" + e.Remind + "D" : "TRIGGER:PT8H");
                    Line(sb, "END:VALARM");
                    Line(sb, "END:VEVENT");
                    if (yearly) break;
                    start = d.AddDays(1);
                }
            }
            Line(sb, "END:VCALENDAR");
            return sb.ToString();
        }

        static string Esc(string s)
        {
            return s.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r", "").Replace("\n", "\\n");
        }

        // Dòng .ics dài quá 75 byte thì gập xuống dòng mới bắt đầu bằng dấu cách, không cắt giữa một chữ.
        static void Line(StringBuilder sb, string s)
        {
            int bytes = 0;
            for (int i = 0; i < s.Length; i++)
            {
                int n = Encoding.UTF8.GetByteCount(s.Substring(i, char.IsHighSurrogate(s[i]) && i + 1 < s.Length ? 2 : 1));
                if (bytes + n > 75) { sb.Append("\r\n "); bytes = 1; }
                sb.Append(s[i]);
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length) { sb.Append(s[++i]); }
                bytes += n;
            }
            sb.Append("\r\n");
        }

        // Các sự kiện cần nhắc vào ngày today: đang trong khoảng "nhắc trước" hoặc đúng ngày.
        public static List<KeyValuePair<UserEvent, DateTime>> Upcoming(DateTime today)
        {
            List<KeyValuePair<UserEvent, DateTime>> r = new List<KeyValuePair<UserEvent, DateTime>>();
            foreach (UserEvent e in All)
            {
                DateTime n = e.Next(today);
                if ((n - today.Date).Days <= e.Remind) r.Add(new KeyValuePair<UserEvent, DateTime>(e, n));
            }
            r.Sort(delegate(KeyValuePair<UserEvent, DateTime> a, KeyValuePair<UserEvent, DateTime> b) { return a.Value.CompareTo(b.Value); });
            return r;
        }
    }
}
