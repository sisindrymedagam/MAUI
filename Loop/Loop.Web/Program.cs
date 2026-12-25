using Loop.Web.Data;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Loop.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.HttpOverrides;
using Serilog;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, configuration) => configuration
                .ReadFrom.Configuration(context.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext());

// Add services to the container.
string connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString));
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddControllersWithViews().AddRazorRuntimeCompilation();

builder.Services.AddAuthentication("Cookies")
    .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        // A changed password or a removed user ends the portal session too
        options.Events.OnValidatePrincipal = async ctx =>
        {
            ApplicationDbContext db = ctx.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
            string? stamp = ctx.Principal?.FindFirst("stamp")?.Value;
            int id = ctx.Principal?.UserId() ?? 0;
            Loop.Web.Entities.User? user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
            if (user == null || stamp == null || user.SecurityStamp != stamp)
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    }).AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
    {
        // Reject tokens of deleted users, changed passwords and signed-out phones
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async ctx =>
            {
                ApplicationDbContext db = ctx.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
                int id = ctx.Principal?.UserId() ?? 0;
                string? stamp = ctx.Principal?.FindFirst("stamp")?.Value;
                Loop.Web.Entities.User? user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
                if (user == null)
                {
                    ctx.Fail("User no longer exists.");
                    return;
                }
                // Tokens from before families existed carry no stamp; they stop working at the next sign-in
                if (stamp == null || stamp != user.SecurityStamp)
                {
                    ctx.Fail("Signed out.");
                    return;
                }
                // A phone that was signed out from the portal stops at once, not when its token expires
                int deviceId = ctx.Principal?.DeviceId() ?? 0;
                if (deviceId != 0 && !await db.Devices.AnyAsync(d => d.Id == deviceId && d.RevokedOn == null))
                {
                    ctx.Fail("Phone signed out.");
                }
            }
        };
    });

// Read the signing settings when the first token is checked, from configuration and the environment, never from code
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme).Configure<IConfiguration>((options, cfg) =>
{
    options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
    {
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromMinutes(1),
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(cfg["Jwt:Key"] ?? "")),
        ValidateIssuer = true,
        ValidIssuer = cfg["Jwt:Issuer"],
        ValidateAudience = true,
        ValidAudience = cfg["Jwt:Audience"],
    };
});
builder.Services.AddAuthorization();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<VideoStorage>();   // local work folder for uploads and conversion
// Finished videos: Storage:Provider = FileSystem (default) or AzureBlob
if (string.Equals(builder.Configuration["Storage:Provider"], "AzureBlob", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddSingleton<IVideoStore, AzureBlobVideoStore>();
else
    builder.Services.AddSingleton<IVideoStore, FileVideoStore>();
builder.Services.AddSingleton<LoginThrottle>();
builder.Services.AddSingleton<Limits>();
builder.Services.AddSingleton<TokenService>();
builder.Services.AddScoped<SyncBuilder>();
builder.Services.AddSingleton<IVideoConverter, FfmpegConverter>();
builder.Services.AddHostedService<ConversionWorker>();
builder.Services.AddScoped<StarterPack>();

// Behind Dokploy's proxy the app sees http; trust the proxy's headers so links and cookies use https
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

// Uploads: up to 200 MB a video; the controller sets the per-request limit
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 620L * 1024 * 1024);

WebApplication app = builder.Build();

if ((app.Configuration["Jwt:Key"] ?? "").Length < 32)
{
    throw new InvalidOperationException("Jwt:Key must be set (environment variable Jwt__Key) to 32 or more random characters.");
}

app.UseForwardedHeaders();
app.UseSerilogRequestLogging();

// Apply pending migrations at startup
using (IServiceScope scope = app.Services.CreateScope())
{
    ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    // Apply pending migrations if any exist
    if (db.Database.IsRelational() && db.Database.GetPendingMigrations().Any())
    {
        db.Database.Migrate();
    }
}

MoveLegacyUploads(app);
using (IServiceScope packScope = app.Services.CreateScope())
{
    await packScope.ServiceProvider.GetRequiredService<StarterPack>().InstallAsync();
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

if (app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", () => Results.Ok(new { app = "Loop", version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "1.0.0" }))
    .AllowAnonymous();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Shorts}/{action=Index}/{id?}");

app.Run();

// Earlier versions kept videos in wwwroot/uploads, which anyone could open. Move them into private storage once.
static void MoveLegacyUploads(WebApplication app)
{
    using IServiceScope scope = app.Services.CreateScope();
    ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    VideoStorage storage = scope.ServiceProvider.GetRequiredService<VideoStorage>();
    string legacy = Path.Combine(app.Environment.WebRootPath ?? "", app.Configuration["FileUpload:FolderPath"] ?? "uploads");

    foreach (Loop.Web.Entities.Short video in db.Shorts.Where(s => s.FileKey == null && s.Status == Loop.Web.Entities.VideoStatus.Ready).ToList())
    {
        string name = Path.GetFileName(Uri.TryCreate(video.URL, UriKind.Absolute, out Uri? uri) ? uri.AbsolutePath : video.URL);
        string source = Path.Combine(legacy, name);
        if (name.Length == 0 || !File.Exists(source)) continue;
        scope.ServiceProvider.GetRequiredService<IVideoStore>().PutAsync(name, source).GetAwaiter().GetResult();
        video.FileKey = name;
        video.URL = "private";
    }
    db.SaveChanges();
}
public partial class Program;
