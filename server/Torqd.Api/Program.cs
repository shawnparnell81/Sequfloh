using Torqd.Api.Work;
using Torqd.Api.Engineering;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Files;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Torqd.Api.Demo;
using Torqd.Api.Services;

var builder = WebApplication.CreateBuilder(args);
DemoMode.ApplyConnectionFallback(builder.Configuration);

builder.Services.AddScoped<AuditScope>();
builder.Services.AddScoped<AuditInterceptor>();
builder.Services.AddDbContext<TorqdDb>((sp, o) => o.UseNpgsql(builder.Configuration.GetConnectionString("Default")).AddInterceptors(sp.GetRequiredService<AuditInterceptor>()));
// Sign-in cookie keys live in the database, so a restart or redeploy doesn't sign everyone out.
builder.Services.AddDataProtection().SetApplicationName("TORQD").PersistKeysToDbContext<TorqdDb>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<AuditTrail>();
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.Configure<DocumentServerOptions>(builder.Configuration.GetSection("DocumentServer"));
builder.Services.Configure<AssistantOptions>(builder.Configuration.GetSection("Assistant"));
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection("Storage"));
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));
builder.Services.Configure<AppOptions>(builder.Configuration.GetSection("App"));
if (DemoMode.On(builder.Configuration)) builder.Services.AddSingleton<IEmailSender, DemoEmailSender>();
else builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
if (builder.Configuration.GetValue("Reports:SchedulerEnabled", true) && !builder.Environment.IsEnvironment("Testing"))
    builder.Services.AddHostedService<Torqd.Api.Reports.ReportScheduler>();
if (DemoMode.On(builder.Configuration))
    builder.Services.AddSingleton<IFileStore, DatabaseFileStore>();
else if (string.Equals(builder.Configuration["Storage:Provider"], "S3", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddSingleton<IFileStore, S3FileStore>();
else
    builder.Services.AddSingleton<IFileStore, LocalFileStore>();
builder.Services.AddScoped<FileService>();
builder.Services.AddScoped<Torqd.Api.Sync.XDriveSync>();
builder.Services.AddScoped<Torqd.Api.Engineering.DocumentApproval>();
builder.Services.AddScoped<Torqd.Api.Forms.FormsService>();
builder.Services.AddScoped<Torqd.Api.Reports.Quality.MonthlyQualityService>();
builder.Services.AddHttpClient("onlyoffice", c => c.Timeout = TimeSpan.FromMinutes(2));
builder.Services.Configure<Torqd.Api.Erp.NetSuiteEnvSettings>(builder.Configuration.GetSection("NetSuite"));
builder.Services.AddHttpClient("netsuite", c => c.Timeout = TimeSpan.FromMinutes(2));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<Torqd.Api.Erp.NetSuiteAuth>();
builder.Services.AddScoped<Torqd.Api.Erp.NetSuiteClient>();
builder.Services.AddScoped<Torqd.Api.Erp.NetSuiteSettingsStore>();
builder.Services.AddScoped<Torqd.Api.Erp.NetSuiteSync>();
if (!DemoMode.On(builder.Configuration))
    builder.Services.AddHostedService<Torqd.Api.Erp.NetSuiteScheduler>();
var maxUpload = builder.Configuration.GetValue("Files:MaxUploadMb", 2048L) * 1024 * 1024;
builder.Services.Configure<FormOptions>(o => { o.MultipartBodyLengthLimit = maxUpload; o.ValueCountLimit = 20000; });
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = maxUpload);

// Render (and Cloudflare in front of it) pass requests on over plain HTTP; trust their forwarded scheme and client address.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "torqd.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = builder.Environment.IsProduction() ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
    o.SlidingExpiration = true;
    o.ExpireTimeSpan = TimeSpan.FromHours(12);
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ClientIp(ctx),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = builder.Configuration.GetValue("Auth:LoginAttemptsPerMinute", 10), Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h.XContentTypeOptions = "nosniff";
    h.XFrameOptions = "SAMEORIGIN";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    await next();
});

