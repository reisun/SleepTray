using System;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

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
        Application.EnableVisualStyles();
        using (var app = new SleepTray())
        {
            Application.DoEvents();
            Form form = Application.OpenForms[0];
            Check(form.Visible, "first launch");
            foreach (Control control in form.Controls)
                if (control is DateTimePicker) ((DateTimePicker)control).Value = DateTime.Today.AddHours(8);
            ((Button)form.AcceptButton).PerformClick();
            Application.DoEvents();
            Check((int)Registry.GetValue(@"HKEY_CURRENT_USER\Software\SleepTray", "Wake", null) == 480, "save");
            Check(Application.OpenForms.Count == 0, "tray only");
        }
        using (var app = new SleepTray())
            Check(Application.OpenForms.Count == 0, "silent restart");
    }
}
