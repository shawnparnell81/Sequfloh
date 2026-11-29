namespace Torqd.Api.Services;

/// <summary>Document server (ONLYOFFICE Docs). Empty until the server exists.</summary>
public class DocumentServerOptions
{
    public string Url { get; set; } = "";
    public string JwtSecret { get; set; } = "";
    public bool Configured => !string.IsNullOrWhiteSpace(Url) && !string.IsNullOrWhiteSpace(JwtSecret);
}

/// <summary>Ask assistant. Off until an API key is set; a daily limit stops it instead of billing.</summary>
public class AssistantOptions
{
    public string Provider { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public int DailyLimit { get; set; } = 50;
    public bool Enabled => !string.IsNullOrWhiteSpace(ApiKey);
}
