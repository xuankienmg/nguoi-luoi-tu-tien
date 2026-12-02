using VanDao.Online;

namespace GemSystemTests;

/// <summary>Tốc độ online (11/2026): GET chat hỏi liên tục không giữ khóa tài khoản; giới hạn lệnh/giây đếm trong RAM.</summary>
public class OnlineBoundarySpeedTests
{
    private const string Id = "52a624ac-e1bc-4939-af4b-4b769918f811";

    [Theory]
    [InlineData("GET", "/api/players/" + Id + "/chat", true)]
    [InlineData("GET", "/api/players/" + Id + "/sect/chat", true)]
    [InlineData("GET", "/api/players/" + Id + "/sect/chat/", true)]
    [InlineData("POST", "/api/players/" + Id + "/chat", false)]        // gửi chat: vẫn khóa
    [InlineData("POST", "/api/players/" + Id + "/sect/chat", false)]
    [InlineData("GET", "/api/players/" + Id, false)]                   // đồng bộ trạng thái: có tick + lưu
    [InlineData("GET", "/api/players/" + Id + "/sect", false)]         // trang tông có thể tạo dòng thành viên
    [InlineData("GET", "/api/players/not-a-guid/chat", false)]
    public void OnlyReadOnlyChatPollsSkipTheAccountLock(string method, string path, bool free) =>
        Assert.Equal(free, OnlineBoundary.LockFree(method, path));

    [Fact]
    public void RateLimitAllowsTenPerSecondPerAccount()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        for (var i = 0; i < OnlineBoundary.MaxPerSecond; i++) Assert.False(OnlineBoundary.RateLimited(a, 1000 + i));
        Assert.True(OnlineBoundary.RateLimited(a, 1500));
        Assert.False(OnlineBoundary.RateLimited(b, 1500));                 // tài khoản khác không ảnh hưởng
        Assert.False(OnlineBoundary.RateLimited(a, 2000));                 // lệnh đầu đã quá 1 giây
    }
}
