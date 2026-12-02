using Microsoft.AspNetCore.StaticFiles;

namespace VanDao.Online;

/// <summary>Cache file tĩnh của giao diện (wwwroot).
/// Không có Cache-Control thì trình duyệt / WebView2 tự giữ file theo heuristic: sau khi cập nhật, trang có thể chạy
/// main.js cũ cùng dongphu.js mới (tab Động Phủ mở ra trống, 12/2026). HTML/JS/CSS/JSON giờ luôn hỏi lại máy chủ
/// (no-cache + ETag → 304 khi không đổi, gần như không tốn băng thông); ảnh, font, âm thanh giữ cache mặc định.</summary>
public static class StaticCache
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
}
