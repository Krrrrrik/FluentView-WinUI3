using System.Collections.ObjectModel;
using System.Diagnostics;
using FluentView.Models;
using FluentView.Services;
using FluentView.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FluentView;

public sealed partial class MainWindow : Window
{
    private readonly YouTubeService _youtube = App.Services.GetRequiredService<YouTubeService>();
    private readonly SettingsService _settings = App.Services.GetRequiredService<SettingsService>();
    private readonly GoogleAuthService _auth = App.Services.GetRequiredService<GoogleAuthService>();
    private readonly HistoryService _history = App.Services.GetRequiredService<HistoryService>();
    private readonly LibraryViewModel _vm;
    private readonly ObservableCollection<VideoItem> _related = new();
    private VideoItem? _current;
    private List<ChannelItem> _channels = new();
    private List<PlaylistItem> _playlists = new();
    private bool _catalogUpdating;
    private string _currentSection = "popular";
    private double _lastCardViewport = -1;
    private double _cardCellWidth = 312;
    private double _cardCellHeight = 264;
    private double _cardImageHeight = 166.5;
    private const double CardGap = 16;

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBarDragRegion);
        SystemBackdrop = new MicaBackdrop();
        _vm = new LibraryViewModel(_youtube);
        VideoGrid.ItemsSource = _vm.Videos;
        _vm.Videos.CollectionChanged += (_, args) =>
        {
            if (args.NewItems is not null)
                foreach (var video in args.NewItems.OfType<VideoItem>())
                    ApplyCardMetrics(video);
        };
        RelatedList.ItemsSource = _related;
        _vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(_vm.IsBusy)) Loading.IsActive = _vm.IsBusy;
            if (args.PropertyName == nameof(_vm.Error))
            {
                ErrorBar.IsOpen = !string.IsNullOrWhiteSpace(_vm.Error);
                ErrorBar.Message = _vm.Error;
            }
            if (args.PropertyName == nameof(_vm.PageTitle)) PageHeading.Text = _vm.PageTitle;
            if (args.PropertyName == nameof(_vm.IsBusy) && !_vm.IsBusy)
                EmptyState.Visibility = _vm.Videos.Count == 0 && string.IsNullOrWhiteSpace(_vm.Error)
                    ? Visibility.Visible : Visibility.Collapsed;
        };
        ApiKeyInput.Password = _settings.Value.ApiKey;
        ClientIdInput.Text = _settings.Value.OAuthClientId;
        ClientSecretInput.Password = _settings.GetOAuthClientSecret();
        RegionInput.Text = _settings.Value.Region;
        AuthButton.Content = _auth.IsSignedIn ? "Google 已连接" : "登录 Google";
        ThemeSelection.SelectedIndex = _settings.Value.Theme switch
        {
            "Light" => 1,
            "Dark" => 2,
            _ => 0
        };
        ApplyTheme();
        Nav.SelectedItem = Nav.MenuItems[0];
    }

    private void VideoGrid_Loaded(object sender, RoutedEventArgs e) =>
        UpdateVideoGridMetrics(VideoGrid.ActualWidth);

    private void VideoGrid_SizeChanged(object sender, SizeChangedEventArgs e) =>
        UpdateVideoGridMetrics(e.NewSize.Width);

    // All row cells share one computed height. GridView retains virtualized ItemsWrapGrid.
    private void UpdateVideoGridMetrics(double viewport)
    {
        if (double.IsNaN(viewport) || viewport <= 1) return;
        int columns = Math.Max(1, (int)Math.Floor((viewport + CardGap) / (270 + CardGap)));
        double cellWidth = Math.Floor(viewport / columns);
        if (Math.Abs(_lastCardViewport - viewport) < 1.0 && Math.Abs(_cardCellWidth - cellWidth) < 1.0) return;
        _lastCardViewport = viewport;
        _cardCellWidth = cellWidth;
        double contentWidth = Math.Max(130, cellWidth - CardGap);
        _cardImageHeight = Math.Round(contentWidth * 9.0 / 16.0, 2);
        _cardCellHeight = _cardImageHeight + 90; // title 40 + channel 18 + gaps 16 + item bottom 16
        foreach (var video in _vm.Videos) ApplyCardMetrics(video);
        if (FindWrapGrid(VideoGrid) is ItemsWrapGrid wrap)
        {
            wrap.ItemWidth = cellWidth;
            wrap.ItemHeight = _cardCellHeight;
        }
    }

    private void ApplyCardMetrics(VideoItem video)
    {
        video.CardWidth = Math.Max(130, _cardCellWidth - CardGap);
        video.ThumbnailHeight = _cardImageHeight;
    }

    private static ItemsWrapGrid? FindWrapGrid(DependencyObject parent)
    {
        if (parent is ItemsWrapGrid panel) return panel;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var result = FindWrapGrid(VisualTreeHelper.GetChild(parent, i));
            if (result is not null) return result;
        }
        return null;
    }

    private void ApplyTheme()
    {
        AppLayout.RequestedTheme = _settings.Value.Theme switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
    }

    private void Show(string panel)
    {
        if (panel != "player" && PlayerPanel.Visibility == Visibility.Visible)
            Player.Source = new Uri("about:blank");
        LibraryPanel.Visibility = panel == "library" ? Visibility.Visible : Visibility.Collapsed;
        PlayerPanel.Visibility = panel == "player" ? Visibility.Visible : Visibility.Collapsed;
        SettingsPanel.Visibility = panel == "settings" ? Visibility.Visible : Visibility.Collapsed;
        CatalogPanel.Visibility = panel == "catalog" ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item || item.Tag is not string page) return;
        _currentSection = page;
        try
        {
            switch (page)
            {
                case "popular":
                    Show("library"); PageDescription.Text = "正在流行的视频与精彩内容";
                    await _vm.PopularAsync(); break;
                case "liked":
                    Show("library"); PageDescription.Text = "Google 账户中的喜欢的视频";
                    await _vm.LikedAsync(); break;
                case "history":
                    Show("library"); PageDescription.Text = "仅此设备保存的观看记录";
                    await _vm.LoadAsync("本地观看记录", () => Task.FromResult(_history.Read())); break;
                case "settings": Show("settings"); break;
                case "subscriptions":
                    Show("catalog"); CatalogHeading.Text = "频道订阅";
                    _catalogUpdating = true; CatalogList.Items.Clear();
                    _channels = await _youtube.SubscriptionsAsync();
                    foreach (var c in _channels) CatalogList.Items.Add(c.Title);
                    _catalogUpdating = false; break;
                case "playlists":
                    Show("catalog"); CatalogHeading.Text = "播放列表";
                    _catalogUpdating = true; CatalogList.Items.Clear();
                    _playlists = await _youtube.PlaylistsAsync();
                    foreach (var c in _playlists) CatalogList.Items.Add(c.Title);
                    _catalogUpdating = false; break;
            }
        }
        catch (Exception ex)
        {
            _catalogUpdating = false;
            await NotifyAsync("操作失败", ex.Message);
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (PlayerPanel.Visibility == Visibility.Visible && _current != null)
        {
            await PlayVideoAsync(_current);
            return;
        }
        if (LibraryPanel.Visibility == Visibility.Visible && _currentSection == "search")
        {
            await _vm.SearchAsync(SearchBox.Text.Trim());
            return;
        }
        if (_currentSection == "settings") return;
        if (_currentSection == "popular") await _vm.PopularAsync();
        else if (_currentSection == "liked") await _vm.LikedAsync();
        else if (_currentSection == "history")
            await _vm.LoadAsync("本地观看记录", () => Task.FromResult(_history.Read()));
        else if (_currentSection == "subscriptions")
        {
            try
            {
                _catalogUpdating = true;
                CatalogList.Items.Clear();
                _channels = await _youtube.SubscriptionsAsync();
                foreach (var channel in _channels) CatalogList.Items.Add(channel.Title);
            }
            catch (Exception ex) { await NotifyAsync("刷新失败", ex.Message); }
            finally { _catalogUpdating = false; }
        }
        else if (_currentSection == "playlists")
        {
            try
            {
                _catalogUpdating = true;
                CatalogList.Items.Clear();
                _playlists = await _youtube.PlaylistsAsync();
                foreach (var playlist in _playlists) CatalogList.Items.Add(playlist.Title);
            }
            catch (Exception ex) { await NotifyAsync("刷新失败", ex.Message); }
            finally { _catalogUpdating = false; }
        }
    }

    private async void CatalogList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_catalogUpdating || CatalogList.SelectedIndex < 0) return;
        int idx = CatalogList.SelectedIndex;
        try
        {
            if (_currentSection == "playlists" && idx < _playlists.Count)
            {
                Show("library"); PageDescription.Text = "播放列表中的视频";
                await _vm.LoadAsync(_playlists[idx].Title, () => _youtube.PlaylistVideosAsync(_playlists[idx].Id));
            }
            else if (_currentSection == "subscriptions" && idx < _channels.Count)
            {
                Show("library"); PageDescription.Text = "该频道最近发布的视频";
                await _vm.LoadAsync(_channels[idx].Title, () => _youtube.ChannelUploadsAsync(_channels[idx].Id));
            }
        }
        catch (Exception ex) { await NotifyAsync("操作失败", ex.Message); }
    }

    private async void SearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        string query = sender.Text.Trim();
        if (string.IsNullOrEmpty(query)) return;
        _currentSection = "search";
        Show("library"); PageDescription.Text = $"关于「{query}」的搜索结果";
        await _vm.SearchAsync(query);
    }

    private async void VideoGrid_ItemClick(object sender, ItemClickEventArgs args)
    {
        if (args.ClickedItem is VideoItem video) await PlayVideoAsync(video);
    }

    private async void RelatedList_ItemClick(object sender, ItemClickEventArgs args)
    {
        if (args.ClickedItem is VideoItem video) await PlayVideoAsync(video);
    }

    private async Task PlayVideoAsync(VideoItem video)
    {
        if (string.IsNullOrWhiteSpace(video.Id)) return;
        _current = video;
        NowTitle.Text = video.Title;
        NowChannel.Text = video.ChannelTitle;
        CommentInput.Text = "";
        _related.Clear();
        Comments.Children.Clear();
        Show("player");
        // Keep the official player intact, with no overlay or DOM scraping.
        Player.Source = new Uri("https://www.youtube.com/embed/" + Uri.EscapeDataString(video.Id)
            + "?autoplay=1&playsinline=1&enablejsapi=1");
        _ = _history.AddAsync(video);
        _ = LoadCommentsAsync(video.Id);
        _ = LoadRelatedAsync(video.Id, video.ChannelId);
        await Task.CompletedTask;
    }

    private async Task LoadCommentsAsync(string videoId)
    {
        try
        {
            var entries = await _youtube.CommentsAsync(videoId);
            if (_current?.Id != videoId) return;
            foreach (var entry in entries)
            {
                var stack = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8, 0, 10) };
                stack.Children.Add(new TextBlock { Text = entry.Author, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
                stack.Children.Add(new TextBlock
                {
                    Text = System.Net.WebUtility.HtmlDecode(
                        System.Text.RegularExpressions.Regex.Replace(entry.Body, "<[^>]*>", "")),
                    TextWrapping = TextWrapping.Wrap
                });
                Comments.Children.Add(stack);
            }
        }
        catch (Exception ex)
        {
            if (_current?.Id == videoId)
                Comments.Children.Add(new TextBlock { Text = "评论不可用：" + ex.Message, TextWrapping = TextWrapping.Wrap });
        }
    }

    private async Task LoadRelatedAsync(string videoId, string channelId)
    {
        if (string.IsNullOrWhiteSpace(channelId)) return;
        RelatedLoading.IsActive = true;
        try
        {
            var videos = await _youtube.ChannelUploadsAsync(channelId);
            if (_current?.Id != videoId) return;
            foreach (var video in videos.Where(v => v.Id != videoId).Take(12)) _related.Add(video);
        }
        catch { /* Related videos are optional; playback must remain available. */ }
        finally { if (_current?.Id == videoId) RelatedLoading.IsActive = false; }
    }

    private void Back_Click(object sender, RoutedEventArgs args)
    {
        Show("library");
    }

    private async void AuthButton_Click(object sender, RoutedEventArgs e)
    {
        AuthButton.IsEnabled = false;
        try
        {
            if (_auth.IsSignedIn)
            {
                var dialog = new ContentDialog
                {
                    Title = "Google 账户", Content = "退出当前账户？",
                    PrimaryButtonText = "退出登录", CloseButtonText = "取消", XamlRoot = AppLayout.XamlRoot
                };
                if (await dialog.ShowAsync() == ContentDialogResult.Primary)
                {
                    _auth.SignOut(); AuthButton.Content = "登录 Google";
                }
            }
            else
            {
                await _auth.SignInAsync();
                AuthButton.Content = "Google 已连接";
                await NotifyAsync("授权成功", "YouTube 账户权限已连接。可以访问已授权的订阅、点赞和播放列表。 ");
                if (LibraryPanel.Visibility == Visibility.Visible && _currentSection == "popular") await _vm.PopularAsync();
            }
        }
        catch (Exception ex) { await NotifyAsync("授权失败", ex.Message); }
        finally { AuthButton.IsEnabled = true; }
    }

    private async void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        _settings.Value.ApiKey = ApiKeyInput.Password.Trim();
        _settings.Value.OAuthClientId = ClientIdInput.Text.Trim();
        _settings.SetOAuthClientSecret(ClientSecretInput.Password.Trim());
        _settings.Value.Region = string.IsNullOrWhiteSpace(RegionInput.Text) ? "US" : RegionInput.Text.Trim().ToUpperInvariant();
        await _settings.SaveAsync();
        await NotifyAsync("已保存", "设置已写入本地。Google 登录需要首先在 Google Cloud 创建桌面 OAuth 客户端。 ");
    }

    private async void ThemeSelection_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeSelection.SelectedItem is not ComboBoxItem item || item.Tag is not string theme) return;
        _settings.Value.Theme = theme;
        ApplyTheme();
        await _settings.SaveAsync();
    }

    private async void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        _history.Clear(); await NotifyAsync("已清空", "本地观看记录已清除。");
    }

    private async void Like_Click(object sender, RoutedEventArgs e)
    {
        if (_current != null) try
        {
            await _youtube.LikeAsync(_current.Id);
            await NotifyAsync("已点赞", _current.Title);
        }
        catch (Exception ex) { await NotifyAsync("操作失败", ex.Message); }
    }

    private async void Subscribe_Click(object sender, RoutedEventArgs e)
    {
        if (_current != null) try
        {
            await _youtube.SubscribeAsync(_current.ChannelId);
            await NotifyAsync("已订阅", _current.ChannelTitle);
        }
        catch (Exception ex) { await NotifyAsync("操作失败", ex.Message); }
    }

    private async void PostComment_Click(object sender, RoutedEventArgs e)
    {
        string text = CommentInput.Text.Trim();
        if (_current == null || text.Length == 0) return;
        try
        {
            await _youtube.PostCommentAsync(_current.Id, text);
            CommentInput.Text = "";
            await NotifyAsync("已发送", "评论可能需要审核后才会展示。 ");
        }
        catch (Exception ex) { await NotifyAsync("发送失败", ex.Message); }
    }

    private void OpenBrowser_Click(object sender, RoutedEventArgs e)
    {
        if (_current != null)
            Process.Start(new ProcessStartInfo("https://www.youtube.com/watch?v=" + Uri.EscapeDataString(_current.Id))
            { UseShellExecute = true });
    }

    private async Task NotifyAsync(string title, string message)
    {
        var dialog = new ContentDialog
        {
            Title = title, Content = message, CloseButtonText = "确定", XamlRoot = AppLayout.XamlRoot
        };
        await dialog.ShowAsync();
    }
}
