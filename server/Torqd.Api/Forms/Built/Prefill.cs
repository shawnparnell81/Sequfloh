using Torqd.Api.Data;

namespace Torqd.Api.Forms.Built;

/// <summary>Values a new record starts with.</summary>
public static class Prefill
{
    public static Task<Dictionary<string, string?>> ValuesAsync(TorqdDb db, FormDefinition def, Guid? workOrderId, Guid? partId, Guid? drawingId) =>
        Task.FromResult(new Dictionary<string, string?>());
}
