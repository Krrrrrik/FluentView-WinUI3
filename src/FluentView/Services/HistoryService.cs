using FluentView.Models;
using System.Text.Json;
using Windows.Storage;

namespace FluentView.Services;

public sealed class HistoryService
{
    private readonly string _path = Path.Combine(ApplicationData.Current.LocalFolder.Path, "local-history.json");
    public List<VideoItem> Read()
    {
        try { return File.Exists(_path) ? JsonSerializer.Deserialize<List<VideoItem>>(File.ReadAllText(_path)) ?? new() : new(); }
        catch { return new(); }
    }

    public async Task AddAsync(VideoItem video)
    {
        var items = Read();
        items.RemoveAll(v => v.Id == video.Id);
        items.Insert(0, video);
        await File.WriteAllTextAsync(_path, JsonSerializer.Serialize(items.Take(250).ToArray()));
    }

    public void Clear() { if (File.Exists(_path)) File.Delete(_path); }
}
