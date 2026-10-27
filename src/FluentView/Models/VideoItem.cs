using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace FluentView.Models;

public sealed class VideoItem : ObservableObject
{
    private double _cardWidth = 296;
    private double _thumbnailHeight = 166.5;
    public double CardWidth { get => _cardWidth; set => SetProperty(ref _cardWidth, value); }
    public double ThumbnailHeight { get => _thumbnailHeight; set => SetProperty(ref _thumbnailHeight, value); }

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
