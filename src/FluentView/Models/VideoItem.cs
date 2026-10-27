using System.Text.Json.Serialization;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace FluentView.Models;

public sealed class VideoItem
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string ChannelTitle { get; init; } = "";
    public string ChannelId { get; init; } = "";
    public string Description { get; init; } = "";
    public string ThumbnailUrl { get; init; } = "";
    public string PublishedAt { get; init; } = "";
    public string ViewCount { get; init; } = "";
    [JsonIgnore]
    public ImageSource? Thumbnail => Uri.TryCreate(ThumbnailUrl, UriKind.Absolute, out var uri) ? new BitmapImage(uri) : null;
}

public sealed class ChannelItem
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string ThumbnailUrl { get; init; } = "";
    public string SubscriptionId { get; init; } = "";
    public string UploadsPlaylistId { get; init; } = "";
    [JsonIgnore]
    public ImageSource? Thumbnail => Uri.TryCreate(ThumbnailUrl, UriKind.Absolute, out var uri) ? new BitmapImage(uri) : null;
}

public sealed class PlaylistItem
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string ThumbnailUrl { get; init; } = "";
    [JsonIgnore]
    public ImageSource? Thumbnail => Uri.TryCreate(ThumbnailUrl, UriKind.Absolute, out var uri) ? new BitmapImage(uri) : null;
}

public sealed class CommentItem
{
    public string Id { get; init; } = "";
    public string Author { get; init; } = "";
    public string Body { get; init; } = "";
    public string PublishedAt { get; init; } = "";
}
