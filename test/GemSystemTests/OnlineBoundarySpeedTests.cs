using VanDao.Online;

namespace GemSystemTests;

/// <summary>Tốc độ online (11/2026): GET chat hỏi liên tục không giữ khóa tài khoản.</summary>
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
}
