using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace VanDao.Desktop;

/// <summary>Dùng chung một môi trường WebView2 để dải game và bảng chia sẻ cùng tu sĩ (localStorage).</summary>
internal static class WebHost
{
    private static Task<CoreWebView2Environment>? _env;
    // phiên online lưu mã hoá (DPAPI) nếu người chơi chọn "Ghi nhớ đăng nhập"; mở lại game không phải đăng nhập lại
    // Launcher đăng nhập mà không ghi nhớ: phiên dùng một lần, đọc xong xoá ngay
    private static readonly string? _rememberedSession = OnlineSessionStore.Default.Load();
    private static string? _onlineSession = _rememberedSession ?? OnlineSessionStore.Handoff.Take();
    private static bool _rememberSession = _rememberedSession is not null;
    private static event Action? OnlineSessionChanged;

    /// <summary>Có phiên online đang dùng (để hiện mục "Đăng xuất online" trong menu).</summary>
    public static bool HasOnlineSession => _onlineSession is not null;

    public static Task<CoreWebView2Environment> Environment =>
        _env ??= CoreWebView2Environment.CreateAsync(null, Path.Combine(AppPaths.DataDir, "WebView2"));

    private static Task? _cacheCheck;
    /// <summary>Đổi phiên bản game thì xóa cache đĩa của WebView2 (giữ localStorage, cookie, phiên đăng nhập) một lần,
    /// để trang không chạy lẫn js/css bản cũ còn trong cache (tab Động Phủ trống sau bản 0.16.0).</summary>
    private static Task ClearStaleCacheAsync(CoreWebView2 core) => _cacheCheck ??= ClearIfNewVersion(core);   // gọi trên luồng UI (API WebView2)
    private static async Task ClearIfNewVersion(CoreWebView2 core)
    {
        var mark = Path.Combine(AppPaths.DataDir, "webview-cache-version");
        var seen = File.Exists(mark) ? File.ReadAllText(mark).Trim() : "";
        if (seen == VanDao.Game.AppVersion.Current) return;
        try
        {
            await core.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache);
            File.WriteAllText(mark, VanDao.Game.AppVersion.Current);
        }
        catch (Exception e) { Debug.WriteLine($"Không xóa được cache WebView2: {e.Message}"); }
    }

    /// <summary>Khởi tạo WebView2, nhận tin nhắn {type: ...} từ trang và mở link ngoài bằng trình duyệt.</summary>
    public static async Task InitAsync(WebView2 web, Action<string, JsonElement> onMessage, string? trustedUrl = null)
    {
        await web.EnsureCoreWebView2Async(await Environment);
        await ClearStaleCacheAsync(web.CoreWebView2);   // trước khi nạp trang
        var s = web.CoreWebView2.Settings;
        s.IsStatusBarEnabled = false;
        s.IsZoomControlEnabled = false;
        s.AreBrowserAcceleratorKeysEnabled = false;
        var trusted = trustedUrl is null ? null : new Uri(trustedUrl).GetLeftPart(UriPartial.Authority);
        void SendSession() {
            if(web.IsDisposed || web.CoreWebView2 is null)return;
            if(web.Source is null || !web.Source.GetLeftPart(UriPartial.Authority).Equals(trusted,StringComparison.OrdinalIgnoreCase))return;
            object? session=_onlineSession is null?null:JsonSerializer.Deserialize<JsonElement>(_onlineSession);
            web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new{type="online-session",session}));
        }
        if(trusted is not null){
            await web.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync("""
            window.__nativeSession = new Promise(resolve => {
              window.chrome.webview.addEventListener('message', event => {
                if(event.data?.type !== 'online-session')return;
                const before=!!sessionStorage.getItem('van-dao-online-session'), session=event.data.session;
                if(session)sessionStorage.setItem('van-dao-online-session',JSON.stringify(session));
                else sessionStorage.removeItem('van-dao-online-session');
                if(typeof onlineSession!=='undefined')onlineSession.session=session;
                resolve();
                if(before!==!!session && !location.pathname.includes('online-login'))location.reload();
              });
              window.chrome.webview.postMessage({type:'online-session-request'});
            });
            """);
            OnlineSessionChanged+=SendSession;
            web.Disposed+=(_,_)=>OnlineSessionChanged-=SendSession;
        }
        web.CoreWebView2.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            Process.Start(new ProcessStartInfo(e.Uri) { UseShellExecute = true });
        };
        web.CoreWebView2.WebMessageReceived += (_, e) =>
        {
            try
            {
                using var doc = JsonDocument.Parse(e.WebMessageAsJson);
                var root = doc.RootElement;
                if(trusted is not null && Uri.TryCreate(e.Source,UriKind.Absolute,out var source)
                    && source.GetLeftPart(UriPartial.Authority).Equals(trusted,StringComparison.OrdinalIgnoreCase)
                    && root.TryGetProperty("type",out var nativeType)){
                    var type=nativeType.GetString();
                    if(type=="online-session-request"){SendSession();return;}
                    if(type=="online-google"){onMessage(type,root.Clone());return;}
                    if(type is "online-authenticated" or "online-session-update"){
                        if(root.TryGetProperty("session",out var session)){
                            if(type=="online-authenticated")
                                _rememberSession=!(root.TryGetProperty("remember",out var remember)&&remember.ValueKind==JsonValueKind.False);
                            if(session.ValueKind==JsonValueKind.Null)_onlineSession=null;
                            else if(session.TryGetProperty("access_token",out var access)&&access.GetString()?.Length is > 0 and < 8192)
                                _onlineSession=session.GetRawText();
                            if(_onlineSession is not null&&_rememberSession)OnlineSessionStore.Default.Save(_onlineSession);
                            else OnlineSessionStore.Default.Clear();
                            OnlineSessionChanged?.Invoke();
                        }
                    }
                }
                if (root.TryGetProperty("type", out var t) && t.GetString()!="online-google") onMessage(t.GetString() ?? "", root.Clone());
            }
            catch (JsonException) { }
        };
    }

    /// <summary>Đăng xuất online từ menu game: báo backend thu hồi phiên (nếu kết nối được) rồi xoá phiên đang dùng
    /// và mọi file phiên trên máy, để Launcher mở ra ở trạng thái chưa đăng nhập.</summary>
    public static async Task SignOutAsync(string serverUrl)
    {
        string? token = null;
        try { if (_onlineSession is not null) token = JsonDocument.Parse(_onlineSession).RootElement.GetProperty("access_token").GetString(); }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { }
        if (!string.IsNullOrEmpty(token))
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                using var req = new HttpRequestMessage(HttpMethod.Post, serverUrl.TrimEnd('/') + "/api/session/logout");
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                using var _ = await http.SendAsync(req);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { }   // máy chủ lỗi vẫn xoá phiên trên máy
        }
        _onlineSession = null;
        _rememberSession = false;
        OnlineSessionStore.Default.Clear();
        OnlineSessionStore.Handoff.Clear();
    }

    public static Task SyncAsync(WebView2 web) =>
        web.CoreWebView2 is null ? Task.CompletedTask : web.ExecuteScriptAsync("window.sync && window.sync()");
}
