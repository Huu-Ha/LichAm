// Hộp quản lý sự kiện riêng và hộp thêm/sửa một sự kiện.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace LichAm
{
    static class Ui
    {
        public static readonly string[] ThuDai = { "Chủ Nhật", "Thứ Hai", "Thứ Ba", "Thứ Tư", "Thứ Năm", "Thứ Sáu", "Thứ Bảy" };

        public static void Prepare(Form f, Theme th, string title, int w, int h)
        {
            f.Text = title;
            f.FormBorderStyle = FormBorderStyle.FixedSingle;
            f.MaximizeBox = false;
            f.MinimizeBox = false;
            f.AutoScaleDimensions = new SizeF(96f, 96f);
            f.AutoScaleMode = AutoScaleMode.Dpi;
            f.Font = new Font("Segoe UI", 9.5f);
            f.ClientSize = new Size(w, h);
            f.BackColor = th.Back;
            f.ForeColor = th.Text;
            try { f.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        }

        public static Button Button(Control parent, Theme th, string s, int x, int y, int w)
        {
            Button b = new Button();
            b.Text = s;
            b.SetBounds(x, y, w, 30);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = th.Border;
            b.BackColor = th.Panel;
            b.ForeColor = th.Text;
            b.UseVisualStyleBackColor = false;
            parent.Controls.Add(b);
            return b;
        }

        public static Label Label(Control parent, Theme th, string s, int x, int y)
        {
            Label l = new Label();
            l.Text = s;
            l.AutoSize = true;
            l.Location = new Point(x, y);
            l.ForeColor = th.SubText;
            parent.Controls.Add(l);
            return l;
        }

        public static NumericUpDown Num(Control parent, Theme th, int x, int y, int w, int min, int max)
        {
            NumericUpDown n = new NumericUpDown();
            n.Minimum = min; n.Maximum = max; n.Value = min;
            n.SetBounds(x, y, w, 26);
            n.BackColor = th.Panel;
            n.ForeColor = th.Text;
            n.BorderStyle = BorderStyle.FixedSingle;
            n.TextAlign = HorizontalAlignment.Center;
            parent.Controls.Add(n);
            return n;
        }

        public static string KhoangCach(int n)
        {
            if (n == 0) return "hôm nay";
            if (n == 1) return "ngày mai";
            return n > 0 ? "còn " + n + " ngày" : "cách đây " + (-n) + " ngày";
        }
    }

    public class EventEditDialog : Form
    {
        readonly TextBox name, date;
        readonly RadioButton am, duong;
        readonly CheckBox yearly;
        readonly NumericUpDown remind;
        readonly Label preview;
        readonly Button ok;
        readonly Theme th;
        readonly DateTime? picked;   // ngày bấm trên lịch: đổi âm/dương thì đổi luôn số ngày
        string filled;               // chữ do chương trình điền vào ô ngày, khác đi là người dùng đã gõ
        bool yearlyTouched, loading;

        /// e: sự kiện đang sửa, null là thêm mới. on: ngày đã chọn trên lịch, null thì để trống cho gõ.
        public EventEditDialog(UserEvent e, DateTime? on)
        {
            th = Theme.Current();
            picked = on;
            Ui.Prepare(this, th, e == null ? "Thêm sự kiện" : "Sửa sự kiện", 420, 284);
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            loading = true;

            Ui.Label(this, th, "Tên sự kiện", 16, 14);
            name = Box(16, 36, 388);
            Ui.Label(this, th, "Ngày (gõ 15/8 hoặc 15/8/2027)", 16, 74);
            date = Box(16, 96, 130);
            am = new RadioButton(); am.Text = "Âm lịch"; am.AutoSize = true; am.Location = new Point(166, 98); am.ForeColor = th.Text;
            duong = new RadioButton(); duong.Text = "Dương lịch"; duong.AutoSize = true; duong.Location = new Point(280, 98); duong.ForeColor = th.Text;
            Controls.Add(am); Controls.Add(duong);
            yearly = new CheckBox(); yearly.Text = "Lặp lại hằng năm"; yearly.AutoSize = true; yearly.Location = new Point(16, 136); yearly.ForeColor = th.Text;
            Controls.Add(yearly);
            Ui.Label(this, th, "Nhắc trước", 228, 137);
            remind = Ui.Num(this, th, 308, 134, 50, 0, 60);
            Ui.Label(this, th, "ngày", 364, 137);

            preview = new Label();
            preview.AutoSize = false;
            preview.SetBounds(16, 172, 388, 60);
            preview.ForeColor = th.Accent;
            Controls.Add(preview);

            ok = Ui.Button(this, th, "Lưu", 216, 240, 90);
            Button cancel = Ui.Button(this, th, "Hủy", 314, 240, 90);
            ok.DialogResult = DialogResult.OK;
            cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = ok;
            CancelButton = cancel;

            UserEvent v = e ?? new UserEvent();
            name.Text = v.Name;
            am.Checked = v.IsLunar; duong.Checked = !v.IsLunar;
            yearly.Checked = v.Year == 0;
            yearlyTouched = e != null;
            remind.Value = Math.Min(60, Math.Max(0, v.Remind));
            if (e != null) date.Text = e.Day + "/" + e.Month + (e.Year > 0 ? "/" + e.Year : "");
            else if (on.HasValue) FillPicked();

            EventHandler u = delegate { UpdatePreview(); };
            am.CheckedChanged += delegate { if (picked.HasValue && date.Text == filled) FillPicked(); UpdatePreview(); };
            date.TextChanged += delegate { GuessYearly(); UpdatePreview(); };
            yearly.Click += delegate { yearlyTouched = true; };
            yearly.CheckedChanged += u; remind.ValueChanged += u; name.TextChanged += u;
            loading = false;
            UpdatePreview();
        }

        TextBox Box(int x, int y, int w)
        {
            TextBox t = new TextBox();
            t.SetBounds(x, y, w, 26);
            t.BackColor = th.Panel;
            t.ForeColor = th.Text;
            t.BorderStyle = BorderStyle.FixedSingle;
            Controls.Add(t);
            return t;
        }

        void FillPicked()
        {
            DateTime d = picked.Value;
            LunarDate l = Lunar.FromSolar(d);
            filled = am.Checked ? l.Day + "/" + l.Month + "/" + l.Year : d.Day + "/" + d.Month + "/" + d.Year;
            date.Text = filled;
        }

        // Gõ kèm năm nay trở đi thì thường là việc một lần (họp, hạn nộp). Người dùng đã tự bấm ô lặp thì không đổi nữa.
        void GuessYearly()
        {
            int d, m, y;
            if (loading || yearlyTouched || date.Text == filled || !UserEvent.ParseDate(date.Text, out d, out m, out y)) return;
            yearly.Checked = y < (am.Checked ? Lunar.FromSolar(DateTime.Today).Year : DateTime.Today.Year);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.StyleWindow(Handle, th.Dark);
        }

        /// Sự kiện theo các ô đang nhập, null nếu ngày chưa đúng (error ghi lý do, rỗng là chưa gõ).
        public UserEvent Result(out string error)
        {
            error = "";
            int d, m, y;
            if (date.Text.Trim().Length == 0) return null;
            if (!UserEvent.ParseDate(date.Text, out d, out m, out y)) { error = "Ngày gõ theo dạng 15/8 hoặc 15/8/2027."; return null; }
            UserEvent e = new UserEvent();
            e.Name = name.Text.Trim();
            e.IsLunar = am.Checked;
            e.Day = d; e.Month = m;
            e.Remind = (int)remind.Value;
            if (e.IsLunar && d > 30) { error = "Tháng âm lịch không có ngày " + d + "."; return null; }
            if (!e.IsLunar && d > DateTime.DaysInMonth(!yearly.Checked && y > 0 ? y : 2024, m)) { error = "Tháng " + m + " không có ngày " + d + "."; return null; }
            if (yearly.Checked) return e;
            // Ngày bấm trên lịch nằm trong tháng âm nhuận: việc một lần thì ghi theo ngày dương để không nhảy sang tháng thường
            if (e.IsLunar && picked.HasValue && date.Text == filled && Lunar.FromSolar(picked.Value).Leap)
            {
                e.IsLunar = false;
                e.Day = picked.Value.Day; e.Month = picked.Value.Month; y = picked.Value.Year;
            }
            if (y == 0)
            {
                DateTime n = e.Next(DateTime.Today);   // không ghi năm thì lấy lần tới
                y = e.IsLunar ? Lunar.FromSolar(n).Year : n.Year;
            }
            e.Year = y;
            if (e.Next(DateTime.Today) == UserEvent.Never) { error = "Ngày này đã qua. Muốn nhắc các năm sau thì đánh dấu \"Lặp lại hằng năm\"."; return null; }
            return e;
        }

        void UpdatePreview()
        {
            string err;
            UserEvent e = Result(out err);
            ok.Enabled = e != null && e.Name.Length > 0;
            preview.ForeColor = e == null && err.Length > 0 ? th.Sunday : th.Accent;
            if (e == null) { preview.Text = err; return; }
            DateTime n = e.Next(DateTime.Today);
            LunarDate l = Lunar.FromSolar(n);
            string s = (e.Year > 0 ? "Một lần: " : "Lần tới: ") + Ui.ThuDai[(int)n.DayOfWeek] + ", " + n.ToString("dd/MM/yyyy") + " (" + Ui.KhoangCach((n - DateTime.Today).Days) + ")";
            s += "\nÂm lịch: " + l.Day + "/" + l.Month + (l.Leap ? " nhuận" : "") + " năm " + Lunar.CanChiNam(l.Year);
            if (e.IsLunar && e.Day == 30 && e.Year == 0) s += ". Tháng thiếu thì nhắc vào ngày 29.";
            preview.Text = s;
        }
    }

    public class EventsForm : Form
    {
        readonly ListView list;
        readonly Theme th;

        public EventsForm()
        {
            th = Theme.Current();
            Ui.Prepare(this, th, "Sự kiện của tôi", 620, 360);
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;

            list = new ListView();
            list.View = View.Details;
            list.FullRowSelect = true;
            list.HideSelection = false;
            list.MultiSelect = false;
            list.SetBounds(16, 16, 480, 328);
            list.BackColor = th.Panel;
            list.ForeColor = th.Text;
            list.BorderStyle = BorderStyle.FixedSingle;
            list.Columns.Add("Tên sự kiện", 170);
            list.Columns.Add("Ngày", 125);
            list.Columns.Add("Nhắc trước", 80);
            list.Columns.Add("Lần tới", 82);
            list.DoubleClick += delegate { EditSelected(); };
            list.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Delete) DeleteSelected(); };
            Controls.Add(list);

            Ui.Button(this, th, "Thêm...", 508, 16, 96).Click += delegate { Add(null); };
            Ui.Button(this, th, "Sửa...", 508, 52, 96).Click += delegate { EditSelected(); };
            Ui.Button(this, th, "Xóa", 508, 88, 96).Click += delegate { DeleteSelected(); };
            Ui.Button(this, th, "Xuất ra lịch...", 508, 124, 96).Click += delegate { ExportIcs(); };
            Button close = Ui.Button(this, th, "Đóng", 508, 314, 96);
            close.Click += delegate { Hide(); };
            CancelButton = close;

            Label note = new Label();
            note.AutoSize = false;
            note.SetBounds(508, 166, 100, 140);
            note.ForeColor = th.SubText;
            note.Font = new Font("Segoe UI", 8.5f);
            note.Text = "Ngày giỗ nên chọn âm lịch.\n\nThêm nhanh: bấm đúp vào một ngày trên lịch.";
            Controls.Add(note);

            EventStore.Changed += delegate { if (!IsDisposed) Reload(); };
            Reload();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.StyleWindow(Handle, th.Dark);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }

        public void Open()
        {
            Reload();
            if (!Visible) Show();
            Activate();
            Native.ForceForeground(Handle);
        }

        void Reload()
        {
            list.BeginUpdate();
            list.Items.Clear();
            DateTime today = DateTime.Today;
            foreach (UserEvent e in EventStore.All)
            {
                DateTime n = e.Next(today);
                ListViewItem it = new ListViewItem(e.Name);
                it.SubItems.Add(e.DateText.Replace(" lịch", ""));   // cột hẹp, ghi "20/12/2027 dương" cho khỏi bị cắt
                it.SubItems.Add(e.Remind > 0 ? e.Remind + " ngày" : "—");
                it.SubItems.Add(n == UserEvent.Never ? "đã qua" : n.ToString("dd/MM/yyyy"));
                it.Tag = e;
                list.Items.Add(it);
            }
            list.EndUpdate();
        }

        UserEvent Selected()
        {
            return list.SelectedItems.Count > 0 ? list.SelectedItems[0].Tag as UserEvent : null;
        }

        /// Thêm sự kiện; on là ngày đã chọn trên lịch, null thì gõ ngày.
        public static void Add(DateTime? on)
        {
            using (EventEditDialog d = new EventEditDialog(null, on)) Ask(d, null, null);
        }

        void EditSelected()
        {
            UserEvent e = Selected();
            if (e == null) return;
            using (EventEditDialog d = new EventEditDialog(e, null)) Ask(d, this, e);
        }

        static void Ask(EventEditDialog d, IWin32Window owner, UserEvent old)
        {
            if (d.ShowDialog(owner) != DialogResult.OK) return;
            string err;
            UserEvent moi = d.Result(out err);
            if (moi != null) Store(old, moi);
        }

        static void Store(UserEvent old, UserEvent moi)
        {
            try { EventStore.Replace(old, moi); }
            catch (Exception ex) { MessageBox.Show("Không lưu được sự kiện: " + ex.Message, "Lịch âm", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        // Xuất sự kiện ra file .ics để nhập vào Google Calendar, lịch điện thoại sẽ tự có theo.
        void ExportIcs()
        {
            if (EventStore.All.Count == 0)
            {
                MessageBox.Show(this, "Chưa có sự kiện nào để xuất.", "Lịch âm", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = "Xuất sự kiện ra file lịch";
                d.Filter = "File lịch (*.ics)|*.ics";
                d.FileName = "Su kien Lich am.ics";
                d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    System.IO.File.WriteAllText(d.FileName, EventStore.ToIcs(EventStore.All, DateTime.Today, 10), new System.Text.UTF8Encoding(false));
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Không ghi được file: " + ex.Message, "Lịch âm", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            MessageBox.Show(this, "Đã xuất " + EventStore.All.Count + " sự kiện, ngày âm lịch tính sẵn 10 năm tới.\n\n" +
                "Đưa vào Google Calendar: mở calendar.google.com trên máy tính, bấm bánh răng > Cài đặt > Nhập và xuất > " +
                "chọn file vừa lưu > Nhập. Điện thoại đăng nhập cùng tài khoản Google sẽ tự hiện và nhắc.\n\n" +
                "Thêm hoặc sửa sự kiện thì xuất lại file. Nhập lại vào cùng một lịch không bị trùng.",
                "Lịch âm", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void DeleteSelected()
        {
            UserEvent e = Selected();
            if (e == null) return;
            if (MessageBox.Show(this, "Xóa sự kiện \"" + e.Name + "\"?", "Lịch âm", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Store(e, null);
        }
    }

    // Chọn nơi xem thời tiết.
    public class PlaceDialog : Form
    {
        readonly ComboBox box;
        readonly CheckBox hide;

        public string Place { get { return hide.Checked ? Weather.Off : box.Text; } }

        public PlaceDialog()
        {
            Theme th = Theme.Current();
            Ui.Prepare(this, th, "Nơi xem thời tiết", 320, 150);
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            Ui.Label(this, th, "Chọn nơi gần nhất", 16, 14);
            box = new ComboBox();
            box.DropDownStyle = ComboBoxStyle.DropDownList;
            box.MaxDropDownItems = 14;
            box.SetBounds(16, 36, 288, 26);
            box.Items.AddRange(Weather.Places);
            box.SelectedIndex = Math.Max(0, Array.IndexOf(Weather.Places, Weather.Place));
            Controls.Add(box);
            hide = new CheckBox(); hide.Text = "Không hiện thời tiết"; hide.AutoSize = true; hide.Location = new Point(16, 74); hide.ForeColor = th.Text;
            hide.Checked = Weather.Place == Weather.Off;
            Controls.Add(hide);
            Button ok = Ui.Button(this, th, "Lưu", 116, 106, 90), cancel = Ui.Button(this, th, "Hủy", 214, 106, 90);
            ok.DialogResult = DialogResult.OK;
            cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = ok;
            CancelButton = cancel;
        }
    }
}
