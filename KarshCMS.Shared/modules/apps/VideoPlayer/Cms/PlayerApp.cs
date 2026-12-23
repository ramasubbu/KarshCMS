using KarshCMS.Core.Products;
using Microsoft.Extensions.DependencyInjection;

namespace BlazorAppVideoPlayer.Cms;

/// <summary>Video Player as a product of KarshCMS.</summary>
public sealed class PlayerApp : ProductApp
{
    public static readonly PlayerApp One = new();
    public override string Module => "video_player";
    public override string Title => "Video Player";
    public override bool Public => true;
    public override Type WebRoot => typeof(PlayerWeb);
    public override Type Pages => typeof(PlayerPages);
    public override string Icon => "_content/BlazorAppVideoPlayer/images/karsh-technology-logo.svg";
    public override string[] Styles => ["_content/BlazorAppVideoPlayer/css/bootstrap/bootstrap.min.css", "_content/BlazorAppVideoPlayer/css/site.css", "_content/BlazorAppVideoPlayer/plyr-3.7.8/plyr.css"];
    public override string[] Scripts => ["_content/BlazorAppVideoPlayer/plyr-3.7.8/plyr.js"];

    public override Task Start(IServiceProvider services, ProductAccount account) => Task.CompletedTask;

    public override void Services(IServiceCollection s)
    {
        s.AddScoped<Data.VideosData>();
    }
}
