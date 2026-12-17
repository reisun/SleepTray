using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

internal static class TickTests
{
    sealed class Server : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            string body = await req.Content.ReadAsStringAsync();
            if (req.Method != HttpMethod.Post || req.RequestUri.AbsoluteUri != "https://api.ticktick.com/open/v1/task/filter"
                || req.Headers.Authorization.ToString() != "Bearer test-only" ||
                !body.Contains("2026-12-16T15:00:00.000+0000") || !body.Contains("2026-12-18T14:59:59.999+0000")
                || !body.Contains("\"tag\":[\"起床\"]") || !body.Contains("\"status\":[0]")) throw new Exception("filter");
            string data = @"[
                {'tags':['起床'],'startDate':'2026-12-17T10:00:00+0900'},
                {'tags':['起床'],'startDate':'2026-12-17T00:00:00.000+0000','status':0,'isAllDay':false},
                {'tags':['起床'],'startDate':'2026-12-17T01:00:00+0900','isAllDay':true},
                {'tags':['起床'],'startDate':'2026-12-17T02:00:00+0900','status':2},
                {'tags':['起床'],'startDate':'2026-12-17T03:00:00+0900','kind':'NOTE'},
                {'tags':['別'],'startDate':'2026-12-17T04:00:00+0900'},
                {'tags':['起床'],'dueDate':'2026-12-17T05:00:00+0900'},
                {'tags':['起床'],'startDate':'2026-12-17T21:30:00Z'}
            ]".Replace('\'', '"');
            return new HttpResponseMessage { Content = new StringContent(data) };
        }
    }

    sealed class PollServer : HttpMessageHandler
    {
        internal int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(Calls == 1 ? System.Net.HttpStatusCode.OK :
                System.Net.HttpStatusCode.Unauthorized) {
                Content = new StringContent("[{\"tags\":[\"起床\"],\"startDate\":\"2026-12-17T07:00:00Z\"}]")
            });
        }
    }

    internal static void Run()
    {
        var options = new TickOptions { Token = "test-only", Interval = 12, ClientId = "example", ClientSecret = "private-example" };
        SettingsFile.Save(420, false, b => {}, options, 15);
        int wake;
        bool startup;
        if (System.IO.File.ReadAllText(SettingsFile.FileName).Contains(options.Token) ||
            !SettingsFile.Load(out wake, out startup) || SettingsFile.Latency != 15 || SettingsFile.Options.Token != options.Token ||
            SettingsFile.Options.ClientSecret != options.ClientSecret || SettingsFile.Options.Interval != 12) throw new Exception("protected options");
        Console.WriteLine("PASS protected options");
        var server = new PollServer();
        using (var http = new HttpClient(server))
        {
            var sync = new TickSync(options, http);
            var start = DateTimeOffset.Parse("2026-12-17T00:00:00Z");
            sync.Poll(start);
            sync.Poll(start);
            sync.Poll(start.AddMinutes(11));
            if (server.Calls != 1 || sync.Dates.Count != 1) throw new Exception("interval");
            sync.Poll(start.AddMinutes(12));
            sync.Poll(start.AddMinutes(12));
            if (server.Calls != 2 || sync.Dates.Count != 0 || !sync.Status.Contains("失敗"))
                throw new Exception("failure fallback");
            new TickSync(new TickOptions(), http).Poll(start);
            if (server.Calls != 2) throw new Exception("disabled");
            Console.WriteLine("PASS polling interval, HTTP failure, disabled");
        }
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tokyo");
        var day = new DateTime(2026,12,17);
        using (var client = new HttpClient(new Server()))
        {
            var dates = TickSync.Fetch(client, options, day, zone).GetAwaiter().GetResult();
            var now = DateTimeOffset.Parse("2026-12-17T08:30:00+09:00");
            if (SleepClock.Minutes(now, SleepClock.Next(now, 420, zone, dates), 15) != 15 || dates.Count != 2 || SleepClock.Next(now, 420, zone, dates) != now.AddMinutes(30) ||
                SleepClock.Next(now.AddMinutes(30), 420, zone, dates) != now.AddHours(22) ||
                SleepClock.Next(now.AddDays(1), 420, zone, dates) != now.AddDays(2).AddMinutes(-90))
                throw new Exception("date overrides");
            Console.WriteLine("PASS filter, earliest, timezone, early and late overrides, fallback");
        }
    }
}
