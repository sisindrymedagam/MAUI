using Loop.Web.Data;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Loop.Web.Services;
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
    }).AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
    {
        options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
        {
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"] ?? throw new InvalidOperationException("Jwt:Key not found."))),
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? throw new InvalidOperationException("Jwt:Issuer not found."),
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"] ?? throw new InvalidOperationException("Jwt:Audience not found."),
        };
        // Revoke tokens of deleted users
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async ctx =>
            {
                string? idStr = ctx.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                ApplicationDbContext db = ctx.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
                if (!int.TryParse(idStr, out int id) || !await db.Users.AnyAsync(u => u.Id == id))
                {
                    ctx.Fail("User no longer exists.");
                }
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<VideoStorage>();
builder.Services.AddSingleton<LoginThrottle>();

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

    foreach (Loop.Web.Entities.Short video in db.Shorts.Where(s => s.FileKey == null).ToList())
    {
        string name = Path.GetFileName(Uri.TryCreate(video.URL, UriKind.Absolute, out Uri? uri) ? uri.AbsolutePath : video.URL);
        string source = Path.Combine(legacy, name);
        if (name.Length == 0 || !File.Exists(source)) continue;
        File.Move(source, Path.Combine(storage.Root, name), overwrite: false);
        video.FileKey = name;
        video.URL = "private";
    }
    db.SaveChanges();
}
public partial class Program;
