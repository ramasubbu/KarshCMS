using KarshCMS.Core.Engine;
using KarshCMS.Core.Products;

namespace BlazorAppVideoPlayer.Data;

/// <summary>The videos of this site, kept in the Video Player module's list.</summary>
public sealed class VideosData(ProductAccount account)
{
    private List<Models.Video>? _videos;
    public async Task<List<Models.Video>> AllAsync()
    {
        if (_videos != null) return _videos;
        static string Kind(string link) => link.Split('?')[0].ToLowerInvariant() is var l && l.EndsWith(".webm") ? "video/webm" : l.EndsWith(".ogv") ? "video/ogg" : "video/mp4";
        var rows = await account.Site.Db.Query("SELECT * FROM {vplay_videos} ORDER BY [id]");
        var links = (await account.Site.Db.Query("SELECT * FROM {vplay_video_links} ORDER BY [size]")).ToLookup(r => r.L("parent_id"));
        var texts = (await account.Site.Db.Query("SELECT * FROM {vplay_video_subtitles} ORDER BY [id]")).ToLookup(r => r.L("parent_id"));
        return _videos = rows.Select(r =>
        {
            var own = links[r.L("id")].Select(l => new Models.Video.VideoLink(l.S("kind") is { Length: > 0 } k ? k : Kind(l.S("link")), (int)l.L("size"), l.S("link"))).ToList();
            if (own.Count == 0 && r.S("video") != "") own.Add(new(Kind(r.S("video")), 720, r.S("video")));
            return new Models.Video { Id = (int)r.L("id"), Title = r.S("name"), About = r.S("about"), PosterLink = r.S("poster"), Links = own.ToArray(), Subtitles = texts[r.L("id")].Select(t => new Models.Video.Subtitle(t.S("name"), t.S("language_code"), t.S("link"))).ToArray() };
        }).ToList();
    }
}
