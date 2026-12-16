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
        DateTimeOffset target = SleepClock.Next(now, wake, TimeZoneInfo.Local);
        int minutes = SleepClock.Minutes(now, target);
        if (minutes == previous) return;
        previous = minutes;
        tray.Text = "今寝ると " + SleepClock.Text(minutes) + "\n起床 " + target.ToString("MM/dd HH:mm");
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

    void OpenSettings()
    {
        if (settings != null) { settings.Activate(); return; }
        Form form = new Form {
            Text = "SleepTray", ClientSize = new Size(340, 250),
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
        var save = new Button { Text = "保存", Bounds = new Rectangle(222,198,94,34) };
        var cancel = new Button { Text = "キャンセル", Bounds = new Rectangle(112,198,102,34),
                                  DialogResult = DialogResult.Cancel };
        form.Controls.AddRange(new Control[] {
            picker, new Label { Text = "毎日の起床時刻", AutoSize = true, Location = new Point(22,29) },
            preview, new Label { Text = "アイコンの上段は時間、下段は分です。", AutoSize = true,
                                 Location = new Point(22,106) }, startup, save, cancel
        });
        form.AcceptButton = save;
        form.CancelButton = cancel;
        cancel.Click += (s,e) => form.Close();
        EventHandler update = (s,e) => {
            var now = DateTimeOffset.Now;
            var next = SleepClock.Next(now, picker.Value.Hour * 60 + picker.Value.Minute, TimeZoneInfo.Local);
            preview.Text = "今寝ると " + SleepClock.Text(SleepClock.Minutes(now,next))
                         + "（" + next.ToString("M/d HH:mm") + " 起床）";
        };
        picker.ValueChanged += update;
        timer.Tick += update;
        update(null, EventArgs.Empty);
        form.FormClosed += (s,e) => { timer.Tick -= update; settings = null; };
        save.Click += (s,e) => {
            int value = picker.Value.Hour * 60 + picker.Value.Minute;
            try
            {
                SettingsFile.Save(value, startup.Checked, updateShortcut);
            }
            catch (Exception error)
            {
                MessageBox.Show(form, "設定を保存できませんでした。実行ファイルのフォルダに書き込めるか確認してください。\n" + error.Message, "SleepTray");
                return;
            }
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
