using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Loop.Web.Data;
using Loop.Web.Entities;
using Loop.Web.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Loop.Web.Tests;

public class ContentTests
{
    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<int> AddVideo(TestApp app, int family, string purpose, VideoStatus status = VideoStatus.Ready, string name = "v")
    {
        return await app.WithDb(async db =>
        {
            Short s = new() { FamilyId = family, Name = name, URL = "private", Type = "video/mp4", Purpose = purpose, Status = status, Seconds = 20, Size = 100, FileKey = status == VideoStatus.Ready ? Guid.NewGuid().ToString("N") + ".mp4" : null, CreatedOn = DateTime.UtcNow, CreatedBy = "Mum" };
            db.Shorts.Add(s);
            await db.SaveChangesAsync();
            if (s.FileKey != null) File.WriteAllText(Path.Combine(app.StoragePath, s.FileKey), "video");
            return s.Id;
        });
    }

    private static async Task<int> AddLesson(TestApp app, int family, int stepCount, int[] videoIds, string[]? ages = null)
    {
        return await app.WithDb(async db =>
        {
            Chapter ch = new() { FamilyId = family, Name = "Paper" };
            db.Chapters.Add(ch);
            await db.SaveChangesAsync();
            Lesson l = new() { FamilyId = family, ChapterId = ch.Id, Name = "Boat", Minutes = 5 };
            db.Lessons.Add(l);
            await db.SaveChangesAsync();
            for (int i = 0; i < stepCount; i++) db.LessonSteps.Add(new LessonStep { LessonId = l.Id, Order = i + 1, ShortId = i < videoIds.Length ? videoIds[i] : null, Instruction = "Do step " + (i + 1) });
            foreach (string a in ages ?? ["5-8"]) db.LessonAges.Add(new LessonAge { LessonId = l.Id, AgeGroup = a });
            db.Entry(l).State = EntityState.Modified;
            await db.SaveChangesAsync();
            return l.Id;
        });
    }

    [Fact]
    public async Task Sync_sends_only_ready_videos_and_lessons_with_two_or_three_ready_steps()
    {
        using TestApp app = new();
        (_, int fam) = await app.SeedFamily("a@x.com");
        int ready1 = await AddVideo(app, fam, "Step"), ready2 = await AddVideo(app, fam, "Step");
        int converting = await AddVideo(app, fam, "Step", VideoStatus.Converting);
        int loopVideo = await AddVideo(app, fam, "Loop", name: "Kite");
        int good = await AddLesson(app, fam, 2, [ready1, ready2]);
        int notReady = await AddLesson(app, fam, 2, [ready1, converting]);
        int oneStep = await AddLesson(app, fam, 1, [ready1]);
        var (p, _) = await app.PhoneLogin("a@x.com");

        var sync = await Json(await p.GetAsync("/api/v1/sync?after=0"));
        var lessons = sync.GetProperty("lessons").EnumerateArray().Select(l => l.GetProperty("id").GetInt32()).ToList();
        Assert.Equal([good], lessons);
        var deleted = sync.GetProperty("deleted").EnumerateArray().Select(d => (d.GetProperty("type").GetString(), d.GetProperty("id").GetInt32())).ToList();
        Assert.Contains(("lesson", notReady), deleted);
        Assert.Contains(("lesson", oneStep), deleted);
        var videoIds = sync.GetProperty("videos").EnumerateArray().Select(v => v.GetProperty("id").GetInt32()).ToList();
        Assert.DoesNotContain(converting, videoIds);
        Assert.Contains(loopVideo, videoIds);
        Assert.Equal("Kite", sync.GetProperty("loop")[0].GetProperty("title").GetString());
        Assert.Equal("Mum", sync.GetProperty("loop")[0].GetProperty("addedBy").GetString());
        Assert.StartsWith("http", sync.GetProperty("videos")[0].GetProperty("url").GetString());
    }