if (app.Configuration.GetValue("Database:MigrateOnStart", true))
{
    using var scope = app.Services.CreateScope();
    var migrateDb = scope.ServiceProvider.GetRequiredService<TorqdDb>();
    await migrateDb.Database.MigrateAsync();
    await Torqd.Api.Endpoints.DropdownListEndpoints.SeedAsync(migrateDb);
}
if (DemoMode.On(app.Configuration) && !app.Environment.IsEnvironment("Testing"))
{
    using var demoScope = app.Services.CreateScope();
    await DemoSeed.RunAsync(demoScope.ServiceProvider);
}

// Writes from the browser must carry this header; other sites can't add it, which blocks cross-site form posts.
// The document server's callback is exempt because it proves itself with a signed token instead.
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api") && !ctx.Request.Path.StartsWithSegments("/api/onlyoffice") && !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method)
        && ctx.Request.Headers["X-Torqd"] != "1")
    {
        ctx.Response.StatusCode = 400;
        await ctx.Response.WriteAsJsonAsync(new { error = "Missing request header." });
        return;
    }
    await next();
});

// A completed (locked) Validation or Development record can't be changed. Anything that tries gets a plain message, not a server error.
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (Torqd.Api.Services.LockedRecordException e) when (!ctx.Response.HasStarted)
    {
        ctx.Response.Clear();
        ctx.Response.StatusCode = 409;
        await ctx.Response.WriteAsJsonAsync(new { error = e.Message });
    }
});

// The build being served is the bundle named in index.html. Every API reply says which it is; a page that sends an older
// build (or none, as pages from before this check do) is told to drop its cache, so its next load gets the current build.
var indexHtml = Path.Combine(app.Environment.WebRootPath ?? "wwwroot", "index.html");
var build = File.Exists(indexHtml) ? System.Text.RegularExpressions.Regex.Match(File.ReadAllText(indexHtml), @"index-[^""/]+\.js").Value : "";
if (build != "")
    app.Use(async (ctx, next) =>
    {
        if (ctx.Request.Path.StartsWithSegments("/api"))
        {
            ctx.Response.Headers["X-Torqd-Build"] = build;
            if (ctx.Request.Headers.ContainsKey("X-Torqd") && ctx.Request.Headers["X-Torqd-Build"].ToString() != build)
                ctx.Response.Headers["Clear-Site-Data"] = "\"cache\"";
        }
        await next();
    });

app.UseDefaultFiles();
// index.html must never be cached, or a browser keeps loading the old build after a deploy.
// Everything under /assets has its content hash in the name, so it can be kept for good.
var noCacheIndex = new StaticFileOptions
{
    OnPrepareResponse = c =>
    {
        if (c.File.Name == "index.html") c.Context.Response.Headers.CacheControl = "no-cache";
        else if (c.Context.Request.Path.StartsWithSegments("/assets")) c.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
    },
};
app.UseStaticFiles(noCacheIndex);
// A built file that isn't here belongs to an older build; answer 404 rather than index.html (which would then be cached for a year).
app.Use((ctx, next) => ctx.Request.Path.StartsWithSegments("/assets") ? Results.NotFound().ExecuteAsync(ctx) : next());
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// A person flagged to change their password can only change it, read their account, or sign out.
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api") && ctx.User.Identity?.IsAuthenticated == true
        && !Torqd.Api.Endpoints.AuthEndpoints.AllowedDuringPasswordChange(ctx.Request.Path))
    {
        var current = ctx.RequestServices.GetRequiredService<Torqd.Api.Services.CurrentUser>();
        var user = await current.GetAsync();
        if (user?.MustChangePassword == true)
        {
            ctx.Response.StatusCode = 403;
            await ctx.Response.WriteAsJsonAsync(new { error = "You need to change your password before you can continue." });
            return;
        }
    }
    await next();
});

