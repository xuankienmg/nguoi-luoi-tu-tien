using System.Text.RegularExpressions;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

namespace VanDao.Online;

/// <summary>Cache file tĩnh của giao diện (wwwroot).
/// Không có Cache-Control thì trình duyệt / WebView2 tự giữ file theo heuristic: sau khi cập nhật, trang có thể chạy
/// main.js cũ cùng dongphu.js mới (tab Động Phủ mở ra trống, 12/2026). HTML/JS/CSS/JSON giờ luôn hỏi lại máy chủ
/// (no-cache + ETag → 304 khi không đổi, gần như không tốn băng thông); ảnh, font, âm thanh giữ cache mặc định.
/// 12/2026: Cloudflare vẫn ép .js/.css thành max-age=14400 (4 giờ) → người chơi chạy craft.js cũ ("undefined Phẩm",
/// luyện đan báo Viên mãn ở Thánh Phẩm). index.html (không bị ép) giờ gắn ?v=&lt;dấu file&gt; vào mọi js/css nội bộ:
/// đổi file là đổi URL, cache cũ không dùng được nữa.</summary>
public static partial class StaticCache
{
    private static readonly HashSet<string> Revalidate = new(StringComparer.OrdinalIgnoreCase) { ".html", ".htm", ".js", ".mjs", ".css", ".json" };

    public static bool MustRevalidate(string path) => Revalidate.Contains(Path.GetExtension(path));

    public static StaticFileOptions Options() => new()
    {
        OnPrepareResponse = ctx =>
        {
            if (MustRevalidate(ctx.File.Name)) ctx.Context.Response.Headers.CacheControl = "no-cache";
        },
    };

    [GeneratedRegex("""(?<attr>\b(?:src|href)=")(?<path>(?:js|css)/[^"?#]+\.(?:js|css))(?=")""")]
    private static partial Regex LocalAsset();

    /// <summary>Gắn ?v= (dấu thời gian sửa + kích thước file) vào js/css nội bộ của trang; file không tồn tại thì giữ nguyên.</summary>
    public static string StampAssets(string html, IFileProvider files) => LocalAsset().Replace(html, m =>
    {
        var f = files.GetFileInfo(m.Groups["path"].Value);
        return f.Exists ? $"{m.Groups["attr"].Value}{m.Groups["path"].Value}?v={f.LastModified.UtcTicks ^ f.Length:x}" : m.Value;
    });

    private static (DateTimeOffset At, string Html)? _index;

    /// <summary>Trả index.html đã gắn ?v= cho "/" và "/index.html" (đặt trước UseDefaultFiles). Tính lại khi file đổi.</summary>
    public static void UseVersionedIndex(this IApplicationBuilder app, IFileProvider files) => app.Use(async (ctx, next) =>
    {
        var path = ctx.Request.Path.Value;
        if ((HttpMethods.IsGet(ctx.Request.Method) || HttpMethods.IsHead(ctx.Request.Method)) && path is "/" or "/index.html"
            && files.GetFileInfo("index.html") is { Exists: true } index)
        {
            var assets = files.GetDirectoryContents("js").Concat(files.GetDirectoryContents("css")).Select(f => f.LastModified).DefaultIfEmpty();
            var stamp = new[] { index.LastModified }.Concat(assets).Max();
            if (_index is not { } cached || cached.At != stamp)
            {
                using var reader = new StreamReader(index.CreateReadStream());
                _index = cached = (stamp, StampAssets(await reader.ReadToEndAsync(), files));
            }
            ctx.Response.ContentType = "text/html; charset=utf-8";
            ctx.Response.Headers.CacheControl = "no-cache";
            if (HttpMethods.IsGet(ctx.Request.Method)) await ctx.Response.WriteAsync(cached.Html);
            return;
        }
        await next();
    });
}
