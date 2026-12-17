using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

internal static class OAuth
{
    const int Port = 47831;
    internal const string Redirect = "http://127.0.0.1:47831/callback";
    const string Scope = "tasks:read";

    [DataContract]
    sealed class Result
    {
        [DataMember(Name = "access_token")] public string Token { get; set; }
    }

    internal static void Browse(string url)
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    internal static async Task<string> Connect(string id, string secret, CancellationToken cancel,
        Action<string> browse, HttpClient client)
    {
        var nonce = new byte[32];
        using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(nonce);
        string state = BitConverter.ToString(nonce).Replace("-", "");
        string url = "https://ticktick.com/oauth/authorize?response_type=code&scope=" + Uri.EscapeDataString(Scope)
            + "&client_id=" + Uri.EscapeDataString(id) + "&redirect_uri=" + Uri.EscapeDataString(Redirect)
            + "&state=" + state;
        var server = new TcpListener(IPAddress.Loopback, Port);
        if (Environment.OSVersion.Platform == PlatformID.Win32NT) server.ExclusiveAddressUse = true;
        server.Start(4);
        string code = null;
        try
        {
            using (cancel.Register(server.Stop))
            {
                browse(url);
                while (code == null)
                {
                    cancel.ThrowIfCancellationRequested();
                    using (var socket = await server.AcceptTcpClientAsync().ConfigureAwait(false))
                    using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel))
                    using (timeout.Token.Register(socket.Close))
                    {
                        timeout.CancelAfter(5000);
                        try { code = await Receive(socket.GetStream(), state).ConfigureAwait(false); }
                        catch (IOException) { }
                        catch (ObjectDisposedException) { }
                    }
                }
            }
        }
        finally { server.Stop(); }

        using (var request = new HttpRequestMessage(HttpMethod.Post, "https://ticktick.com/oauth/token"))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes(id + ":" + secret)));
            request.Content = new FormUrlEncodedContent(new Dictionary<string,string> {
                { "code", code }, { "grant_type", "authorization_code" },
                { "redirect_uri", Redirect }, { "scope", Scope }
            });
            using (var response = await client.SendAsync(request, cancel).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                var result = (Result)new DataContractJsonSerializer(typeof(Result)).ReadObject(stream);
                if (result == null || string.IsNullOrWhiteSpace(result.Token)) throw new InvalidDataException();
                return result.Token;
            }
        }
    }

    static async Task<string> Receive(NetworkStream stream, string state)
    {
        byte[] data = new byte[16384];
        int count = 0;
        string header = "";
        while (count < data.Length)
        {
            int n = await stream.ReadAsync(data, count, data.Length - count).ConfigureAwait(false);
            if (n == 0) return null;
            count += n;
            header = Encoding.ASCII.GetString(data, 0, count);
            if (header.Contains("\r\n\r\n")) break;
        }
        string[] lines = header.Split(new[] { "\r\n" }, StringSplitOptions.None);
        string[] parts = lines[0].Split(' ');
        string code = null;
        bool denied = false;
        if (parts.Length == 3 && parts[0] == "GET" && parts[1].StartsWith("/callback?", StringComparison.Ordinal)
            && Array.Exists(lines, line => string.Equals(line, "Host: 127.0.0.1:47831", StringComparison.OrdinalIgnoreCase)))
        {
            var query = HttpUtility.ParseQueryString(parts[1].Substring(10));
            if (query["state"] == state)
            {
                denied = query["error"] != null;
                if (!denied && !string.IsNullOrWhiteSpace(query["code"])) code = query["code"];
            }
        }
        var body = code != null ? "認可コードを受け取りました。SleepTray に戻り、連携結果を確認して保存してください。"
            : "認可できませんでした。SleepTray に戻ってください。";
        byte[] reply = Encoding.UTF8.GetBytes("HTTP/1.1 " + (code != null ? "200 OK" : "400 Bad Request")
            + "\r\nContent-Type: text/plain; charset=utf-8\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n" + body);
        await stream.WriteAsync(reply, 0, reply.Length).ConfigureAwait(false);
        if (denied) throw new OperationCanceledException();
        return code;
    }
}
