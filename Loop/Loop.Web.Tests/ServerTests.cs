using System.Net;
using System.Net.Http.Json;
using Loop.Web.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Loop.Web.Tests;

public class ServerTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;
    public ServerTests(TestApp app) => _app = app;

    [Fact]
    public async Task Health_needs_no_sign_in_and_shows_only_name_and_version()
    {
        HttpResponseMessage r = await _app.NewClient().GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        string body = await r.Content.ReadAsStringAsync();
        Assert.Contains("\"app\":\"Loop\"", body);
        Assert.DoesNotContain("connection", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Video_download_requires_sign_in()
    {
        HttpResponseMessage r = await _app.NewClient().GetAsync("/media/1");
        // Portal redirect to login, or 401 for a phone: never the file
        Assert.True(r.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Legacy_upload_folder_is_not_public()
    {
        HttpResponseMessage r = await _app.NewClient().GetAsync("/uploads/anything.mp4");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    public async Task Legacy_token_with_wrong_password_gets_same_message_for_unknown_email()
    {
        HttpClient c = _app.NewClient();
        HttpResponseMessage r = await c.PostAsJsonAsync("/Account/Token", new { Email = "nobody@example.com", Password = "wrong-password" });
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        Assert.Contains("That email or password isn't right", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public void Throttle_waits_after_five_wrong_tries_and_clears_on_success()
    {
        LoginThrottle t = new(TimeProvider.System);
        for (int i = 0; i < 4; i++) t.Fail("a@b.com", "1.1.1.1");
        Assert.Equal(TimeSpan.Zero, t.RetryAfter("a@b.com", "1.1.1.1"));
        t.Fail("a@b.com", "1.1.1.1");
        Assert.True(t.RetryAfter("a@b.com", "1.1.1.1") > TimeSpan.Zero);
        // a different address is still held back for the same account
        Assert.True(t.RetryAfter("A@B.com", "2.2.2.2") > TimeSpan.Zero);
        t.Succeed("a@b.com", "9.9.9.9");
        Assert.Equal(TimeSpan.Zero, t.RetryAfter("a@b.com", "9.9.9.9"));
    }

    [Fact]
    public async Task Setup_page_opens_on_an_empty_server_and_closes_once_an_account_exists()
    {
        TestApp app = new();
        HttpClient c = app.NewClient();
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/Account/Setup")).StatusCode);
        // an empty server sends the login page to setup
        Assert.Equal(HttpStatusCode.Redirect, (await c.GetAsync("/Account/Login")).StatusCode);

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Loop.Web.Data.ApplicationDbContext>();
            db.Users.Add(new Loop.Web.Entities.User { Name = "A", Email = "a@b.com", Password = "x", Role = "Owner", CreatedOn = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/Account/Setup")).StatusCode);
    }
}
