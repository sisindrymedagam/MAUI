using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Loop.Web.Entities;
using Loop.Web.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Loop.Web.Tests;

public class ApiTests
{
    // The family time zone is Asia/Kolkata; the server decides what "today" is
    private static string Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")).DateTime).ToString("yyyy-MM-dd");
    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Signed_out_callers_get_401_on_every_v1_endpoint()
    {
        using TestApp app = new();
        HttpClient c = app.NewClient();
        foreach (string url in new[] { "/api/v1/children", "/api/v1/sync", "/api/v1/auth/verify-password" })
        {
            HttpResponseMessage r = url.EndsWith("verify-password") ? await c.PostAsJsonAsync(url, new { password = "x" }) : await c.GetAsync(url);
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PutAsJsonAsync("/api/v1/usage", new { childId = 1, date = Today, loopSeconds = 1, learnSeconds = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PutAsJsonAsync("/api/v1/progress", new { childId = 1, lessonId = 1, lastStep = 1, finished = false })).StatusCode);
    }

    [Fact]
    public async Task Family_A_cannot_read_change_or_guess_anything_in_family_B()
    {
        using TestApp app = new();
        await app.SeedFamily("a@x.com");
        (int _, int famB) = await app.SeedFamily("b@x.com");
        int childB = await app.WithDb(async db => { var c = new Child { FamilyId = famB, Nickname = "Bee", AgeGroup = "5-8" }; db.Children.Add(c); await db.SaveChangesAsync(); return c.Id; });
        int videoB = await app.WithDb(async db =>
        {
            var s = new Short { FamilyId = famB, Name = "b", URL = "private", FileKey = "b.mp4", Status = VideoStatus.Ready, Type = "video/mp4" };
            db.Shorts.Add(s); await db.SaveChangesAsync();
            File.WriteAllText(Path.Combine(app.StoragePath, "b.mp4"), "x");
            return s.Id;
        });
        var (a, _) = await app.PhoneLogin("a@x.com");

        Assert.Equal(HttpStatusCode.NotFound, (await a.PutAsJsonAsync($"/api/v1/children/{childB}", new { nickname = "Hacked", ageGroup = "5-8" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.PutAsJsonAsync($"/api/v1/children/{childB}/limits", new { learnMinutes = 10 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.PutAsJsonAsync("/api/v1/usage", new { childId = childB, date = Today, loopSeconds = 5, learnSeconds = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.PutAsJsonAsync("/api/v1/progress", new { childId = childB, lessonId = 1, lastStep = 1, finished = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync($"/media/{videoB}")).StatusCode);
        // and A's own lists show nothing of B
        Assert.Equal(0, (await Json(await a.GetAsync("/api/v1/children"))).GetProperty("children").GetArrayLength());
        Assert.Empty((await Json(await a.GetAsync("/api/v1/sync"))).GetProperty("videos").EnumerateArray());
    }

    [Fact]
    public async Task Refresh_token_used_twice_ends_that_phones_session()
    {
        using TestApp app = new();
        await app.SeedFamily("a@x.com");
        var (phone, t) = await app.PhoneLogin("a@x.com");
        string old = t.GetProperty("refreshToken").GetString()!;

        HttpClient anon = app.NewClient();
        var first = await anon.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = old });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        string fresh = (await Json(first)).GetProperty("refreshToken").GetString()!;

        // The old token comes back: treat it as copied
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = old })).StatusCode);
        // the newest token no longer works either, and the phone's access token is rejected
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = fresh })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.GetAsync("/api/v1/children")).StatusCode);
    }

    [Fact]
    public async Task Changing_the_password_ends_every_session()
    {
        using TestApp app = new();
        (int uid, _) = await app.SeedFamily("a@x.com");
        var (phone, t) = await app.PhoneLogin("a@x.com");
        Assert.Equal(HttpStatusCode.OK, (await phone.GetAsync("/api/v1/children")).StatusCode);

        await app.WithDb(async db => { await PasswordChange.ApplyAsync(db, (await db.Users.FindAsync(uid))!, "a-brand-new-password"); return 0; });

        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.GetAsync("/api/v1/children")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.NewClient().PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = t.GetProperty("refreshToken").GetString() })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.NewClient().PostAsJsonAsync("/api/v1/auth/login", new { email = "a@x.com", password = "a-brand-new-password" })).StatusCode);
    }

    [Fact]
    public async Task A_phone_signed_out_from_the_portal_stops_at_once()
    {
        using TestApp app = new();
        await app.SeedFamily("a@x.com");
        var (phone, t) = await app.PhoneLogin("a@x.com");
        await app.WithDb(async db => { foreach (var d in db.Devices) d.RevokedOn = DateTime.UtcNow; await db.SaveChangesAsync(); return 0; });
        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.GetAsync("/api/v1/children")).StatusCode);
    }

    [Fact]
    public async Task Wrong_email_and_wrong_password_get_the_same_answer_and_five_failures_slow_it_down()
    {
        using TestApp app = new();
        await app.SeedFamily("a@x.com");
        HttpClient c = app.NewClient();
        var wrongPw = await c.PostAsJsonAsync("/api/v1/auth/login", new { email = "a@x.com", password = "nope-nope-nope" });
        var noUser = await c.PostAsJsonAsync("/api/v1/auth/login", new { email = "ghost@x.com", password = "nope-nope-nope" });
        Assert.Equal(await wrongPw.Content.ReadAsStringAsync(), await noUser.Content.ReadAsStringAsync());
        for (int i = 0; i < 4; i++) await c.PostAsJsonAsync("/api/v1/auth/login", new { email = "a@x.com", password = "nope-nope-nope" });
        // even the right password has to wait now
        Assert.Equal(HttpStatusCode.TooManyRequests, (await c.PostAsJsonAsync("/api/v1/auth/login", new { email = "a@x.com", password = "correct-horse-battery" })).StatusCode);
    }

    [Fact]
    public async Task Two_phones_used_by_one_child_share_one_limit()
    {
        using TestApp app = new();
        await app.SeedFamily("a@x.com");
        var (p1, _) = await app.PhoneLogin("a@x.com", device: "One");
        var (p2, _) = await app.PhoneLogin("a@x.com", device: "Two");
        var created = await Json(await p1.PostAsJsonAsync("/api/v1/children", new { nickname = "Kid", ageGroup = "5-8" }));
        int id = created.GetProperty("id").GetInt32();
        Assert.Equal(15, created.GetProperty("loopMinutes").GetInt32());
        Assert.Equal(30, created.GetProperty("learnMinutes").GetInt32());

        await p1.PutAsJsonAsync("/api/v1/usage", new { childId = id, date = Today, loopSeconds = 300, learnSeconds = 60 });
        await p1.PutAsJsonAsync("/api/v1/usage", new { childId = id, date = Today, loopSeconds = 300, learnSeconds = 60 }); // sent twice
        var after = await Json(await p2.PutAsJsonAsync("/api/v1/usage", new { childId = id, date = Today, loopSeconds = 120, learnSeconds = 0 }));
        Assert.Equal(420, after.GetProperty("usedLoopSeconds").GetInt32());
        Assert.Equal(60, after.GetProperty("usedLearnSeconds").GetInt32());
        // phone two sees phone one's minutes in the children list too
        var list = await Json(await p2.GetAsync("/api/v1/children"));
        Assert.Equal(420, list.GetProperty("children")[0].GetProperty("usedLoopSeconds").GetInt32());
        // a made-up date is refused
        Assert.Equal(HttpStatusCode.BadRequest, (await p1.PutAsJsonAsync("/api/v1/usage", new { childId = id, date = DateOnly.Parse(Today).AddDays(5).ToString("yyyy-MM-dd"), loopSeconds = 1, learnSeconds = 1 })).StatusCode);
    }

    [Fact]
    public async Task A_lower_limit_starts_today_and_a_higher_one_tomorrow_by_the_family_clock()
    {
        using TestApp app = new();
        await app.SeedFamily("a@x.com");
        var (p, _) = await app.PhoneLogin("a@x.com");
        int id = (await Json(await p.PostAsJsonAsync("/api/v1/children", new { nickname = "Kid", ageGroup = "5-8" }))).GetProperty("id").GetInt32();

        var lower = await Json(await p.PutAsJsonAsync($"/api/v1/children/{id}/limits", new { loopMinutes = 10, learnMinutes = 20 }));
        Assert.Equal(10, lower.GetProperty("loopMinutes").GetInt32());
        Assert.Equal(20, lower.GetProperty("learnMinutes").GetInt32());

        var higher = await Json(await p.PutAsJsonAsync($"/api/v1/children/{id}/limits", new { loopMinutes = 25, learnMinutes = 45 }));
        Assert.Equal(10, higher.GetProperty("loopMinutes").GetInt32());   // unchanged today
        Assert.Equal(25, higher.GetProperty("pendingLoopMinutes").GetInt32());
        Assert.Equal(45, higher.GetProperty("pendingLearnMinutes").GetInt32());

        app.Time.Now = app.Time.Now.AddDays(1);   // tomorrow, family time
        var tomorrow = (await Json(await p.GetAsync("/api/v1/children"))).GetProperty("children")[0];
        Assert.Equal(25, tomorrow.GetProperty("loopMinutes").GetInt32());
        Assert.Equal(45, tomorrow.GetProperty("learnMinutes").GetInt32());
        // Off, and bad values
        var off = await Json(await p.PutAsJsonAsync($"/api/v1/children/{id}/limits", new { loopOff = true }));
        Assert.Equal(JsonValueKind.Null, off.GetProperty("loopMinutes").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, (await p.PutAsJsonAsync($"/api/v1/children/{id}/limits", new { loopMinutes = 12 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await p.PutAsJsonAsync($"/api/v1/children/{id}/limits", new { learnMinutes = 5 })).StatusCode);
    }

    [Fact]
    public async Task Starting_limits_follow_the_age_group()
    {
        using TestApp app = new();
        await app.SeedFamily("a@x.com");
        var (p, _) = await app.PhoneLogin("a@x.com");
        var little = await Json(await p.PostAsJsonAsync("/api/v1/children", new { nickname = "L", ageGroup = "3-4" }));
        Assert.Equal(JsonValueKind.Null, little.GetProperty("loopMinutes").ValueKind);
        Assert.Equal(15, little.GetProperty("learnMinutes").GetInt32());
        var older = await Json(await p.PostAsJsonAsync("/api/v1/children", new { nickname = "O", ageGroup = "9-12" }));
        Assert.Equal(20, older.GetProperty("loopMinutes").GetInt32());
        Assert.Equal(40, older.GetProperty("learnMinutes").GetInt32());
    }
}
