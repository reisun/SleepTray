using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

internal sealed class TickOptions
{
    internal string Tag = "起床";
    internal int Interval = 5;
    internal string Token = "";
    internal bool NeedsToken;
    internal string ClientId = "";
    internal string ClientSecret = "";

    internal string Serialize()
    {
        if (Token == "") return "";
        string value = ClientId == "" ? Token : Token + "\n" + ClientId + "\n" + ClientSecret;
        byte[] bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser);
        return "Tag=" + Tag + "\r\nInterval=" + Interval + "\r\nProtectedToken=" + Convert.ToBase64String(bytes) + "\r\n";
    }

    internal static TickOptions Read(string[] lines)
    {
        var options = new TickOptions();
        if (lines.Length == 2) return options;
        options.NeedsToken = true;
        int interval;
        if (lines.Length != 5 || !lines[2].StartsWith("Tag=") || lines[2].Length <= 4 ||
            !lines[3].StartsWith("Interval=") || !int.TryParse(lines[3].Substring(9), out interval) ||
            interval < 1 || interval > 60 || !lines[4].StartsWith("ProtectedToken=")) return options;
        options.Tag = lines[2].Substring(4);
        options.Interval = interval;
        try
        {
            var bytes = Convert.FromBase64String(lines[4].Substring(15));
            string[] values = Encoding.UTF8.GetString(ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser)).Split('\n');
            options.Token = values[0];
            if (values.Length == 3)
            {
                options.ClientId = values[1];
                options.ClientSecret = values[2];
            }
            options.NeedsToken = options.Token == "";
        }
        catch (CryptographicException) { }
        catch (FormatException) { }
        return options;
    }
}

public sealed class TickSync
{
    static readonly HttpClient Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(15) };
    public sealed class Filter
    {
        public string startDate { get; set; }
        public string endDate { get; set; }
        public string[] tag { get; set; }
        public int[] status { get; set; }
    }
    public sealed class Entry
    {
        public string startDate { get; set; }
        public string[] tags { get; set; }
        public bool isAllDay { get; set; }
        public int status { get; set; }
        public string kind { get; set; }
    }

    internal static Dictionary<DateTime, DateTimeOffset> Parse(Stream input, string tag, TimeZoneInfo zone)
    {
        var entries = (Entry[])new DataContractJsonSerializer(typeof(Entry[])).ReadObject(input);
        var dates = new Dictionary<DateTime, DateTimeOffset>();
        foreach (Entry item in entries)
        {
            DateTimeOffset start;
            if (item == null || item.status != 0 || item.isAllDay || item.kind == "NOTE" ||
                item.tags == null || !Array.Exists(item.tags, t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)) ||
                !DateTimeOffset.TryParse(item.startDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out start)) continue;
            var local = TimeZoneInfo.ConvertTime(start, zone);
            DateTimeOffset other;
            if (!dates.TryGetValue(local.Date, out other) || local < other) dates[local.Date] = local;
        }
        return dates;
    }

    internal static async Task<Dictionary<DateTime, DateTimeOffset>> Fetch(HttpClient client, TickOptions options, DateTime day, TimeZoneInfo zone)
    {
        const string format = "yyyy-MM-dd'T'HH:mm:ss.fff'+0000'";
        var filter = new Filter {
            startDate = TimeZoneInfo.ConvertTimeToUtc(day, zone).ToString(format, CultureInfo.InvariantCulture),
            endDate = TimeZoneInfo.ConvertTimeToUtc(day.AddDays(2), zone).AddMilliseconds(-1).ToString(format, CultureInfo.InvariantCulture),
            tag = new[] { options.Tag }, status = new[] { 0 }
        };
        using (var request = new HttpRequestMessage(HttpMethod.Post, "https://api.ticktick.com/open/v1/task/filter"))
        using (var buffer = new MemoryStream())
        {
            new DataContractJsonSerializer(filter.GetType()).WriteObject(buffer, filter);
            request.Content = new ByteArrayContent(buffer.ToArray());
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Token);
            using (var response = await client.SendAsync(request).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                return Parse(await response.Content.ReadAsStreamAsync().ConfigureAwait(false), options.Tag, zone);
            }
        }
    }

    internal readonly TickOptions Options;
    internal Dictionary<DateTime, DateTimeOffset> Dates = new Dictionary<DateTime, DateTimeOffset>();
    internal string Status;
    Task<Dictionary<DateTime, DateTimeOffset>> pending;
    DateTimeOffset due;
    DateTime requestedDay;

    readonly HttpClient client;

    internal TickSync(TickOptions options, HttpClient http = null)
    {
        client = http ?? Client;
        Options = options;
        Status = options.NeedsToken ? "トークンを再入力してください" : options.Token == "" ? "未連携" : "確認中";
    }

    internal void Poll(DateTimeOffset now)
    {
        if (Options.Token == "") return;
        if (pending != null)
        {
            if (!pending.IsCompleted) return;
            try
            {
                Dates = pending.GetAwaiter().GetResult();
                Status = now.ToString("HH:mm") + " 同期済み";
            }
            catch (Exception)
            {
                Dates.Clear();
                Status = "同期失敗・標準時刻を使用";
            }
            pending = null;
            due = now.AddMinutes(Options.Interval);
        }
        if (requestedDay == now.Date && now < due && due - now <= TimeSpan.FromMinutes(Options.Interval)) return;
        requestedDay = now.Date;
        pending = Fetch(client, Options, requestedDay, TimeZoneInfo.Local);
    }
}
