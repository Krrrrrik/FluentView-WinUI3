using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentView.Models;
using FluentView.Services;
namespace FluentView.ViewModels;
public partial class LibraryViewModel : ObservableObject
{
    private readonly YouTubeService _service;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string pageTitle = "发现";
    [ObservableProperty] private string error = "";
    public ObservableCollection<VideoItem> Videos { get; } = new();
    public LibraryViewModel(YouTubeService service) => _service=service;
    public async Task LoadAsync(string title, Func<Task<List<VideoItem>>> load)
    {
        PageTitle=title; IsBusy=true; Error=""; Videos.Clear();
        try { foreach(var item in await load()) Videos.Add(item); }
        catch(Exception e) { Error=e.Message; }
        finally { IsBusy=false; }
    }
    public Task SearchAsync(string q) => LoadAsync("搜索："+q,()=>_service.SearchAsync(q));
    public Task PopularAsync() => LoadAsync("热门视频",_service.PopularAsync);
    public Task LikedAsync() => LoadAsync("喜欢的视频",_service.LikedAsync);
}