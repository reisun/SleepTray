using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Net.Http;
using System.Threading;

internal sealed class SleepTray : ApplicationContext
{
    readonly Action<bool> updateShortcut;
    bool startAtLogin;
    readonly NotifyIcon tray = new NotifyIcon();
    readonly ContextMenuStrip menu = new ContextMenuStrip();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1000 };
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
            Text = "SleepTray", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Font = new Font("Yu Gothic UI", 10), AutoScaleMode = AutoScaleMode.Dpi,
            AutoScaleDimensions = new SizeF(96,96), StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false
        };
        settings = form;
        var grid = new TableLayoutPanel {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2,
            Padding = new Padding(16), RowCount = 10
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        Action<string,Control,int> row = (label, control, index) => {
            var caption = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left,
                Margin = new Padding(4,5,16,5) };
            control.Anchor = AnchorStyles.Left;
            control.Margin = new Padding(4,5,4,5);
            grid.Controls.Add(caption, 0, index);
            grid.Controls.Add(control, 1, index);
        };
        Action<Control,int> wide = (control, index) => {
            control.Margin = new Padding(4,5,4,5);
            grid.Controls.Add(control, 0, index);
            grid.SetColumnSpan(control, 2);
        };
        var picker = new DateTimePicker {
            Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true,
            Value = DateTime.Today.AddMinutes(wake), Font = new Font("Segoe UI", 18),
            Width = 144, AccessibleName = "起床時刻"
        };
        var preview = new Label { AutoSize = true };
        var startup = new CheckBox { Text = "Windows サインイン時に起動", AutoSize = true, Checked = startAtLogin };
        var token = new TextBox { Width = 206, UseSystemPasswordChar = true,
            Text = sync.Options.Token, AccessibleName = "TickTick API トークン" };
        var tag = new TextBox { Width = 206, Text = sync.Options.Tag, AccessibleName = "起床タグ", MaxLength = 100 };
        var interval = new NumericUpDown { Width = 84, Minimum = 1, Maximum = 60,
            Value = sync.Options.Interval, AccessibleName = "確認間隔（分）", Name = "Interval" };
        var status = new Label { AutoSize = true };
        var save = new Button { Text = "保存", AutoSize = true, Width = 96 };
        var cancel = new Button { Text = "キャンセル", AutoSize = true, DialogResult = DialogResult.Cancel };
        var login = new Button { Text = "ブラウザで連携", AutoSize = true };
        var configure = new Button { Text = "登録設定…", AutoSize = true };
        var clear = new Button { Text = "解除", AutoSize = true };
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        buttons.Controls.AddRange(new Control[] { login, configure, clear });
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right };
        actions.Controls.AddRange(new Control[] { cancel, save });
        row("標準の起床時刻", picker, 0);
        wide(preview, 1);
        wide(new Label { Text = "アイコンの上段は時間、下段は分です。", AutoSize = true }, 2);
        wide(startup, 3);
        row("TickTick", buttons, 4);
        row("API トークン", token, 5);
        row("起床タグ", tag, 6);
        row("確認間隔（分）", interval, 7);
        wide(status, 8);
        wide(actions, 9);
        form.Controls.Add(grid);
        var account = new TickOptions { ClientId = sync.Options.ClientId, ClientSecret = sync.Options.ClientSecret };
        string authorized = account.ClientId == "" ? "" : token.Text;
        CancellationTokenSource pending = null;
        string notice = null;
        token.TextChanged += (s,e) => notice = null;
        clear.Click += (s,e) => { token.Clear(); authorized = account.ClientId = account.ClientSecret = ""; };
        Action<bool> connect = async configureFirst => {
            if (pending != null) { pending.Cancel(); return; }
            var trial = new TickOptions { ClientId = account.ClientId, ClientSecret = account.ClientSecret };
            if ((configureFirst || trial.ClientId == "") && !LoginDialog.Configure(form, trial)) return;
            notice = null;
            pending = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            login.Text = "認可を中止";
            save.Enabled = configure.Enabled = clear.Enabled = token.Enabled = false;
            try
            {
                using (var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }))
                {
                    string result = await OAuth.Connect(trial.ClientId, trial.ClientSecret, pending.Token, OAuth.Browse, http);
                    if (!form.IsDisposed && !pending.IsCancellationRequested)
                    {
                        account = trial;
                        token.Text = authorized = result;
                        notice = "認可完了。「保存」で連携を開始します";
                        form.Activate();
                    }
                }
            }
            catch (Exception error)
            {
                notice = "認可を中止しました。再度お試しください";
                if (!form.IsDisposed && !pending.IsCancellationRequested && !(error is OperationCanceledException))
                    MessageBox.Show(form, "連携できませんでした。登録設定、転送先 URL、通信環境を確認してください。", "TickTick");
            }
            finally
            {
                pending.Dispose();
                pending = null;
                if (!form.IsDisposed)
                {
                    login.Text = "ブラウザで連携";
                    save.Enabled = configure.Enabled = clear.Enabled = token.Enabled = true;
                }
            }
        };
        login.Click += (s,e) => connect(false);
        configure.Click += (s,e) => connect(true);
        form.Disposed += (s,e) => { if (pending != null) pending.Cancel(); };
        form.AcceptButton = save;
        form.CancelButton = cancel;
        cancel.Click += (s,e) => form.Close();
        EventHandler update = (s,e) => {
            var now = DateTimeOffset.Now;
            bool changed = token.Text.Trim() != sync.Options.Token || NormalizeTag(tag.Text) != sync.Options.Tag;
            var next = SleepClock.Next(now, picker.Value.Hour * 60 + picker.Value.Minute,
                TimeZoneInfo.Local, changed ? null : sync.Dates);
            string source = !changed && sync.Dates.ContainsKey(next.Date) ? "TickTick" : "標準";
            status.Text = pending != null ? "ブラウザで認可してください" : notice ?? (changed ? "保存後に反映します" : sync.Status + "  ／  起床時刻は" + source);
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
            if (options.Token != "" && options.Token == authorized)
            {
                options.ClientId = account.ClientId;
                options.ClientSecret = account.ClientSecret;
            }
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
