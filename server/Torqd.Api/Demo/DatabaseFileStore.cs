using Npgsql;
using Torqd.Api.Files;

namespace Torqd.Api.Demo;

/// <summary>
/// File bytes in Postgres. A free Render web service has no disk, so demo uploads cannot live in App_Data or on a Render disk.
/// Keys are the same internal ids the local and S3 stores use.
/// </summary>
public sealed class DatabaseFileStore : IFileStore
{
    private readonly string _connectionString;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _ready;

    public DatabaseFileStore(IConfiguration config)
    {
        _connectionString = config.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Demo file storage needs a database connection string.");
    }

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken ct)
    {
        if (!StorageKeys.Valid(key)) throw new ArgumentException("Bad storage key.");
        await EnsureAsync(ct);
        using var ms = new MemoryStream();
        await content.CopyToAsync(ms, ct);
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("INSERT INTO demo_file_blobs (key, content, content_type) VALUES (@k, @b, @t)", conn);
        cmd.Parameters.AddWithValue("k", key);
        cmd.Parameters.AddWithValue("b", ms.ToArray());
        cmd.Parameters.AddWithValue("t", contentType);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<Stream> OpenReadAsync(string key, CancellationToken ct)
    {
        if (!StorageKeys.Valid(key)) throw new ArgumentException("Bad storage key.");
        await EnsureAsync(ct);
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT content FROM demo_file_blobs WHERE key = @k", conn);
        cmd.Parameters.AddWithValue("k", key);
        var bytes = (byte[]?)await cmd.ExecuteScalarAsync(ct);
        if (bytes is null) throw new FileNotFoundException("That file is not in demo storage.", key);
        return new MemoryStream(bytes, writable: false);
    }

    public async Task DeleteAsync(string key, CancellationToken ct)
    {
        if (!StorageKeys.Valid(key)) throw new ArgumentException("Bad storage key.");
        await EnsureAsync(ct);
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("DELETE FROM demo_file_blobs WHERE key = @k", conn);
        cmd.Parameters.AddWithValue("k", key);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private async Task EnsureAsync(CancellationToken ct)
    {
        if (_ready) return;
        await _gate.WaitAsync(ct);
        try
        {
            if (_ready) return;
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand("""
                CREATE TABLE IF NOT EXISTS demo_file_blobs (
                    key text PRIMARY KEY,
                    content bytea NOT NULL,
                    content_type text NOT NULL
                )
                """, conn);
            await cmd.ExecuteNonQueryAsync(ct);
            _ready = true;
        }
        finally { _gate.Release(); }
    }
}
