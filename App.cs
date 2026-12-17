using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class SleepTray : ApplicationContext
{
    readonly Action<bool> updateShortcut;
    bool startAtLogin;
    readonly NotifyIcon tray = new NotifyIcon();
    readonly ContextMenuStrip menu = new ContextMenuStrip();
    readonly Timer timer = new Timer { Interval = 1000 };
    TickSync sync;
    int wake;
    int previous = -1;
    Form settings;

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    [STAThread]
    static void Main()
    {
        using (var instance = new System.Threading.Mutex(true, @"Local\SleepTray.Reisun", out bool first))
        {
            if (!first) return;
            SetProcessDPIAware();
            System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var app = new SleepTray(StartupShortcut.Update)) Application.Run(app);
        }
    }

    internal SleepTray(Action<bool> updateShortcut)
    {
        this.updateShortcut = updateShortcut;
        bool valid;
        try { valid = SettingsFile.Load(out wake, out startAtLogin); }
        catch (Exception error)
        {
            MessageBox.Show("設定を読み込めませんでした。\n" + error.Message, "SleepTray");
            valid = false;
            wake = 420;
        }
        sync = new TickSync(SettingsFile.Options);
        menu.Items.Add("起床時刻の設定…", null, (s,e) => OpenSettings());
        menu.Items.Add("終了", null, (s,e) => ExitThread());
        tray.ContextMenuStrip = menu;
        tray.MouseClick += (s,e) => { if (e.Button == MouseButtons.Left) OpenSettings(); };
        timer.Tick += (s,e) => Refresh();
        Refresh();
        tray.Visible = true;
        timer.Start();
        if (!valid) OpenSettings();
    }

    void Refresh()
    {
        DateTimeOffset now = DateTimeOffset.Now;
        sync.Poll(now);
        DateTimeOffset target = SleepClock.Next(now, wake, TimeZoneInfo.Local, sync.Dates);
        string source = sync.Dates.ContainsKey(target.Date) ? "TickTick" : "標準";
        string tip = "今寝ると " + SleepClock.Text(SleepClock.Minutes(now, target)) +
            "\n起床 " + target.ToString("MM/dd HH:mm") + " (" + source + ")";
        if (sync.Options.Token != "" || sync.Options.NeedsToken) tip += "\n" + sync.Status;
        if (tip != tray.Text) tray.Text = tip;
        int minutes = SleepClock.Minutes(now, target);
        if (minutes == previous) return;
        previous = minutes;
        using (Bitmap bitmap = TrayImage.Draw(minutes, SystemInformation.SmallIconSize.Width))
        {
            IntPtr handle = bitmap.GetHicon();
            try
            {
                Icon old = tray.Icon;
                tray.Icon = (Icon)Icon.FromHandle(handle).Clone();
                if (old != null) old.Dispose();
            }
            finally
            {
                if (Environment.OSVersion.Platform == PlatformID.Win32NT) DestroyIcon(handle);
            }
        }
    }

    internal static string NormalizeTag(string text)
    {
        return text.Trim().TrimStart(new[] { '#' }).Trim();
    }

    void OpenSettings()
    {
        if (settings != null) { settings.Activate(); return; }
        Form form = new Form {
            Text = "SleepTray", ClientSize = new Size(360, 430),
            Font = new Font("Yu Gothic UI", 10), AutoScaleMode = AutoScaleMode.Dpi,
            AutoScaleDimensions = new SizeF(96,96), StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false
        };
        settings = form;
        var picker = new DateTimePicker {
            Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true,
            Value = DateTime.Today.AddMinutes(wake), Font = new Font("Segoe UI", 18),
            Location = new Point(185,18), Width = 130, AccessibleName = "起床時刻"
        };
        var preview = new Label { Location = new Point(22,73), AutoSize = true };
        var startup = new CheckBox {
            Text = "Windows サインイン時に起動", AutoSize = true, Location = new Point(22,150),
            Checked = startAtLogin
        };
        var token = new TextBox { Bounds = new Rectangle(142,219,192,28),
            UseSystemPasswordChar = true, Text = sync.Options.Token, AccessibleName = "TickTick API トークン" };
        var tag = new TextBox { Bounds = new Rectangle(142,257,192,28),
            Text = sync.Options.Tag, AccessibleName = "起床タグ", MaxLength = 100 };
        var interval = new NumericUpDown { Bounds = new Rectangle(142,295,80,28),
            Minimum = 1, Maximum = 60, Value = sync.Options.Interval, AccessibleName = "確認間隔（分）" };
        var status = new Label { Location = new Point(22,338), AutoSize = true };
        var save = new Button { Text = "保存", Bounds = new Rectangle(242,378,94,34) };
        var cancel = new Button { Text = "キャンセル", Bounds = new Rectangle(132,378,102,34),
                                  DialogResult = DialogResult.Cancel };
        form.Controls.AddRange(new Control[] {
            new Label { Text = "TickTick 連携（トークンが空ならオフ）", AutoSize = true, Location = new Point(22,185) },
            new Label { Text = "API トークン", AutoSize = true, Location = new Point(22,222) }, token,
            new Label { Text = "起床タグ", AutoSize = true, Location = new Point(22,260) }, tag,
            new Label { Text = "確認間隔（分）", AutoSize = true, Location = new Point(22,298) }, interval, status,
            picker, new Label { Text = "標準の起床時刻", AutoSize = true, Location = new Point(22,29) },
            preview, new Label { Text = "アイコンの上段は時間、下段は分です。", AutoSize = true,
                                 Location = new Point(22,106) }, startup, save, cancel
        });
        form.AcceptButton = save;
        form.CancelButton = cancel;
        cancel.Click += (s,e) => form.Close();
        EventHandler update = (s,e) => {
            var now = DateTimeOffset.Now;
            bool changed = token.Text.Trim() != sync.Options.Token || NormalizeTag(tag.Text) != sync.Options.Tag;
            var next = SleepClock.Next(now, picker.Value.Hour * 60 + picker.Value.Minute,
                TimeZoneInfo.Local, changed ? null : sync.Dates);
            string source = !changed && sync.Dates.ContainsKey(next.Date) ? "TickTick" : "標準";
            status.Text = changed ? "保存後に反映します" : sync.Status + "  ／  起床時刻は" + source;
            preview.Text = "今寝ると " + SleepClock.Text(SleepClock.Minutes(now,next))
                         + "（" + next.ToString("M/d HH:mm") + " 起床）";
        };
        picker.ValueChanged += update;
        timer.Tick += update;
        update(null, EventArgs.Empty);
        form.FormClosed += (s,e) => { timer.Tick -= update; settings = null; };
        save.Click += (s,e) => {
            int value = picker.Value.Hour * 60 + picker.Value.Minute;
            var options = new TickOptions {
                Tag = NormalizeTag(tag.Text), Interval = (int)interval.Value, Token = token.Text.Trim()
            };
            if (options.Token != "" && options.Tag == "")
            {
                MessageBox.Show(form, "起床タグを入力してください。", "SleepTray");
                return;
            }
            try
            {
                SettingsFile.Save(value, startup.Checked, updateShortcut, options);
            }
            catch (Exception error)
            {
                MessageBox.Show(form, "設定を保存できませんでした。実行ファイルのフォルダに書き込めるか確認してください。\n" + error.Message, "SleepTray");
                return;
            }
            sync = new TickSync(options);
            startAtLogin = startup.Checked;
            wake = value;
            previous = -1;
            Refresh();
            form.Close();
        };
        form.Show();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            if (settings != null) settings.Dispose();
            Icon icon = tray.Icon;
            tray.Dispose();
            if (icon != null) icon.Dispose();
            menu.Dispose();
        }
        base.Dispose(disposing);
    }
}
