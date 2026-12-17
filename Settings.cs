using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class SettingsFile
{
    internal static readonly string FileName = Path.Combine(Application.StartupPath, "SleepTray.ini");

    internal const int MaxLatency = 1439;
    internal static int Latency { get; private set; }
    internal static TickOptions Options = new TickOptions();
    internal static bool Load(out int wake, out bool startup)
    {
        Latency = 0;
        wake = 420;
        Options = new TickOptions();
        startup = false;
        string[] lines;
        try { lines = File.ReadAllLines(FileName); }
        catch (FileNotFoundException) { return false; }

        DateTime time;
        bool enabled;
        if (lines.Length < 2 || !lines[0].StartsWith("Wake=", StringComparison.Ordinal)
            || !DateTime.TryParseExact(lines[0].Substring(5), "HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out time)
            || !lines[1].StartsWith("Startup=", StringComparison.Ordinal)
            || !bool.TryParse(lines[1].Substring(8), out enabled)) return false;
        wake = time.Hour * 60 + time.Minute;
        startup = enabled;
        const string prefix = "SleepLatency=";
        if (lines.Length > 2 && lines[2].StartsWith(prefix, StringComparison.Ordinal))
        {
            int minutes;
            if (int.TryParse(lines[2].Substring(prefix.Length), out minutes) && minutes >= 0 && minutes <= MaxLatency)
                Latency = minutes;
            // Keep the original TickTick section readable with or without the optional setting.
            Array.Copy(lines, 3, lines, 2, lines.Length - 3);
            Array.Resize(ref lines, lines.Length - 1);
        }
        Options = TickOptions.Read(lines);
        return true;
    }

    internal static void Save(int wake, bool startup, Action<bool> updateShortcut, TickOptions options = null, int latency = 0)
    {
        string temp = FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string backup = temp + ".bak";
        string content = string.Format(CultureInfo.InvariantCulture,
            "Wake={0:00}:{1:00}\r\nStartup={2}\r\n", wake / 60, wake % 60, startup);
        if (latency > 0) content += "SleepLatency=" + latency.ToString(CultureInfo.InvariantCulture) + "\r\n";
        if (options != null) content += options.Serialize();
        try
        {
            File.WriteAllText(temp, content);
            // Verify the destination is writable before changing sign-in behavior.
            bool existing = File.Exists(FileName);
            if (existing) File.Replace(temp, FileName, backup);
            else File.Move(temp, FileName);
            try { updateShortcut(startup); }
            catch (Exception error)
            {
                if (existing) File.Replace(backup, FileName, null);
                else File.Delete(FileName);
                throw new IOException("自動起動の変更に失敗しました。 " + error.GetBaseException().Message, error);
            }
            if (existing) File.Delete(backup);
        }
        finally { File.Delete(temp); }
    }
}

internal static class StartupShortcut
{
    internal static void Update(bool enabled)
    {
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        if (string.IsNullOrEmpty(folder))
        {
            if (!enabled) return;
            folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup,
                Environment.SpecialFolderOption.Create);
            if (string.IsNullOrEmpty(folder)) throw new IOException("スタートアップフォルダが見つかりません。");
        }
        string path = Path.Combine(folder, "SleepTray.lnk");
        if (!enabled)
        {
            File.Delete(path);
            return;
        }
        Type type = Type.GetTypeFromProgID("WScript.Shell", true);
        object shell = Activator.CreateInstance(type);
        try
        {
            object link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod,
                null, shell, new object[] { path });
            try
            {
                link.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty,
                    null, link, new object[] { Application.ExecutablePath });
                link.GetType().InvokeMember("Arguments", BindingFlags.SetProperty,
                    null, link, new object[] { "" });
                link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            }
            finally { Marshal.FinalReleaseComObject(link); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }
}
