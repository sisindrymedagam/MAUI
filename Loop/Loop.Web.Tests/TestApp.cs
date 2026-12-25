using Loop.Web.Data;
using Loop.Web.Entities;
using Loop.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Loop.Web.Tests;

public class FixedTime(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
}

public class FakeConverter : IVideoConverter
{
    public Task<ConversionResult> ConvertAsync(string input, string output, int maxSeconds, CancellationToken ct)
    {
        string head = File.ReadAllText(input);
        if (head.Contains("LONG")) return Task.FromResult(new ConversionResult(false, 0, "Too long."));
        File.WriteAllText(output, "converted");
        return Task.FromResult(new ConversionResult(true, 12, null));
    }
}

public class TestApp : WebApplicationFactory<Program>
{
    public string StoragePath { get; } = Path.Combine(Path.GetTempPath(), "loop-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _dbName = Guid.NewGuid().ToString();
    public FixedTime Time { get; } = new(DateTimeOffset.UtcNow);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Server=unused",
            ["Jwt:Key"] = "test-key-test-key-test-key-test-key-1234",
            ["Jwt:Issuer"] = "t",
            ["Jwt:Audience"] = "t",
            ["Storage:Path"] = StoragePath,
        }));
        builder.ConfigureServices(services =>
        {
            foreach (var d in services.Where(d => d.ServiceType.Name.Contains("DbContextOptions")).ToList()) services.Remove(d);
            services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(_dbName));
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Time);
            services.RemoveAll<IVideoConverter>();
            services.AddSingleton<IVideoConverter, FakeConverter>();
            // Tests drive conversion by hand
            services.RemoveAll<Microsoft.Extensions.Hosting.IHostedService>();
        });
    }

    public HttpClient NewClient() => CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

    public async Task<T> WithDb<T>(Func<ApplicationDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    /// <summary>A family with one parent. Returns the user id and family id.</summary>
    public async Task<(int UserId, int FamilyId)> SeedFamily(string email, string password = "correct-horse-battery", string role = Roles.Parent)
    {
        return await WithDb(async db =>
        {
            var f = new Family { Name = email };
            db.Families.Add(f);
            await db.SaveChangesAsync();
            var u = new User { Name = "P", Email = email, Password = BCrypt.Net.BCrypt.HashPassword(password, 4), Role = role, FamilyId = f.Id, CreatedOn = DateTime.UtcNow };
            db.Users.Add(u);
            await db.SaveChangesAsync();
            return (u.Id, f.Id);
        });
    }

    public async Task<(HttpClient Client, JsonElement Tokens)> PhoneLogin(string email, string password = "correct-horse-battery", string device = "Phone")
    {
        HttpClient c = NewClient();
        var r = await c.PostAsJsonAsync("/api/v1/auth/login", new { email, password, deviceName = device });
        r.EnsureSuccessStatusCode();
        JsonElement t = await r.Content.ReadFromJsonAsync<JsonElement>();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", t.GetProperty("accessToken").GetString());
        return (c, t);
    }
}
