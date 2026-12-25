using Loop.Web.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Loop.Web.Tests;

public class TestApp : WebApplicationFactory<Program>
{
    private readonly string _storage = Path.Combine(Path.GetTempPath(), "loop-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _dbName = Guid.NewGuid().ToString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Server=unused",
            ["Jwt:Key"] = "test-key-test-key-test-key-test-key-1234",
            ["Jwt:Issuer"] = "t",
            ["Jwt:Audience"] = "t",
            ["Storage:Path"] = _storage,
        }));
        builder.ConfigureServices(services =>
        {
            foreach (var d in services.Where(d => d.ServiceType.Name.Contains("DbContextOptions")).ToList()) services.Remove(d);
            services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(_dbName));
        });
    }

    public HttpClient NewClient() => CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
}
