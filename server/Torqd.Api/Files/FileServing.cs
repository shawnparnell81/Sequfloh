using Microsoft.Net.Http.Headers;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;

namespace Torqd.Api.Files;

/// <summary>Download, inline view and structured preview of a stored file, shared by the File Explorer and work orders.</summary>
public static class FileServing
{
    public static async Task<IResult> InlineAsync(string name, string contentType, string storageKey, IFileStore store, HttpResponse response, CancellationToken ct)
    {
        if (!FileNames.Inline(name)) return Validate.Problem("This type opens by download.", 415);
        var cd = new ContentDispositionHeaderValue("inline");
        cd.SetHttpFileName(name);
        response.Headers.ContentDisposition = cd.ToString();
        response.Headers.XContentTypeOptions = "nosniff";
        return Results.Stream(await store.OpenReadAsync(storageKey, ct), contentType);
    }

    public static async Task<IResult> PreviewAsync(string name, string storageKey, long size, IFileStore store, CancellationToken ct)
    {
        var ext = FileNames.Extension(name);
        if (FileNames.Inline(name)) return Results.Ok(new { kind = ext == "pdf" ? "pdf" : "image" });
        if (ext is not ("csv" or "xlsx" or "xlsm" or "docx" or "docm" or "txt")) return Results.Ok(new { kind = "none" });
        if (size > Previews.MaxBytes) return Results.Ok(new { kind = "tooLarge" });
        try
        {
            await using var src = await store.OpenReadAsync(storageKey, ct);
            var ms = new MemoryStream();
            await src.CopyToAsync(ms, ct);
            ms.Position = 0;
            return ext switch
            {
                "csv" => Results.Ok(new { kind = "table", sheets = Previews.Csv(ms) }),
                "xlsx" or "xlsm" => Results.Ok(new { kind = "table", sheets = Previews.Excel(ms) }),
                "txt" => Results.Ok(new { kind = "text", paragraphs = new StreamReader(ms).ReadToEnd().Split('\n').Take(2000) }),
                _ => Results.Ok(new { kind = "text", paragraphs = Previews.Word(ms) }),
            };
        }
        catch
        {
            return Results.Ok(new { kind = "error" });
        }
    }
}
