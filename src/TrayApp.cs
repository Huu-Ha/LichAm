// Điểm vào chương trình: icon khay hiện ngày âm, menu, cấu hình, chạy cùng Windows.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LichAm
{
    static class Settings
    {
        const string Key = @"Software\VN_LichAm";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "VN_LichAm";

        public static int Get(string name, int def)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key))
                {
                    if (k != null) { object v = k.GetValue(name); if (v is int) return (int)v; }
                }
            }
            catch { }
            return def;
        }

        public static void Set(string name, int value)
        {
            try { using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue(name, value, RegistryValueKind.DWord); }
            catch { }
        }

        public static string GetText(string name)
        {
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key)) return k == null ? "" : k.GetValue(name) as string ?? ""; }
            catch { return ""; }
        }

        public static void SetText(string name, string value)
        {
            try { using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue(name, value, RegistryValueKind.String); }
            catch { }
        }

        /// Thư mục OneDrive của máy này, null nếu chưa cài hoặc chưa đăng nhập.
        public static string OneDriveDir
        {
            get
            {
                foreach (string v in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
                {
                    string d = Environment.GetEnvironmentVariable(v);
                    if (!string.IsNullOrEmpty(d) && System.IO.Directory.Exists(d)) return d;
                }
                return null;
            }
        }

        public static bool AutoStart
        {
            get
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                        return k != null && k.GetValue(RunName) != null;
                }
                catch { return false; }
            }
            set
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\" --auto");
                    else k.DeleteValue(RunName, false);
                }
            }
        }

        // Windows 11 giấu icon khay mới vào nhóm ẩn: đưa icon của chính chương trình ra taskbar. Chỉ làm khi mục icon
        // chưa có lựa chọn nào (Windows có lúc tạo lại mục này); người dùng đã tự ẩn hoặc hiện thì để nguyên.
        public static bool PromoteTrayIcon()
        {
            try
            {
                using (RegistryKey root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings"))
                {
                    if (root == null) return false;
                    foreach (string sub in root.GetSubKeyNames())
                    {
                        using (RegistryKey k = root.OpenSubKey(sub, true))
                        {
                            if (k == null) continue;
                            string path = k.GetValue("ExecutablePath") as string;
                            if (path != null && string.Equals(path, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                            {
                                if (k.GetValue("IsPromoted") != null) return false;
                                k.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                                return true;
                            }
                        }
                    }
                }
            }
            catch { }
            return false;
        }
    }

    // Cửa sổ ẩn chỉ để nhận phím tắt toàn máy.
    class HotkeyWindow : NativeWindow, IDisposable
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        const uint MOD_ALT = 1, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;
        public const string Name = "Win+Alt+L";
        public event Action Pressed;

        public HotkeyWindow()
        {
            CreateParams cp = new CreateParams();
            cp.Parent = (IntPtr)(-3);   // HWND_MESSAGE: cửa sổ chỉ nhận tin nhắn, không hiện ra
            CreateHandle(cp);
        }

        /// Bật hoặc tắt phím tắt. Trả về false nếu phím đang bị chương trình khác giữ.
        public bool Set(bool on)
        {
            UnregisterHotKey(Handle, 1);
            return !on || RegisterHotKey(Handle, 1, MOD_WIN | MOD_ALT | MOD_NOREPEAT, (uint)Keys.L);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312 && Pressed != null) Pressed();   // WM_HOTKEY
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            UnregisterHotKey(Handle, 1);
            DestroyHandle();
        }
    }

    class TrayApp : ApplicationContext
    {
        static readonly string[] ThuDai = { "Chủ Nhật", "Thứ Hai", "Thứ Ba", "Thứ Tư", "Thứ Năm", "Thứ Sáu", "Thứ Bảy" };

        readonly NotifyIcon tray;
        readonly CalendarForm cal;
        ConvertForm conv;
        readonly ClockHook hook;
        readonly WidgetForm widget;
        readonly System.Windows.Forms.Timer timer;
        readonly ToolStripMenuItem miReplace, miAuto, miUpdate, miDoUpdate, miHotkey, miMoon, miSync, miWidget;
        readonly HotkeyWindow hotkey = new HotkeyWindow();
        readonly ToolStripSeparator sepDoUpdate;
        readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer();
        UpdateInfo pendingUpdate;
        bool balloonIsUpdate;
        DateTime iconDate = DateTime.MinValue;
        Icon curIcon;
        int promoteTries;

        public TrayApp(EventWaitHandle showSignal, bool showNow)
        {
            KeepSync();
            Weather.SetPlace(Settings.GetText("Place"));
            cal = new CalendarForm();
            IntPtr force = cal.Handle;   // tạo handle để BeginInvoke từ luồng khác
            cal.ConvertRequested += delegate { OpenConverter(cal.Selected); };
            cal.EventsRequested += delegate { OpenEvents(); };
            cal.AddEventRequested += delegate(DateTime? d) { AddEvent(d); };
            cal.PlaceRequested += delegate { ChoosePlace(); };
            cal.UpdateRequested += delegate { AskUpdate(); };

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = new Font("Segoe UI", 9.5f);
            // Có bản mới thì đầu menu hiện dòng cập nhật, ở lại đến khi cập nhật xong
            miDoUpdate = new ToolStripMenuItem("Cập nhật");
            miDoUpdate.Font = new Font("Segoe UI Semibold", 9.5f);
            miDoUpdate.ForeColor = Color.FromArgb(0, 103, 192);
            miDoUpdate.Visible = false;
            miDoUpdate.Click += delegate { AskUpdate(); };
            menu.Items.Add(miDoUpdate);
            sepDoUpdate = new ToolStripSeparator();
            sepDoUpdate.Visible = false;
            menu.Items.Add(sepDoUpdate);
            menu.Items.Add("Mở lịch", null, delegate { if (!DialogOpen()) cal.ShowNear(Rectangle.Empty); }).Font = new Font("Segoe UI Semibold", 9.5f);
            menu.Items.Add("Đổi ngày âm ↔ dương...", null, delegate { OpenConverter(DateTime.Today); });
            menu.Items.Add("Thêm sự kiện...", null, delegate { AddEvent(null); });
            menu.Items.Add("Sự kiện của tôi...", null, delegate { OpenEvents(); });
            menu.Items.Add(new ToolStripSeparator());
            // Widget lịch trên màn hình nền: kéo đi đâu cũng được, chuột phải vào widget để chỉnh cỡ, nền, nội dung.
            widget = new WidgetForm();
            widget.Clicked += delegate { Toggle(Rectangle.Empty, false); };
            miWidget = new ToolStripMenuItem("Widget lịch trên màn hình");
            miWidget.Checked = widget.Bat;
            miWidget.Click += delegate { widget.DatBat(!widget.Visible); };
            widget.VisibleChanged += delegate { miWidget.Checked = widget.Visible; };
            menu.Items.Add(miWidget);
            miReplace = new ToolStripMenuItem("Thay lịch Windows khi bấm đồng hồ");
            miReplace.Checked = Settings.Get("ReplaceFlyout", 1) == 1;
            miReplace.Click += delegate
            {
                miReplace.Checked = !miReplace.Checked;
                Settings.Set("ReplaceFlyout", miReplace.Checked ? 1 : 0);
                hook.Enabled = miReplace.Checked;
            };
            menu.Items.Add(miReplace);
            miHotkey = new ToolStripMenuItem("Mở lịch bằng phím " + HotkeyWindow.Name);
            miHotkey.Checked = Settings.Get("Hotkey", 1) == 1;
            miHotkey.Click += delegate
            {
                miHotkey.Checked = !miHotkey.Checked;
                Settings.Set("Hotkey", miHotkey.Checked ? 1 : 0);
                if (!hotkey.Set(miHotkey.Checked))
                    MessageBox.Show("Phím " + HotkeyWindow.Name + " đang bị chương trình khác dùng, Lịch âm chưa nhận được phím này.", "Lịch âm", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            menu.Items.Add(miHotkey);
            miMoon = new ToolStripMenuItem("Nhắc trước mùng 1 và rằm");
            miMoon.Checked = Settings.Get("RemindMoon", 1) == 1;
            miMoon.Click += delegate
            {
                miMoon.Checked = !miMoon.Checked;
                Settings.Set("RemindMoon", miMoon.Checked ? 1 : 0);
            };
            menu.Items.Add(miMoon);
            miSync = new ToolStripMenuItem("Đồng bộ sự kiện qua OneDrive");
            miSync.Checked = Settings.GetText("SyncDir").Length > 0;
            miSync.Click += delegate { ToggleSync(); };
            menu.Items.Add(miSync);
            menu.Items.Add("Nơi xem thời tiết...", null, delegate { ChoosePlace(); });
            menu.Items.Add("Cài đặt giờ Windows", null, delegate { try { System.Diagnostics.Process.Start("ms-settings:dateandtime"); } catch { } });
            miAuto = new ToolStripMenuItem("Chạy cùng Windows");
            miAuto.Checked = Settings.AutoStart;
            miAuto.Click += delegate
            {
                try { Settings.AutoStart = !miAuto.Checked; miAuto.Checked = Settings.AutoStart; }
                catch (Exception ex) { MessageBox.Show("Không ghi được cấu hình khởi động: " + ex.Message, "Lịch âm", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            menu.Items.Add(miAuto);
            miUpdate = new ToolStripMenuItem("Tự báo bản mới");
            miUpdate.Checked = Settings.Get("AutoUpdate", 1) == 1;
            miUpdate.Click += delegate
            {
                miUpdate.Checked = !miUpdate.Checked;
                Settings.Set("AutoUpdate", miUpdate.Checked ? 1 : 0);
            };
            menu.Items.Add(miUpdate);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Kiểm tra bản mới", null, delegate { CheckUpdate(true); });
            menu.Items.Add("Giới thiệu", null, delegate { About(); });
            menu.Items.Add("Thoát", null, delegate { Quit(); });

            tray = new NotifyIcon();
            tray.ContextMenuStrip = menu;
            // Icon nằm trên thanh của chương trình khác (thanh thay taskbar) thì đặt lịch ngay trên thanh đó.
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Toggle(ClockHook.BarRectAt(Cursor.Position), false); };
            UpdateIcon(true);
            tray.Visible = true;

            hook = new ClockHook();
            hook.Enabled = miReplace.Checked;
            hook.PopupBounds = delegate { return cal.ShownBounds; };
            hook.ClockClicked += delegate(Rectangle r) { cal.BeginInvoke((Action)delegate { Toggle(r, true); }); };
            hook.OutsideClick += delegate { cal.BeginInvoke((Action)delegate { if (!cal.MenuOpen) cal.HidePopup(); }); };
            EventStore.Changed += delegate { Settings.Set("LastNotify", 0); notified = 0; cal.BeginInvoke((Action)CheckReminders); };
            tray.BalloonTipClicked += delegate
            {
                if (balloonIsUpdate) AskUpdate();
                else if (balloonDate.HasValue) cal.ShowDate(balloonDate.Value);
            };
            hook.Start();
            hotkey.Pressed += delegate { Toggle(hook.MainClock, true); };
            if (!hotkey.Set(miHotkey.Checked)) Log.W("Hotkey: khong dang ky duoc " + HotkeyWindow.Name);

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 20000;
            timer.Tick += delegate { UpdateIcon(false); TryPromote(); KeepSync(); TellTaskbarHidden(); if (DateTime.Now.Hour >= 7) CheckReminders(); };
            timer.Start();
            System.Windows.Forms.Timer first = new System.Windows.Forms.Timer();
            first.Interval = 3000;
            first.Tick += delegate { first.Stop(); first.Dispose(); TryPromote(); CheckReminders(); TellTaskbarHidden(); };
            first.Start();
            // Hỏi GitHub bản mới: lần đầu sau 1 phút (mạng đã sẵn sàng), sau đó mỗi ngày một lần
            updateTimer.Interval = 60000;
            updateTimer.Tick += delegate { updateTimer.Interval = 24 * 3600 * 1000; CheckUpdate(false); };
            updateTimer.Start();
            SystemEvents.UserPreferenceChanged += delegate { cal.BeginInvoke((Action)delegate { UpdateIcon(true); widget.VeLai(); }); };
            SystemEvents.DisplaySettingsChanged += delegate { hook.Rescan(); cal.BeginInvoke((Action)widget.GiuTrongManHinh); };
            if (widget.Bat) widget.Hien();

            Thread t = new Thread(delegate()
            {
                while (true)
                {
                    showSignal.WaitOne();
                    try { cal.BeginInvoke((Action)delegate { if (!DialogOpen()) cal.ShowNear(Rectangle.Empty); }); } catch { return; }
                }
            });
            t.IsBackground = true;
            t.Start();

            if (showNow) cal.BeginInvoke((Action)delegate { cal.ShowNear(Rectangle.Empty); });
        }

        // Đang mở hộp thêm sự kiện, chọn nơi... thì đưa hộp đó lên thay vì mở thêm: lúc này các cửa sổ khác của
        // chương trình bị khoá, lịch có hiện ra cũng không bấm được.
        static bool DialogOpen()
        {
            foreach (Form f in Application.OpenForms)
                if (f.Modal && f.Visible) { f.Activate(); Native.ForceForeground(f.Handle); return true; }
            return false;
        }

        void AddEvent(DateTime? on)
        {
            cal.HidePopup();
            if (!DialogOpen()) EventsForm.Add(on);
        }

        // OneDrive chưa sẵn sàng lúc mở máy thì thử lại sau.
        void KeepSync()
        {
            string dir = Settings.GetText("SyncDir");
            try
            {
                if (dir.Length > 0 && EventStore.IsOldDir(dir)) Settings.SetText("SyncDir", EventStore.MoveFromOldDir(dir));
                else if (dir.Length > 0 && !EventStore.Syncing) EventStore.SetSync(dir, false);
            }
            catch { }
            EventStore.Refresh();
        }

        void ChoosePlace()
        {
            if (DialogOpen()) return;
            cal.HidePopup();
            using (PlaceDialog d = new PlaceDialog())
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                Settings.SetText("Place", d.Place);
                Weather.SetPlace(d.Place);
            }
            cal.ShowNear(Rectangle.Empty);
        }

        void ToggleSync()
        {
            if (DialogOpen()) return;
            try
            {
                if (miSync.Checked) { EventStore.SetSync(null, true); Settings.SetText("SyncDir", ""); miSync.Checked = false; return; }
                string od = Settings.OneDriveDir;
                if (od == null)
                {
                    MessageBox.Show("Chưa thấy thư mục OneDrive trên máy này. Đăng nhập OneDrive rồi bật lại.", "Lịch âm", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                EventStore.SetSync(od, true);
                Settings.SetText("SyncDir", od);
                miSync.Checked = true;
                MessageBox.Show("Đã bật đồng bộ. Danh sách sự kiện nằm ở file:\n" + EventStore.FilePath + "\n\nSang máy kia, đăng nhập cùng tài khoản OneDrive rồi bật mục này một lần. " +
                    "Sự kiện của hai máy được gộp lại, từ đó sửa ở máy nào máy kia cũng có.", "Lịch âm", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { MessageBox.Show("Không đồng bộ được: " + ex.Message, "Lịch âm", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        int notified;
        DateTime? balloonDate;
        EventsForm eventsForm;

        void OpenEvents()
        {
            if (DialogOpen()) return;
            cal.HidePopup();
            if (eventsForm == null || eventsForm.IsDisposed) eventsForm = new EventsForm();
            eventsForm.Open();
        }

        // Mỗi ngày nhắc một lần các sự kiện sắp tới (trong khoảng "nhắc trước").
        void CheckReminders()
        {
            DateTime today = DateTime.Today;
            int key = today.Year * 10000 + today.Month * 100 + today.Day;
            if (notified == key || Settings.Get("LastNotify", 0) == key) return;
            notified = key;   // không ghi được cấu hình thì vẫn chỉ nhắc một lần
            System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<UserEvent, DateTime>> up = EventStore.Upcoming(today);
            Settings.Set("LastNotify", key);
            DateTime moonDate = today;
            string moon = miMoon.Checked ? MoonLine(today, out moonDate) : null;
            if (up.Count == 0 && moon == null) return;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            if (moon != null) sb.Append(moon + "\n");
            foreach (System.Collections.Generic.KeyValuePair<UserEvent, DateTime> p in up)
            {
                int n = (p.Value - today).Days;
                string when = n == 0 ? "Hôm nay" : n == 1 ? "Ngày mai" : "Còn " + n + " ngày (" + p.Value.ToString("dd/MM") + ")";
                sb.Append(when + ": " + p.Key.Name + (p.Key.IsLunar ? " – " + p.Key.Day + "/" + p.Key.Month + " âm lịch" : "") + "\n");
            }
            string text = sb.ToString().TrimEnd();
            if (text.Length > 250) text = text.Substring(0, 247) + "...";
            balloonDate = up.Count > 0 ? up[0].Value : moonDate;
            balloonIsUpdate = false;
            string title = up.Count == 0 ? "Nhắc ngày rằm, mùng 1" : up.Count == 1 ? "Nhắc sự kiện" : "Nhắc " + up.Count + " sự kiện";
            tray.ShowBalloonTip(15000, title, text, ToolTipIcon.Info);
        }

        // "Hôm nay"/"Ngày mai" là mùng 1 hoặc rằm thì trả về dòng nhắc, không thì null.
        internal static string MoonLine(DateTime today, out DateTime when)
        {
            for (int n = 0; n <= 1; n++)
            {
                DateTime d = today.AddDays(n);
                LunarDate l = Lunar.FromSolar(d);
                if (l.Day != 1 && l.Day != 15) continue;
                when = d;
                string thang = "tháng " + l.Month + (l.Leap ? " nhuận" : "") + " âm lịch";
                string ten = l.Day == 1 ? (l.Month == 1 && !l.Leap ? "mùng 1 Tết" : "mùng 1 " + thang) : "rằm " + thang;
                return (n == 0 ? "Hôm nay là " : "Ngày mai là ") + ten;
            }
            when = today;
            return null;
        }

        // ---------- Cập nhật từ GitHub ----------
        /// manual: người dùng bấm "Kiểm tra bản mới" (báo cả khi đang là bản mới nhất hoặc lỗi mạng).
        void CheckUpdate(bool manual)
        {
            if (!manual && !miUpdate.Checked) return;
            Thread th = new Thread(delegate()
            {
                string err;
                UpdateInfo info = Updater.CheckNewer(out err);
                Log.W("CheckUpdate: " + (info != null ? "co ban " + info.Version : "khong co") + (err != null ? ", loi: " + err : ""));
                try
                {
                    cal.BeginInvoke((Action)delegate
                    {
                        // Lỗi mạng thì giữ nguyên trạng thái cũ, không ẩn nút cập nhật đang hiện
                        if (info != null || err == null) ShowPending(info);
                        if (info != null)
                        {
                            if (manual) AskUpdate();
                            else
                            {
                                balloonIsUpdate = true;
                                tray.ShowBalloonTip(15000, "Có Lịch âm " + Ver(info.Version) + " mới", "Bấm vào đây để cập nhật.", ToolTipIcon.Info);
                            }
                        }
                        else if (manual)
                            MessageBox.Show(err != null ? "Không kiểm tra được: " + err : "Bạn đang dùng bản mới nhất (" + Ver(Updater.Current) + ").",
                                "Lịch âm", MessageBoxButtons.OK, err != null ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                    });
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        // Hiện hoặc ẩn nút cập nhật ở chân lịch và đầu menu chuột phải.
        void ShowPending(UpdateInfo info)
        {
            pendingUpdate = info;
            string v = info != null ? Ver(info.Version) : null;
            cal.SetUpdate(v);
            miDoUpdate.Text = v != null ? "Cập nhật lên bản " + v : "Cập nhật";
            miDoUpdate.Visible = sepDoUpdate.Visible = v != null;
        }

        static string Ver(Version v) { return v.Build > 0 ? v.ToString(3) : v.ToString(2); }

        void AskUpdate()
        {
            if (pendingUpdate == null) return;
            if (MessageBox.Show("Cập nhật Lịch âm từ bản " + Ver(Updater.Current) + " lên bản " + Ver(pendingUpdate.Version) + "?\n\n" +
                    "Lịch âm sẽ tải bản mới từ GitHub rồi tự khởi động lại. Sự kiện và cài đặt của bạn giữ nguyên.",
                    "Lịch âm", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                Updater.DownloadAndSwap(pendingUpdate, true);
                Quit();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Không cập nhật được: " + ex.Message + "\n\nCó thể tải tay ở trang " + Updater.ReleasesPage,
                    "Lịch âm", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void TryPromote()
        {
            if (promoteTries++ >= 6) return;
            if (Settings.PromoteTrayIcon()) { tray.Visible = false; tray.Visible = true; }   // đăng ký lại để Explorer áp dụng
        }

        // Báo một lần khi thanh tác vụ Windows bị chương trình khác thay: bấm đồng hồ của thanh đó không mở được lịch âm.
        void TellTaskbarHidden()
        {
            if (!hook.TaskbarHidden || Settings.Get("BaoThanhThayThe", 0) == 1) return;
            Settings.Set("BaoThanhThayThe", 1);
            balloonDate = null;
            balloonIsUpdate = false;
            tray.ShowBalloonTip(15000, "Lịch âm", "Thanh tác vụ Windows đang được chương trình khác thay. Bấm icon số ngày âm hoặc phím " + HotkeyWindow.Name + " để mở lịch.", ToolTipIcon.Info);
        }

        void Toggle(Rectangle anchor, bool fromClock)
        {
            if (DialogOpen()) return;
            bool really = cal.ReallyShown;
            Log.W("Toggle: clock=" + fromClock + " Visible=" + cal.Visible + " really=" + really + " tuLucDong=" + (DateTime.Now - cal.LastHidden).TotalMilliseconds);
            if (really) { cal.HidePopup(); return; }
            if (cal.Visible) { cal.ShowNear(anchor); return; }   // đang mở nhưng bị che hoặc bị giấu: đưa lên lại, không đóng
            // Bấm icon khay: lịch vừa tự đóng vì chính cú bấm này (mất chọn) thì không mở lại.
            if (!fromClock && (DateTime.Now - cal.LastHidden).TotalMilliseconds < 400) return;
            cal.ShowNear(anchor);
        }

        void OpenConverter(DateTime d)
        {
            if (DialogOpen()) return;
            cal.HidePopup();
            if (conv == null)
            {
                conv = new ConvertForm();
                conv.ShowOnCalendar += delegate(DateTime x) { cal.ShowDate(x); };
            }
            conv.OpenWith(d);
        }

        void UpdateIcon(bool force)
        {
            DateTime today = DateTime.Today;
            if (!force && today == iconDate) return;
            bool dayChanged = today != iconDate;
            iconDate = today;
            LunarDate l = Lunar.FromSolar(today);
            Theme th = Theme.Current();

            Icon old = curIcon;
            curIcon = MakeIcon(l, th);
            tray.Icon = curIcon;
            if (old != null) { Native.DestroyIcon(old.Handle); old.Dispose(); }

            string tip = "Âm lịch: " + l.Day + "/" + l.Month + (l.Leap ? " nhuận" : "") + " " + Lunar.CanChiNam(l.Year) + "\n" + ThuDai[(int)today.DayOfWeek] + ", " + today.ToString("dd/MM/yyyy");
            System.Collections.Generic.List<string> h = Holidays.Get(today, l);
            if (h.Count > 0) tip += "\n" + h[0];
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            tray.Text = tip;
            if (dayChanged && cal.Visible) cal.ShowNear(Rectangle.Empty);
        }

        static Icon MakeIcon(LunarDate l, Theme th)
        {
            Size sz = SystemInformation.SmallIconSize;
            int n = Math.Max(16, sz.Width);
            using (Bitmap bmp = new Bitmap(n, n))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);
                    Color bg = (l.Day == 1 || l.Day == 15) ? Color.FromArgb(200, 60, 40) : th.Accent;
                    Color fg = (l.Day == 1 || l.Day == 15) ? Color.White : th.AccentText;
                    using (GraphicsPath p = Theme.RoundRect(new RectangleF(0, 0, n - 0.5f, n - 0.5f), n * 0.22f))
                    using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, p);
                    string s = l.Day.ToString();
                    float fs = n * (s.Length == 1 ? 0.78f : 0.66f);
                    using (Font f = new Font("Segoe UI Semibold", fs, GraphicsUnit.Pixel))
                    using (SolidBrush b = new SolidBrush(fg))
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        g.DrawString(s, f, b, new RectangleF(-n * 0.1f, 0, n * 1.2f, n + n * 0.06f), sf);
                    }
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        void About()
        {
            MessageBox.Show("Lịch âm Việt Nam cho đồng hồ taskbar Windows 10/11.\n\n" +
                "• Bấm vào đồng hồ hoặc icon khay để mở lịch.\n" +
                "• Icon khay luôn hiện ngày âm hôm nay; mùng 1 và rằm có nền đỏ.\n" +
                "• Bấm \"Thêm sự kiện\" để gõ ngày âm hoặc dương, hoặc bấm đúp vào một ngày trên lịch. Mỗi ngày app nhắc một lần các sự kiện sắp tới.\n" +
                "• Bấm vào dòng thời tiết để xem biểu đồ 24 giờ và dự báo 7 ngày (dữ liệu Open-Meteo).\n" +
                "• Gạch xanh dưới ô ngày: ngày hoàng đạo. Giờ tốt trong ngày hiện ở phần đầu lịch.\n" +
                "• Phím " + HotkeyWindow.Name + " mở hoặc đóng lịch không cần chuột.\n" +
                "• Widget trên màn hình nền: kéo đi đâu cũng được, bấm để mở lịch, chuột phải để chỉnh nền, nội dung; kéo góc dưới phải để đổi khổ (thêm 7 ngày tới, sự kiện, biểu đồ thời tiết); Ctrl + lăn chuột để phóng to, thu nhỏ chữ.\n" +
                "• Trong lịch: lăn chuột hoặc PageUp/PageDown để đổi tháng, phím mũi tên để chọn ngày, Home về hôm nay.\n" +
                "• Sự kiện của tôi > Xuất ra lịch: đưa ngày giỗ, sinh nhật sang Google Calendar trên điện thoại.\n\n" +
                "Thuật toán âm lịch: Hồ Ngọc Đức (múi giờ GMT+7).",
                "Lịch âm " + Application.ProductVersion, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void Quit()
        {
            widget.Dispose();
            hook.Dispose();
            hotkey.Dispose();
            timer.Stop();
            updateTimer.Stop();
            tray.Visible = false;
            tray.Dispose();
            ExitThread();
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (Array.IndexOf(args, "--uninstall") >= 0)
            {
                Application.EnableVisualStyles();
                if (MessageBox.Show("Gỡ Lịch âm Việt Nam khỏi máy này?\n\nDanh sách sự kiện, ngày giỗ vẫn giữ lại.", "Lịch âm",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                Installer.Uninstall();
                MessageBox.Show("Đã gỡ Lịch âm Việt Nam.", "Lịch âm");
                return;
            }
            // Bấm đúp file tải về (ở ngoài thư mục cài): tự cài vào máy rồi chạy bản đã cài.
            if (args.Length == 0 && !Installer.IsRunningInstalled)
            {
                Application.EnableVisualStyles();
                try { Installer.Install(); }
                catch (Exception ex)
                {
                    MessageBox.Show("Không cài được: " + ex.Message, "Lịch âm", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                try { System.Diagnostics.Process.Start(Installer.InstalledExe); } catch { }
                MessageBox.Show("Đã cài Lịch âm Việt Nam. Lịch âm đã chạy và sẽ tự chạy mỗi lần mở máy.\n\n" +
                    "Bấm vào đồng hồ trên thanh tác vụ để mở lịch. Nếu icon số ngày âm nằm trong nhóm ẩn (mũi tên ^ cạnh đồng hồ), kéo nó ra thanh tác vụ.\n\n" +
                    "File vừa tải về không cần nữa, bạn xoá được.", "Lịch âm", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            bool created;
            Mutex mutex = new Mutex(true, @"Local\VN_LichAm_SingleInstance", out created);
            EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\VN_LichAm_Show");
            // --cho: bản mới vừa cập nhật, chờ bản cũ thoát rồi mới chạy
            if (!created && Array.IndexOf(args, "--cho") >= 0)
            {
                try { created = mutex.WaitOne(20000); }
                catch (AbandonedMutexException) { created = true; }
            }
            if (!created) { show.Set(); return; }
            Updater.CleanUp();
            // Vừa tự cập nhật xong: tạo lại lối tắt Start, Desktop và mục gỡ cài đặt (không đổi việc tự chạy khi mở máy).
            if (Array.IndexOf(args, "--cho") >= 0 && Installer.IsRunningInstalled)
                try { Installer.Register(); } catch { }

            bool auto = Array.IndexOf(args, "--auto") >= 0;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new TrayApp(show, !auto));
            try { mutex.ReleaseMutex(); } catch { }   // để bản mới (đang chờ sau khi cập nhật) chạy ngay
            GC.KeepAlive(mutex);
        }
    }
}
