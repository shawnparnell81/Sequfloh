using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Torqd.Api.Data;

namespace Torqd.Tests;

/// <summary>Runs the API against a throwaway local database that is wiped before each test.</summary>
public class TestApp : WebApplicationFactory<Program>
{
    public static string ConnectionString =>
        Environment.GetEnvironmentVariable("TORQD_TEST_DB") ?? "Host=localhost;Port=5544;Database=torqd_test;Username=torqd";

    public static readonly string StoragePath = Path.Combine(Path.GetTempPath(), "torqd-test-files");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        builder.UseSetting("Database:MigrateOnStart", "false");
        builder.UseSetting("Auth:LoginAttemptsPerMinute", "1000");
        builder.UseSetting("Storage:Provider", "Local");
        builder.UseSetting("Storage:LocalPath", StoragePath);
    }

    public async Task ResetAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TorqdDb>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }

    public HttpClient Client()
    {
        var c = CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        c.DefaultRequestHeaders.Add("X-Torqd", "1");
        return c;
    }

    /// <summary>Runs first-run setup with clearly fake test details and returns the signed-in client.</summary>
    public async Task<HttpClient> SetupAdminAsync()
    {
        var c = Client();
        var res = await c.PostAsJsonAsync("/api/setup", new
        {
            displayName = "Test Admin", email = "test.admin@example.test", password = "test-password-1", roleName = "Test Admin Role",
        });
        res.EnsureSuccessStatusCode();
        return c;
    }
}

[CollectionDefinition("db", DisableParallelization = true)]
public class DbCollection : ICollectionFixture<TestApp>;
