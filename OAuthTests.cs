using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

internal sealed class OAuthTests : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        var body = HttpUtility.ParseQueryString(await request.Content.ReadAsStringAsync());
        if (request.RequestUri.AbsoluteUri != "https://ticktick.com/oauth/token" ||
            request.Headers.Authorization.ToString() != "Basic aWQ6c2VjcmV0" ||
            body["scope"] != "tasks:read" || body["redirect_uri"] != OAuth.Redirect ||
            body["code"] != "a+b" || body["grant_type"] != "authorization_code")
            throw new Exception("Invalid exchange");
        return new HttpResponseMessage { Content = new StringContent("{\"access_token\":\"sample\"}") };
    }

    internal static async Task Run()
    {
        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
        using (var exchange = new HttpClient(new OAuthTests()))
        using (var local = new HttpClient(new HttpClientHandler { UseProxy = false }))
        {
            string auth = null;
            var result = OAuth.Connect("id", "secret", timeout.Token, url => auth = url, exchange);
            var query = HttpUtility.ParseQueryString(new Uri(auth).Query);
            if (query["scope"] != "tasks:read" || query["redirect_uri"] != OAuth.Redirect ||
                query["client_id"] != "id" || auth.Contains("secret") || query["state"].Length != 64)
                throw new Exception("Invalid authorization URL");
            string callback = OAuth.Redirect + "?code=a%2Bb&state=";
            using (var bad = await local.GetAsync(callback + "wrong"))
                if (bad.StatusCode != HttpStatusCode.BadRequest || result.IsCompleted) throw new Exception("state");
            using (var ok = await local.GetAsync(callback + query["state"])) ok.EnsureSuccessStatusCode();
            if (await result != "sample") throw new Exception("token");
            result = OAuth.Connect("id", "secret", timeout.Token, url => auth = url, exchange);
            if (result.IsCompleted) await result;
            string state = HttpUtility.ParseQueryString(new Uri(auth).Query)["state"];
            using (var denied = await local.GetAsync(OAuth.Redirect + "?error=access_denied&state=" + state))
                if (denied.IsSuccessStatusCode) throw new Exception("denied");
            try { await result; throw new Exception("accepted denial"); }
            catch (OperationCanceledException) { }
            Console.WriteLine("PASS OAuth callback, state, token exchange, denial");
        }
    }
}
