using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Windows.Security.Credentials;

namespace FluentView.Services;

/// <summary>
/// Google Desktop OAuth flow, PKCE S256, loopback redirect.
/// Refresh token and desktop client secret are stored in Windows Credential Locker.
/// Desktop OAuth credentials remain public-client credentials; PKCE protects code exchange.
/// </summary>
public sealed class GoogleAuthService
{
    private readonly SettingsService _settings;
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(30) };
    private const string VaultName = "FluentView.YouTubeOAuth";
    private string _accessToken = "";
    private DateTimeOffset _expires = DateTimeOffset.MinValue;

    public bool IsSignedIn => !string.IsNullOrEmpty(GetRefreshToken()) ||
                              (!string.IsNullOrEmpty(_accessToken) && DateTimeOffset.UtcNow < _expires);

    public GoogleAuthService(SettingsService settings) => _settings = settings;

    private static string? GetRefreshToken()
    {
        try
        {
            var credential = new PasswordVault().Retrieve(VaultName, "refresh");
            credential.RetrievePassword();
            return credential.Password;
        }
        catch { return null; }
    }

    private static void SaveRefreshToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return;
        var vault = new PasswordVault();
        try { vault.Remove(vault.Retrieve(VaultName, "refresh")); } catch { }
        vault.Add(new PasswordCredential(VaultName, "refresh", token));
    }

    public void SignOut()
    {
        try
        {
            var vault = new PasswordVault();
            vault.Remove(vault.Retrieve(VaultName, "refresh"));
        }
        catch { }
        _accessToken = "";
        _expires = DateTimeOffset.MinValue;
    }

    public async Task<string?> AccessTokenAsync()
    {
        if (!string.IsNullOrEmpty(_accessToken) && DateTimeOffset.UtcNow < _expires)
            return _accessToken;
        var refresh = GetRefreshToken();
        if (string.IsNullOrWhiteSpace(refresh)) return null;
        using var response = await _client.PostAsync("https://oauth2.googleapis.com/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = _settings.Value.OAuthClientId,
                ["client_secret"] = _settings.GetOAuthClientSecret(),
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refresh
            }));
        var payload = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            if (response.StatusCode == HttpStatusCode.BadRequest) SignOut();
            throw new InvalidOperationException("Google 授权已过期或失效，请重新登录。" + payload);
        }
        using var json = JsonDocument.Parse(payload);
        _accessToken = json.RootElement.GetProperty("access_token").GetString() ?? "";
        _expires = DateTimeOffset.UtcNow.AddSeconds(json.RootElement.GetProperty("expires_in").GetInt32() - 90);
        return _accessToken;
    }

    public async Task SignInAsync()
    {
        string clientId = _settings.Value.OAuthClientId;
        string clientSecret = _settings.GetOAuthClientSecret();
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
            throw new InvalidOperationException("请在设置中同时配置 Google OAuth Desktop Client ID 和 Client Secret。");

        // TcpListener avoids URLACL elevation requirements that HttpListener can trigger.
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        string redirect = $"http://127.0.0.1:{port}/";
        string verifier = Base64Url(RandomNumberGenerator.GetBytes(48));
        string challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        string state = Base64Url(RandomNumberGenerator.GetBytes(24));
        string scopes = string.Join(' ', new[]
        {
            "https://www.googleapis.com/auth/youtube.readonly",
            "https://www.googleapis.com/auth/youtube.force-ssl",
            "https://www.googleapis.com/auth/youtube"
        });
        string authUrl = "https://accounts.google.com/o/oauth2/v2/auth?response_type=code" +
            "&client_id=" + Uri.EscapeDataString(clientId) +
            "&redirect_uri=" + Uri.EscapeDataString(redirect) +
            "&scope=" + Uri.EscapeDataString(scopes) +
            "&code_challenge=" + challenge +
            "&code_challenge_method=S256&state=" + state +
            "&access_type=offline&prompt=consent";
        Process.Start(new ProcessStartInfo(authUrl) { UseShellExecute = true });

        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        using var tcp = await listener.AcceptTcpClientAsync(timeout.Token);
        using var stream = tcp.GetStream();
        byte[] buffer = new byte[16384];
        int length = 0;
        while (length < buffer.Length)
        {
            int count = await stream.ReadAsync(buffer.AsMemory(length), timeout.Token);
            if (count == 0) break;
            length += count;
            if (Encoding.ASCII.GetString(buffer, 0, length).Contains("\r\n")) break;
        }
        string requestLine = Encoding.ASCII.GetString(buffer, 0, length).Split("\r\n")[0];
        string target = requestLine.Split(' ', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1) ?? "/";
        var query = new Uri("http://127.0.0.1:" + port + target).Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .Where(part => part.Length == 2)
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1]));
        query.TryGetValue("state", out string? returnedState);
        query.TryGetValue("code", out string? code);
        bool verified = !string.IsNullOrEmpty(code) &&
                        CryptographicOperations.FixedTimeEquals(
                            Encoding.UTF8.GetBytes(returnedState ?? ""),
                            Encoding.UTF8.GetBytes(state));
        string message = verified ? "授权完成，可关闭页面返回 FluentView。" : "授权取消或状态校验未通过。";
        string html = "<!doctype html><meta charset=utf-8><title>FluentView</title>" +
                      "<body style=\"font-family:Segoe UI,sans-serif;padding:48px\">" + message + "</body>";
        byte[] body = Encoding.UTF8.GetBytes(html);
        byte[] head = Encoding.UTF8.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(head, timeout.Token);
        await stream.WriteAsync(body, timeout.Token);
        await stream.FlushAsync(timeout.Token);
        if (!verified) throw new InvalidOperationException(message);

        using var response = await _client.PostAsync("https://oauth2.googleapis.com/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["code"] = code!, ["client_id"] = clientId, ["client_secret"] = clientSecret,
                ["redirect_uri"] = redirect,
                ["code_verifier"] = verifier, ["grant_type"] = "authorization_code"
            }));
        string payload = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException("Google 授权令牌获取失败：" + payload);
        using var json = JsonDocument.Parse(payload);
        _accessToken = json.RootElement.GetProperty("access_token").GetString() ?? "";
        _expires = DateTimeOffset.UtcNow.AddSeconds(json.RootElement.GetProperty("expires_in").GetInt32() - 90);
        if (json.RootElement.TryGetProperty("refresh_token", out var refresh))
            SaveRefreshToken(refresh.GetString() ?? "");
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
