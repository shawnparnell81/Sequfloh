using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;

namespace Torqd.Api.Files;

public class StorageOptions
{
    /// <summary>"Local" (a folder on disk, for development) or "S3" (Cloudflare R2 or any S3-compatible store).</summary>
    public string Provider { get; set; } = "Local";
    public string LocalPath { get; set; } = "";
    public string ServiceUrl { get; set; } = "";
    public string Bucket { get; set; } = "";
    public string AccessKeyId { get; set; } = "";
    public string SecretAccessKey { get; set; } = "";
}

/// <summary>Where file bytes live. Keys are internal ids, never the file's name.</summary>
public interface IFileStore
{
    Task PutAsync(string key, Stream content, string contentType, CancellationToken ct);
    Task<Stream> OpenReadAsync(string key, CancellationToken ct);
    Task DeleteAsync(string key, CancellationToken ct);
}

public static class StorageKeys
{
    public static string New() => Guid.NewGuid().ToString("N");
    public static bool Valid(string key) => key.Length is >= 8 and <= 64 && key.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
}

public class LocalFileStore : IFileStore
{
    private readonly string _root;

    public LocalFileStore(IOptions<StorageOptions> options, IWebHostEnvironment env)
    {
        _root = string.IsNullOrWhiteSpace(options.Value.LocalPath)
            ? Path.Combine(env.ContentRootPath, "App_Data", "files")
            : options.Value.LocalPath;
        Directory.CreateDirectory(_root);
    }

    private string PathFor(string key)
    {
        if (!StorageKeys.Valid(key)) throw new ArgumentException("Bad storage key.");
        return Path.Combine(_root, key[..2], key);
    }

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken ct)
    {
        var path = PathFor(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        await content.CopyToAsync(f, ct);
    }

    public Task<Stream> OpenReadAsync(string key, CancellationToken ct) =>
        Task.FromResult<Stream>(new FileStream(PathFor(key), FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true));

    public Task DeleteAsync(string key, CancellationToken ct)
    {
        var path = PathFor(key);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }
}

/// <summary>Cloudflare R2 (or another S3-compatible store). Configured by settings only.</summary>
public class S3FileStore : IFileStore, IDisposable
{
    private readonly AmazonS3Client _client;
    private readonly string _bucket;

    public S3FileStore(IOptions<StorageOptions> options)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.ServiceUrl) || string.IsNullOrWhiteSpace(o.Bucket) ||
            string.IsNullOrWhiteSpace(o.AccessKeyId) || string.IsNullOrWhiteSpace(o.SecretAccessKey))
            throw new InvalidOperationException("Storage is set to S3 but its URL, bucket or keys are missing.");
        _bucket = o.Bucket;
        _client = new AmazonS3Client(new BasicAWSCredentials(o.AccessKeyId, o.SecretAccessKey), new AmazonS3Config
        {
            ServiceURL = o.ServiceUrl,
            ForcePathStyle = true,
            AuthenticationRegion = "auto",
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
        });
    }

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken ct) =>
        await _client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _bucket, Key = key, InputStream = content, ContentType = contentType, DisablePayloadSigning = true,
        }, ct);

    public async Task<Stream> OpenReadAsync(string key, CancellationToken ct)
    {
        var r = await _client.GetObjectAsync(_bucket, key, ct);
        return r.ResponseStream;
    }

    public async Task DeleteAsync(string key, CancellationToken ct) => await _client.DeleteObjectAsync(_bucket, key, ct);

    public void Dispose() => _client.Dispose();
}