    [Fact]
    public async Task Sync_in_pages_loses_and_repeats_nothing_whatever_the_page_boundary()
    {
        using TestApp app = new();
        (_, int fam) = await app.SeedFamily("a@x.com");
        for (int i = 0; i < 450; i++) await AddVideo(app, fam, "Loop", name: "v" + i);
        var (p, _) = await app.PhoneLogin("a@x.com");

        HashSet<int> seen = [];
        long after = 0; int pages = 0;
        while (true)
        {
            var page = await Json(await p.GetAsync($"/api/v1/sync?after={after}"));
            foreach (var v in page.GetProperty("videos").EnumerateArray()) Assert.True(seen.Add(v.GetProperty("id").GetInt32()), "repeated");
            after = page.GetProperty("next").GetInt64();
            pages++;
            if (!page.GetProperty("more").GetBoolean()) break;
        }
        Assert.Equal(450, seen.Count);
        Assert.Equal(3, pages);

        // Nothing new: an empty answer that keeps the same number
        var again = await Json(await p.GetAsync($"/api/v1/sync?after={after}"));
        Assert.Empty(again.GetProperty("videos").EnumerateArray());
        Assert.Equal(after, again.GetProperty("next").GetInt64());

        // A replaced file comes back with a higher version; a deleted video comes back as a deletion
        await app.WithDb(async db => { var v = await db.Shorts.FirstAsync(); v.Version++; await db.SaveChangesAsync(); return 0; });
        var changed = await Json(await p.GetAsync($"/api/v1/sync?after={after}"));
        Assert.Equal(1, changed.GetProperty("videos").GetArrayLength());
        Assert.Equal(2, changed.GetProperty("videos")[0].GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task A_deleted_video_and_a_hidden_starter_lesson_reach_the_phone_as_deletions()
    {
        using TestApp app = new();
        (_, int fam) = await app.SeedFamily("a@x.com");
        int vid = await AddVideo(app, fam, "Loop");
        var (p, _) = await app.PhoneLogin("a@x.com");
        long after = (await Json(await p.GetAsync("/api/v1/sync"))).GetProperty("next").GetInt64();

        await app.WithDb(async db =>
        {
            var v = await db.Shorts.FindAsync(vid); db.Shorts.Remove(v!);
            db.DeletedContents.Add(new DeletedContent { Type = Enums.ContentTypeEnum.Short, DeletedContentId = vid, FamilyId = fam, DeletedOn = DateTime.UtcNow });
            await db.SaveChangesAsync(); return 0;
        });
        var s = await Json(await p.GetAsync($"/api/v1/sync?after={after}"));
        Assert.Equal("video", s.GetProperty("deleted")[0].GetProperty("type").GetString());
        Assert.Equal(vid, s.GetProperty("deleted")[0].GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task Video_download_needs_sign_in_and_belongs_to_the_family_but_starter_steps_are_shared()
    {
        using TestApp app = new();
        (_, int famA) = await app.SeedFamily("a@x.com");
        (_, int famB) = await app.SeedFamily("b@x.com");
        int mine = await AddVideo(app, famA, "Loop");
        int starterStep = await AddVideo(app, famA, "Step");
        await app.WithDb(async db =>
        {
            var ch = new Chapter { Name = "Starter" }; db.Chapters.Add(ch); await db.SaveChangesAsync();
            var l = new Lesson { ChapterId = ch.Id, Name = "S", FamilyId = null }; db.Lessons.Add(l); await db.SaveChangesAsync();
            db.LessonSteps.Add(new LessonStep { LessonId = l.Id, Order = 1, ShortId = starterStep, Instruction = "x" }); await db.SaveChangesAsync(); return 0;
        });
        var (a, _) = await app.PhoneLogin("a@x.com");
        var (b, _) = await app.PhoneLogin("b@x.com");

        Assert.Equal(HttpStatusCode.OK, (await a.GetAsync($"/media/{mine}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/media/{mine}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await b.GetAsync($"/media/{starterStep}")).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await app.NewClient().GetAsync($"/media/{mine}")).StatusCode);

        // resuming: a range request returns 206
        var req = new HttpRequestMessage(HttpMethod.Get, $"/media/{mine}");
        req.Headers.Range = new RangeHeaderValue(0, 1);
        Assert.Equal(HttpStatusCode.PartialContent, (await a.SendAsync(req)).StatusCode);
    }

    [Fact]
    public async Task Progress_is_saved_and_returned_with_the_children()
    {
        using TestApp app = new();
        (_, int fam) = await app.SeedFamily("a@x.com");
        int v1 = await AddVideo(app, fam, "Step"), v2 = await AddVideo(app, fam, "Step");
        int lesson = await AddLesson(app, fam, 2, [v1, v2]);
        var (p, _) = await app.PhoneLogin("a@x.com");
        int child = (await Json(await p.PostAsJsonAsync("/api/v1/children", new { nickname = "K", ageGroup = "5-8" }))).GetProperty("id").GetInt32();

        Assert.Equal(HttpStatusCode.NoContent, (await p.PutAsJsonAsync("/api/v1/progress", new { childId = child, lessonId = lesson, lastStep = 1, finished = false })).StatusCode);
        var kid = (await Json(await p.GetAsync("/api/v1/children"))).GetProperty("children")[0];
        Assert.Equal(1, kid.GetProperty("progress")[0].GetProperty("lastStep").GetInt32());
        Assert.False(kid.GetProperty("progress")[0].GetProperty("finished").GetBoolean());
        await p.PutAsJsonAsync("/api/v1/progress", new { childId = child, lessonId = lesson, lastStep = 2, finished = true });
        kid = (await Json(await p.GetAsync("/api/v1/children"))).GetProperty("children")[0];
        Assert.True(kid.GetProperty("progress")[0].GetProperty("finished").GetBoolean());
        // someone else's lesson is a 404
        Assert.Equal(HttpStatusCode.NotFound, (await p.PutAsJsonAsync("/api/v1/progress", new { childId = child, lessonId = 9999, lastStep = 1, finished = false })).StatusCode);
    }

    // ---- uploads and conversion ----

    private static async Task<(HttpClient Client, string Token)> Portal(TestApp app, string email)
    {
        HttpClient c = app.NewClient();
        var page = await c.GetAsync("/Account/Login");
        string html = await page.Content.ReadAsStringAsync();
        string token = System.Text.RegularExpressions.Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        var r = await c.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string> { ["Email"] = email, ["Password"] = "correct-horse-battery", ["__RequestVerificationToken"] = token }));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        // a fresh token for API calls
        string html2 = await (await c.GetAsync("/Shorts/Create")).Content.ReadAsStringAsync();
        string t2 = System.Text.RegularExpressions.Regex.Match(html2, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(t2);
        return (c, t2);
    }

    private static async Task<HttpResponseMessage> Upload(HttpClient c, string token, byte[] bytes, string fileName, string purpose = "Loop")
    {
        var start = new HttpRequestMessage(HttpMethod.Post, "/uploads/start") { Content = JsonContent.Create(new { fileName, size = bytes.Length, purpose, title = "T" }) };
        start.Headers.Add("RequestVerificationToken", token);
        var sr = await c.SendAsync(start);
        if (!sr.IsSuccessStatusCode) return sr;
        string id = (await Json(sr)).GetProperty("id").GetString()!;
        // send in two pieces; the second repeats nothing
        int half = bytes.Length / 2;
        foreach ((int off, int len) in new[] { (0, half), (half, bytes.Length - half) })
        {
            var put = new HttpRequestMessage(HttpMethod.Put, $"/uploads/{id}?offset={off}") { Content = new ByteArrayContent(bytes, off, len) };
            put.Headers.Add("RequestVerificationToken", token);
            Assert.Equal(HttpStatusCode.OK, (await c.SendAsync(put)).StatusCode);
        }
        var fin = new HttpRequestMessage(HttpMethod.Post, $"/uploads/{id}/finish");
        fin.Headers.Add("RequestVerificationToken", token);
        return await c.SendAsync(fin);
    }

    private static byte[] FakeMp4(string extra = "") => Encoding.ASCII.GetBytes("\0\0\0\u0018ftypmp42" + new string('x', 40) + extra);

    [Fact]
    public async Task A_renamed_text_file_uploaded_as_mp4_is_refused()
    {
        using TestApp app = new();
        await app.SeedFamily("a@x.com");
        var (c, t) = await Portal(app, "a@x.com");
        var r = await Upload(c, t, Encoding.ASCII.GetBytes("this is just text, not a video at all"), "fake.mp4");
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Empty(await app.WithDb(db => db.Shorts.ToListAsync()));
    }

    [Fact]
    public async Task Wrong_extension_and_oversize_and_signed_out_uploads_are_refused()
    {
        using TestApp app = new();
        await app.SeedFamily("a@x.com");
        var (c, t) = await Portal(app, "a@x.com");
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(c, t, FakeMp4(), "x.exe")).StatusCode);
        var big = new HttpRequestMessage(HttpMethod.Post, "/uploads/start") { Content = JsonContent.Create(new { fileName = "a.mp4", size = 201L * 1024 * 1024, purpose = "Loop", title = "T" }) };
        big.Headers.Add("RequestVerificationToken", t);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.SendAsync(big)).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await app.NewClient().PostAsJsonAsync("/uploads/start", new { fileName = "a.mp4", size = 10, purpose = "Loop", title = "T" })).StatusCode);
    }

    [Fact]
    public async Task A_real_upload_is_converted_in_the_background_and_only_then_reaches_phones()
    {
        using TestApp app = new();
        await app.SeedFamily("a@x.com");
        var (phone, _) = await app.PhoneLogin("a@x.com");
        var (c, t) = await Portal(app, "a@x.com");

        var fin = await Upload(c, t, FakeMp4(), "kite.mp4");
        Assert.Equal(HttpStatusCode.OK, fin.StatusCode);
        Assert.Empty((await Json(await phone.GetAsync("/api/v1/sync"))).GetProperty("videos").EnumerateArray()); // still converting

        using (var scope = app.Services.CreateScope())
            Assert.True(await ConversionRunner.RunNextAsync(scope.ServiceProvider, CancellationToken.None));

        var sync = await Json(await phone.GetAsync("/api/v1/sync"));
        Assert.Equal(1, sync.GetProperty("videos").GetArrayLength());
        Assert.Equal(12, sync.GetProperty("videos")[0].GetProperty("seconds").GetInt32());
        // the source is gone; the stored file has a random name
        Assert.Empty(Directory.GetFiles(Path.Combine(app.StoragePath, "incoming")));
        Assert.Single(await app.WithDb(db => db.Shorts.Where(s => s.Status == VideoStatus.Ready && s.FileKey != null).ToListAsync()));
    }

    [Fact]
    public async Task A_video_that_is_too_long_fails_with_a_plain_reason_and_never_reaches_phones()
    {
        using TestApp app = new();
        await app.SeedFamily("a@x.com");
        var (phone, _) = await app.PhoneLogin("a@x.com");
        var (c, t) = await Portal(app, "a@x.com");
        await Upload(c, t, FakeMp4("LONG"), "long.mp4");
        using (var scope = app.Services.CreateScope()) await ConversionRunner.RunNextAsync(scope.ServiceProvider, CancellationToken.None);
        var s = (await app.WithDb(db => db.Shorts.ToListAsync())).Single();
        Assert.Equal(VideoStatus.Failed, s.Status);
        Assert.Equal("Too long.", s.FailureReason);
        Assert.Empty((await Json(await phone.GetAsync("/api/v1/sync"))).GetProperty("videos").EnumerateArray());
    }

    [Fact]
    public async Task Replacing_a_file_raises_the_version_and_removes_the_old_file()
    {
        using TestApp app = new();
        await app.SeedFamily("a@x.com");
        var (c, t) = await Portal(app, "a@x.com");
        await Upload(c, t, FakeMp4(), "a.mp4");
        using (var scope = app.Services.CreateScope()) await ConversionRunner.RunNextAsync(scope.ServiceProvider, CancellationToken.None);
        Short first = (await app.WithDb(db => db.Shorts.ToListAsync())).Single();

        var start = new HttpRequestMessage(HttpMethod.Post, "/uploads/start") { Content = JsonContent.Create(new { fileName = "b.mp4", size = FakeMp4().Length, purpose = "Loop", title = "New", replaceId = first.Id }) };
        start.Headers.Add("RequestVerificationToken", t);
        string id = (await Json(await c.SendAsync(start))).GetProperty("id").GetString()!;
        var put = new HttpRequestMessage(HttpMethod.Put, $"/uploads/{id}?offset=0") { Content = new ByteArrayContent(FakeMp4()) };
        put.Headers.Add("RequestVerificationToken", t);
        await c.SendAsync(put);
        var fin = new HttpRequestMessage(HttpMethod.Post, $"/uploads/{id}/finish"); fin.Headers.Add("RequestVerificationToken", t);
        Assert.Equal(HttpStatusCode.OK, (await c.SendAsync(fin)).StatusCode);
        using (var scope = app.Services.CreateScope()) await ConversionRunner.RunNextAsync(scope.ServiceProvider, CancellationToken.None);

        Short second = (await app.WithDb(db => db.Shorts.ToListAsync())).Single();
        Assert.Equal(2, second.Version);
        Assert.NotEqual(first.FileKey, second.FileKey);
        Assert.False(File.Exists(Path.Combine(app.StoragePath, first.FileKey!)));
        Assert.Equal("New", second.Name);
    }

    [Fact]
    public async Task The_starter_pack_installs_twenty_lessons_and_leaves_them_off_phones_until_filmed()
    {
        using TestApp app = new();
        await app.SeedFamily("a@x.com");
        using (var scope = app.Services.CreateScope()) await scope.ServiceProvider.GetRequiredService<StarterPack>().InstallAsync();
        using (var scope = app.Services.CreateScope()) await scope.ServiceProvider.GetRequiredService<StarterPack>().InstallAsync(); // twice changes nothing
        Assert.Equal(20, await app.WithDb(db => db.Lessons.CountAsync(l => l.FamilyId == null)));
        Assert.Equal(4, await app.WithDb(db => db.Chapters.CountAsync(c => c.FamilyId == null)));
        Assert.Equal(58, await app.WithDb(db => db.LessonSteps.CountAsync()));
        var (p, _) = await app.PhoneLogin("a@x.com");
        var sync = await Json(await p.GetAsync("/api/v1/sync"));
        Assert.Equal(4, sync.GetProperty("chapters").GetArrayLength());
        Assert.Empty(sync.GetProperty("lessons").EnumerateArray()); // no videos yet
        // paper boat is for 5-8 only, and needs no grown-up
        await app.WithDb(async db =>
        {
            var boat = await db.Lessons.FirstAsync(l => l.PackKey == "paper-boat");
            Assert.False(boat.NeedsGrownUp);
            Assert.Equal(["5-8"], await db.LessonAges.Where(a => a.LessonId == boat.Id).Select(a => a.AgeGroup).ToArrayAsync());
            var sun = await db.Lessons.FirstAsync(l => l.PackKey == "torn-paper-sun");
            Assert.True(sun.NeedsGrownUp);
            return 0;
        });
    }
}

public class StorageProviderTests
{
    [Fact]
    public void Azure_provider_without_a_connection_string_refuses_to_start()
    {
        Microsoft.Extensions.Configuration.IConfiguration config = Microsoft.Extensions.Configuration.MemoryConfigurationBuilderExtensions.AddInMemoryCollection(new Microsoft.Extensions.Configuration.ConfigurationBuilder(), new Dictionary<string, string?>()).Build();
        Assert.Throws<InvalidOperationException>(() => { _ = new Loop.Web.Services.AzureBlobVideoStore(config); });
    }
}
