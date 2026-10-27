using System.Text.Json;
using Windows.Security.Credentials;
using Windows.Storage;

namespace FluentView.Services;

public sealed class ClientSettings
{
    public string ApiKey { get; set; } = "";
    public string OAuthClientId { get; set; } = "";
    public string Theme { get; set; } = "System";
    public string Region { get; set; } = "US";
}

public sealed class SettingsService
{
    private readonly string _path = Path.Combine(ApplicationData.Current.LocalFolder.Path, "settings.json");
    public ClientSettings Value { get; private set; } = new();

    public SettingsService()
    {
        try
        {
            if (File.Exists(_path)) Value = JsonSerializer.Deserialize<ClientSettings>(File.ReadAllText(_path)) ?? new();
        }
        catch (Exception) { Value = new(); }
    }

    // Desktop OAuth client secrets are protected at rest by Windows Credential Locker.
    // These client credentials are public-client credentials, not a substitute for PKCE.
    private const string OAuthSecretVault = "FluentView.OAuthDesktopClient";
    private const string OAuthSecretUser = "client_secret";

    public string GetOAuthClientSecret()
    {
        try
        {
            var credential = new PasswordVault().Retrieve(OAuthSecretVault, OAuthSecretUser);
            credential.RetrievePassword();
            return credential.Password;
        }
        catch { return "";
        }
    }

    public void SetOAuthClientSecret(string secret)
    {
        var vault = new PasswordVault();
        try { vault.Remove(vault.Retrieve(OAuthSecretVault, OAuthSecretUser)); }
        catch { }
        if (!string.IsNullOrWhiteSpace(secret))
            vault.Add(new PasswordCredential(OAuthSecretVault, OAuthSecretUser, secret));
    }

    public async Task SaveAsync()
    {
        var json = JsonSerializer.Serialize(Value, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(_path, json);
    }
}
