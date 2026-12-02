using VanDao.Online;

namespace GemSystemTests;

/// <summary>Giao diện (html/js/css/json) luôn hỏi lại máy chủ để bản cập nhật không chạy lẫn file cũ; ảnh/âm thanh vẫn cache.</summary>
public class StaticCacheTests
{
    [Theory]
    [InlineData("index.html", true)]
    [InlineData("main.js", true)]
    [InlineData("dongphu.css", true)]
    [InlineData("release.json", true)]
    [InlineData("linh_thach.png", false)]
    [InlineData("bgm.mp3", false)]
    [InlineData("font.woff2", false)]
    public void RevalidatesOnlyCodeAndPages(string file, bool expected) => Assert.Equal(expected, StaticCache.MustRevalidate(file));
}
