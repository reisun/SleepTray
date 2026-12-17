using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Load the actual Mono-built executable under Microsoft's .NET Framework.
class WindowsStartup
{
    static IDisposable Start(Type app)
    {
        return (IDisposable)Activator.CreateInstance(app, BindingFlags.Instance | BindingFlags.NonPublic,
            null, new object[] { new Action<bool>(enabled => {
                if (enabled) throw new Exception("Unexpected auto-start");
            }) }, null);
    }

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string dir = Application.StartupPath;
        string ini = Path.Combine(dir, "SleepTray.ini");
        if (File.Exists(ini)) throw new Exception("Expected an empty test folder");
        Type app = Assembly.LoadFrom(Path.Combine(dir, "SleepTray.exe")).GetType("SleepTray", true);
        using (Start(app))
        {
            Application.DoEvents();
            Form form = Application.OpenForms[0];
            if (!form.Visible || File.Exists(ini)) throw new Exception("First launch");
            Console.WriteLine("PASS settings open without INI");
            var main = (TableLayoutPanel)form.Controls[0];
            var group = (GroupBox)main.Controls["TickPanel"];
            var grid = (TableLayoutPanel)group.Controls[0];
            var latency = (NumericUpDown)main.Controls["Latency"];
            if (latency.Value != 0 || main.GetControlFromPosition(0, 1).Right >= latency.Left ||
                !group.Visible || grid.Bottom > group.ClientSize.Height || grid.Right > group.ClientSize.Width ||
                group.Bottom >= ((Button)form.AcceptButton).Parent.Top)
                throw new Exception("Settings layout");
            Console.WriteLine("PASS latency and TickTick group");
            var interval = grid.Controls["Interval"];
            var label = grid.GetControlFromPosition(0, grid.GetRow(interval));
            if (label.Right >= interval.Left || interval.Right > grid.ClientSize.Width)
                throw new Exception("Interval label overlaps input");
            Console.WriteLine("PASS interval label clearance");
            foreach (Control c in grid.Controls)
                if (c is TextBox && !((TextBox)c).UseSystemPasswordChar) c.Text = "#test";
            ((Button)form.AcceptButton).PerformClick();
            Application.DoEvents();
            if (Application.OpenForms.Count != 0 || File.ReadAllText(ini) != "Wake=07:00\r\nStartup=False\r\n")
                throw new Exception("Save defaults");
            Console.WriteLine("PASS save");
        }
        using (Start(app))
        {
            if (Application.OpenForms.Count != 0) throw new Exception("Unexpected settings on restart");
            Console.WriteLine("PASS silent restart");
        }
    }
}
