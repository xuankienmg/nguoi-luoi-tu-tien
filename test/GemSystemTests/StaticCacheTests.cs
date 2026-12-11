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

    [Fact]
    public void IndexStampsLocalScriptsAndStylesWithFileVersion()
    {
        // 12/2026: Cloudflare ép js/css max-age 4 giờ → người chơi chạy craft.js cũ; URL đổi theo file thì không dính cache cũ.
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(dir.FullName, "js"));
            Directory.CreateDirectory(Path.Combine(dir.FullName, "css"));
            File.WriteAllText(Path.Combine(dir.FullName, "js", "craft.js"), "a");
            File.WriteAllText(Path.Combine(dir.FullName, "css", "base.css"), "b");
            using var files = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(dir.FullName);
            const string html = """<link rel="stylesheet" href="css/base.css"><script src="js/craft.js"></script><script src="js/missing.js"></script><img src="img/a.png"><script src="https://x.com/js/a.js"></script>""";
            var first = StaticCache.StampAssets(html, files);
            Assert.Matches("""href="css/base\.css\?v=[0-9a-f]+" """.TrimEnd(), first);
            Assert.Matches("""src="js/craft\.js\?v=[0-9a-f]+" """.TrimEnd(), first);
            Assert.Contains("""src="js/missing.js" """.TrimEnd(), first);
            Assert.Contains("""src="img/a.png" """.TrimEnd(), first);
            Assert.Contains("""src="https://x.com/js/a.js" """.TrimEnd(), first);

            File.WriteAllText(Path.Combine(dir.FullName, "js", "craft.js"), "changed");   // cập nhật file → URL mới
            File.SetLastWriteTimeUtc(Path.Combine(dir.FullName, "js", "craft.js"), DateTime.UtcNow.AddMinutes(5));
            using var files2 = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(dir.FullName);
            Assert.NotEqual(first, StaticCache.StampAssets(html, files2));
        }
        finally { dir.Delete(true); }
    }
}