app.MapSystem();
app.MapAuth();
app.MapPeople();
app.MapFiles();
Torqd.Api.Sync.XDriveEndpoints.MapXDriveSync(app);
app.MapOnlyOffice();
app.MapEngineering();
app.MapDrawings();
app.MapWorkInstructions();
app.MapWorkOrderTypes();
app.MapWorkOrders();
app.MapFaiParts();
app.MapTesterFiles();
app.MapTime();
app.MapInspections();
app.MapSites();
app.MapNcrs();
Torqd.Api.Quality.MrbEndpoints.MapMrb(app);
Torqd.Api.Quality.CapaEndpoints.MapCapa(app);
Torqd.Api.Quality.ComplaintEndpoints.MapComplaints(app);
Torqd.Api.Quality.SupplierEndpoints.MapSuppliers(app);
Torqd.Api.Erp.NetSuiteEndpoints.MapNetSuite(app);
Torqd.Api.Planning.PlanningEndpoints.MapPlanning(app);
Torqd.Api.Planning.PlanningDocEndpoints.MapPlanningDocs(app);
Torqd.Api.Planning.PlanningWorkbooks.MapPlanningWorkbooks(app);
Torqd.Api.Planning.PlanningSheetEndpoints.MapPlanningSheets(app);
app.MapRepairProfiles();
app.MapDevelopment();
app.MapImports();
app.MapCompany();
app.MapAppSettings();
app.MapUserPreferences();
app.MapDropdownLists();
app.MapDayClock();
app.MapWorkOrderTemplates();
app.MapNotifications();
app.MapPartHistory();
app.MapQualityDashboard();
Torqd.Api.Forms.FormEndpoints.MapForms(app);
Torqd.Api.Forms.Built.BuiltFormEndpoints.MapBuiltForms(app);
Torqd.Api.Forms.Built.AuditsEndpoints.MapAudits(app);
Torqd.Api.Projects.ProjectEndpoints.MapProjects(app);
Torqd.Api.Projects.ChargebackEndpoints.MapChargebacks(app);
Torqd.Api.Reports.ReportEndpoints.MapReports(app);
Torqd.Api.Reports.Quality.MonthlyQualityEndpoints.MapMonthlyQuality(app);
Torqd.Api.Messages.MessageEndpoints.MapMessages(app);
Torqd.Api.Endpoints.FaceEndpoints.MapFaces(app);
Torqd.Api.Switchover.SwitchoverEndpoints.MapSwitchover(app);
Torqd.Api.Sharing.ShareEndpoints.MapSharing(app);
Torqd.Api.Endpoints.InviteEndpoints.MapInvites(app);
app.MapFallback("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html", noCacheIndex);

if (args.Contains("--import-filled"))
{
    Environment.ExitCode = await Torqd.Api.Forms.FilledImport.RunAsync(app.Services, args.Contains("--dry-run"));
    return;
}

app.Run();

// Each visitor gets their own sign-in limit. Cloudflare sets CF-Connecting-IP to the visitor's address, but the header is only
// believed when the request really came from Cloudflare; anyone calling the Render address directly could set it to anything.
static string ClientIp(HttpContext ctx)
{
    var remote = ctx.Connection.RemoteIpAddress;
    if (remote is null) return "unknown";
    if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
    if (CloudflareNetworks.Any(n => n.Contains(remote)) && ctx.Request.Headers["CF-Connecting-IP"].FirstOrDefault() is { Length: > 0 } ip) return ip;
    return remote.ToString();
}

public partial class Program
{
    // https://www.cloudflare.com/ips/
    static readonly System.Net.IPNetwork[] CloudflareNetworks = new[]
    {
        "173.245.48.0/20", "103.21.244.0/22", "103.22.200.0/22", "103.31.4.0/22", "141.101.64.0/18", "108.162.192.0/18",
        "190.93.240.0/20", "188.114.96.0/20", "197.234.240.0/22", "198.41.128.0/17", "162.158.0.0/15", "104.16.0.0/13",
        "104.24.0.0/14", "172.64.0.0/13", "131.0.72.0/22",
        "2400:cb00::/32", "2606:4700::/32", "2803:f800::/32", "2405:b500::/32", "2405:8100::/32", "2a06:98c0::/29", "2c0f:f248::/32",
    }.Select(System.Net.IPNetwork.Parse).ToArray();
}
