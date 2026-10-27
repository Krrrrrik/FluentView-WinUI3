using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FluentView.Models;

namespace FluentView.Services;
public sealed class YouTubeService
{
    private readonly SettingsService _settings;
    private readonly GoogleAuthService _auth;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(25) };
    public YouTubeService(SettingsService settings, GoogleAuthService auth) { _settings = settings; _auth = auth; }
    private async Task<JsonDocument> RequestAsync(string path, bool user = false, HttpMethod? method = null, string? body = null)
    {
        var queryJoin = path.Contains('?') ? '&' : '?';
        // Authenticated calls can use an OAuth access token; only guest requests
        // need an API key. This means the user can browse after Google sign-in.
        var token = await _auth.AccessTokenAsync();
        if (user && string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException("此操作需要先登录 Google 账户。");
        if (string.IsNullOrWhiteSpace(token))
        {
            if (string.IsNullOrWhiteSpace(_settings.Value.ApiKey))
                throw new InvalidOperationException("请先在设置中登录 Google，或填写 YouTube Data API Key。");
            path += queryJoin + "key=" + Uri.EscapeDataString(_settings.Value.ApiKey);
        }
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get,
            "https://www.googleapis.com/youtube/v3/" + path);
        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = new StringContent(body,Encoding.UTF8,"application/json");
        using var response = await _http.SendAsync(request);
        var content = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            try { using var error = JsonDocument.Parse(content); throw new InvalidOperationException(error.RootElement.GetProperty("error").GetProperty("message").GetString() ?? content); }
            catch(JsonException) { throw new InvalidOperationException($"YouTube API {(int)response.StatusCode}: {content}"); }
        }
        return JsonDocument.Parse(string.IsNullOrWhiteSpace(content) ? "{}" : content);
    }
    private static string S(JsonElement root, params string[] fields)
    {
        foreach(var f in fields) { if(root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(f,out root)) return ""; }
        return root.ValueKind == JsonValueKind.String ? root.GetString() ?? "" : root.ToString();
    }
    private static IEnumerable<JsonElement> Items(JsonDocument d) => d.RootElement.TryGetProperty("items",out var arr) ? arr.EnumerateArray() : Enumerable.Empty<JsonElement>();
    private static VideoItem Video(JsonElement v, bool search)
    {
        var snippet = v.GetProperty("snippet");
        return new VideoItem { Id = search ? S(v,"id","videoId") : S(v,"id"), Title = S(snippet,"title"), ChannelTitle = S(snippet,"channelTitle"), ChannelId = S(snippet,"channelId"),Description=S(snippet,"description"),ThumbnailUrl=S(snippet,"thumbnails","medium","url"),PublishedAt=S(snippet,"publishedAt"), ViewCount=S(v,"statistics","viewCount") };
    }
    public async Task<List<VideoItem>> SearchAsync(string query)
    {
        using var doc = await RequestAsync("search?part=snippet&type=video&maxResults=24&safeSearch=moderate&q="+Uri.EscapeDataString(query));
        return Items(doc).Select(v=>Video(v,true)).Where(v=>v.Id.Length>0).ToList();
    }
    public async Task<List<VideoItem>> PopularAsync()
    {
        using var doc = await RequestAsync("videos?part=snippet,statistics&chart=mostPopular&maxResults=24&regionCode="+Uri.EscapeDataString(_settings.Value.Region));
        return Items(doc).Select(v=>Video(v,false)).ToList();
    }
    public async Task<List<VideoItem>> LikedAsync()
    {
        using var doc = await RequestAsync("videos?part=snippet&myRating=like&maxResults=30",true);
        return Items(doc).Select(v=>Video(v,false)).ToList();
    }
    public async Task<List<ChannelItem>> SubscriptionsAsync()
    {
        using var doc = await RequestAsync("subscriptions?part=snippet&mine=true&maxResults=50",true);
        return Items(doc).Select(v=> new ChannelItem { Id=S(v,"snippet","resourceId","channelId"),Title=S(v,"snippet","title"),ThumbnailUrl=S(v,"snippet","thumbnails","medium","url"),SubscriptionId=S(v,"id") }).ToList();
    }
    public async Task<List<PlaylistItem>> PlaylistsAsync()
    {
        using var doc = await RequestAsync("playlists?part=snippet&mine=true&maxResults=50",true);
        return Items(doc).Select(v=>new PlaylistItem{Id=S(v,"id"),Title=S(v,"snippet","title"),Description=S(v,"snippet","description"),ThumbnailUrl=S(v,"snippet","thumbnails","medium","url")}).ToList();
    }
    public async Task<List<VideoItem>> PlaylistVideosAsync(string playlistId)
    {
        using var doc = await RequestAsync("playlistItems?part=snippet&maxResults=50&playlistId="+Uri.EscapeDataString(playlistId));
        return Items(doc).Select(v => new VideoItem{Id=S(v,"snippet","resourceId","videoId"),Title=S(v,"snippet","title"),ChannelTitle=S(v,"snippet","videoOwnerChannelTitle"),ThumbnailUrl=S(v,"snippet","thumbnails","medium","url")}).Where(v=>v.Id.Length>0).ToList();
    }
    public async Task<List<VideoItem>> ChannelUploadsAsync(string channelId)
    {
        if (string.IsNullOrWhiteSpace(channelId)) return new();
        using var details = await RequestAsync("channels?part=contentDetails&id=" + Uri.EscapeDataString(channelId));
        var channel = Items(details).FirstOrDefault();
        string uploadsId = S(channel, "contentDetails", "relatedPlaylists", "uploads");
        if (string.IsNullOrWhiteSpace(uploadsId)) return new();
        return await PlaylistVideosAsync(uploadsId);
    }
    public async Task<List<CommentItem>> CommentsAsync(string videoId)
    {
        using var doc = await RequestAsync("commentThreads?part=snippet&maxResults=30&order=relevance&videoId="+Uri.EscapeDataString(videoId));
        return Items(doc).Select(v=>new CommentItem {Id=S(v,"id"),Author=S(v,"snippet","topLevelComment","snippet","authorDisplayName"),Body=S(v,"snippet","topLevelComment","snippet","textDisplay"),PublishedAt=S(v,"snippet","topLevelComment","snippet","publishedAt")}).ToList();
    }
    public async Task LikeAsync(string videoId) { using var _ = await RequestAsync("videos/rate?id="+Uri.EscapeDataString(videoId)+"&rating=like",true,HttpMethod.Post); }
    public async Task SubscribeAsync(string channelId)
    {
        var json = JsonSerializer.Serialize(new {snippet=new {resourceId=new {kind="youtube#channel",channelId}}});
        using var _ = await RequestAsync("subscriptions?part=snippet",true,HttpMethod.Post,json);
    }
    public async Task PostCommentAsync(string videoId, string text)
    {
        var json=JsonSerializer.Serialize(new {snippet=new {videoId,topLevelComment=new {snippet=new {textOriginal=text}}}});
        using var _ = await RequestAsync("commentThreads?part=snippet",true,HttpMethod.Post,json);
    }
}