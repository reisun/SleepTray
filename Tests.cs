using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;

internal static class Tests
{
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS " + name);
    }

    static void Duration(string time, int wake, int expected, string zone = "UTC")
    {
        var now = DateTimeOffset.Parse(time);
        var next = SleepClock.Next(now, wake, TimeZoneInfo.FindSystemTimeZoneById(zone));
        Check(SleepClock.Minutes(now, next) == expected, time + " -> " + expected);
    }

    [STAThread]
    static void Main()
    {
        Duration("2026-12-31T23:30:00Z", 420, 450);
        Duration("2026-12-16T06:59:59Z", 420, 1);
        Duration("2026-12-16T07:00:00Z", 420, 1440);
        Duration("2026-12-16T07:01:00Z", 420, 1439);
        Duration("2026-12-16T23:59:00Z", 0, 1);
        Duration("2026-12-16T00:15:35+09:00", 420, 405, "Asia/Tokyo");
        Duration("2026-03-08T01:30:00-05:00", 150, 30, "America/New_York");
        Duration("2026-11-01T01:45:00-04:00", 90, 45, "America/New_York");
        Check(SleepClock.Text(425) == "7時間05分", "text");
        foreach (int size in new[]{16,20,24,32})
        using (Bitmap image = TrayImage.Draw(450, size))
        {
            Check(image.Width == size, "icon " + size);
            if (size == 16) image.Save("dist/icon.png", System.Drawing.Imaging.ImageFormat.Png);
        }
        OAuthTests.Run().GetAwaiter().GetResult();
        var bedtime = DateTimeOffset.Parse("2026-12-17T23:30:00Z");
        var morning = SleepClock.Next(bedtime, 420, TimeZoneInfo.Utc);
        Check(SleepClock.Minutes(bedtime, morning, 20) == 430, "subtract sleep latency");
        Check(SleepClock.Minutes(morning.AddMinutes(-10), morning, 20) == 0, "clamp at zero");
        Application.EnableVisualStyles();
        Check(SleepTray.NormalizeTag(" # 起床 ") == "起床", "tag normalization");
        Check(!File.Exists(SettingsFile.FileName), "clean first launch");
        using (var app = new SleepTray(enabled => { throw new Exception("unexpected save"); }))
        {
            Application.DoEvents();
            Form first = Application.OpenForms[0];
            ((Button)first.CancelButton).PerformClick();
            Check(!File.Exists(SettingsFile.FileName), "cancel without creating INI");
        }
        using (var app = new SleepTray(enabled => Check(!enabled, "startup off")))
        {
            Application.DoEvents();
            Form form = Application.OpenForms[0];
            Check(form.Visible, "first launch");
            var delay = (NumericUpDown)form.Controls[0].Controls["Latency"];
            Check(delay.Value == 0, "default latency");
            delay.Value = 20;
            foreach (Control control in form.Controls[0].Controls)
                if (control is DateTimePicker) ((DateTimePicker)control).Value = DateTime.Today.AddHours(8);
            ((Button)form.AcceptButton).PerformClick();
            Application.DoEvents();
            Check(SettingsFile.FileName == Path.Combine(Application.StartupPath, "SleepTray.ini")
                && Application.StartupPath != Environment.CurrentDirectory, "beside exe");
            Check(File.ReadAllText(SettingsFile.FileName) == "Wake=08:00\r\nStartup=False\r\nSleepLatency=20\r\n", "save");
            Check(Application.OpenForms.Count == 0, "tray only");
        }
        using (var app = new SleepTray(enabled => Check(!enabled, "startup off")))
            Check(Application.OpenForms.Count == 0 && SettingsFile.Latency == 20, "silent restart with latency");
        int wake;
        bool startup;
        SettingsFile.Save(5, true, enabled => Check(enabled, "startup on"));
        Check(SettingsFile.Load(out wake, out startup) && wake == 5 && startup && SettingsFile.Latency == 0, "overwrite and reload");
        try
        {
            SettingsFile.Save(900, false, enabled => { throw new IOException(); });
            throw new Exception("expected shortcut error");
        }
        catch (IOException) { }
        Check(SettingsFile.Load(out wake, out startup) && wake == 5 && startup, "rollback");
        File.WriteAllText(SettingsFile.FileName, "Wake=24:00\nStartup=True");
        Check(!SettingsFile.Load(out wake, out startup) && wake == 420 && !startup, "invalid settings");
        TickTests.Run();
    }
}
