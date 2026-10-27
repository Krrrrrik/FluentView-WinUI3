using System.Text.Json;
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

    public async Task SaveAsync()
    {
        var json = JsonSerializer.Serialize(Value, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(_path, json);
    }
}
