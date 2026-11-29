using Torqd.Api.Files;
using Torqd.Api.Services;
using Torqd.Api.Switchover;
using Xunit;

namespace Torqd.Tests;

public class SwitchoverTests
{
    static string State(List<ReadyCheck> c, string key) => c.Single(x => x.Key == key).State;

    [Fact]
    public void Local_dev_setup_is_flagged()
    {
        var c = SwitchoverEndpoints.Checks("Development", 0, 12, new StorageOptions(), new DocumentServerOptions(), new AssistantOptions(), 5, 0);
        Assert.Equal("warn", State(c, "env"));
        Assert.Equal("ok", State(c, "db"));
        Assert.Equal("warn", State(c, "storage"));
        Assert.Equal("todo", State(c, "docs"));
        Assert.Equal("warn", State(c, "testusers"));
        Assert.Equal("todo", State(c, "admins"));
    }

    [Fact]
    public void Ready_live_setup_passes_without_showing_secrets()
    {
        var storage = new StorageOptions { Provider = "S3", ServiceUrl = "https://acct.example", Bucket = "b", AccessKeyId = "k", SecretAccessKey = "secret-value-123" };
        var docs = new DocumentServerOptions { AppUrl = "https://app.example" };
        var c = SwitchoverEndpoints.Checks("Production", 0, 12, storage, docs, new AssistantOptions(), 0, 1);
        Assert.All(new[] { "env", "db", "storage", "appurl", "testusers", "admins" }, k => Assert.Equal("ok", State(c, k)));
        Assert.DoesNotContain(c, x => x.Detail.Contains("secret-value-123") || x.Detail.Contains("acct.example"));
        Assert.Equal("todo", State(SwitchoverEndpoints.Checks("Production", 0, 12, new StorageOptions { Provider = "S3" }, docs, new AssistantOptions(), 0, 1), "storage"));
    }
}
