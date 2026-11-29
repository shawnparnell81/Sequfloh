using System.Text.Json;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;

namespace Torqd.Api.Forms.Built;

/// <summary>
/// The built-in template library carried over from QualGuard (284 templates) and the Excel form converter. Starting from a template or
/// converting a sheet only makes a new draft form; the library itself never changes and nothing is filled in.
/// </summary>
public static class BuiltFormLibrary
{
    public static void MapBuiltFormLibrary(this RouteGroupBuilder g)
    {
        g.MapGet("/library", () =>
        {
            var listed = HiddenTemplates.Listed.ToList();
            var categories = TemplateLibrary.Categories
                .Select(c => new { c.Code, c.Name, c.Description, count = listed.Count(t => t.Category == c.Code) })
                .Where(c => c.count > 0).ToList();
            var templates = listed.OrderBy(t => t.Title, StringComparer.OrdinalIgnoreCase)
                .Select(t => new { t.Key, t.Title, t.Category, t.Purpose, t.FieldCount, t.Tags }).ToList();
            return Results.Ok(new { version = TemplateLibrary.Version, categories, templates });
        }).RequireAny(Permissions.FormsManage);

        // A template opens by its own key (as in QualGuard), even one left out of the list.
        g.MapGet("/library/{key}", (string key) =>
        {
            if (TemplateLibrary.Find(key) is not { } t) return Results.NotFound();
            using var doc = JsonDocument.Parse(FormDefinitions.Serialize(t.Definition));
            return Results.Ok(new
            {
                t.Key, t.Title, t.Category, categoryName = TemplateLibrary.Category(t.Category).Name, t.Purpose, t.Scope, t.Instructions, t.FieldCount,
                definition = doc.RootElement.Clone(),
            });
        }).RequireAny(Permissions.FormsManage);

        // Converts the layout of an Excel form (labels, headed tables, fixed row labels) into a new draft. Cell values are not copied as data.
        g.MapPost("/import-excel", async (HttpRequest request, TorqdDb db, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Validate.Problem("Choose an Excel file.");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.GetFile("file") is not { } up) return Validate.Problem("Choose an Excel file.");
            if (!up.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) && !up.FileName.EndsWith(".xlsm", StringComparison.OrdinalIgnoreCase))
                return Validate.Problem("Only .xlsx or .xlsm workbooks can be converted.");
            if (up.Length > 20 * 1024 * 1024) return Validate.Problem("That workbook is over 20 MB.");
            FormDefinition def;
            try
            {
                await using var s = up.OpenReadStream();
                var ms = new MemoryStream(); await s.CopyToAsync(ms, ct); ms.Position = 0;
                def = ExcelFormImport.Convert(ms);
            }
            catch (FormulaException ex) { return Validate.Problem(ex.Message); }
            catch (Exception) { return Validate.Problem("That file couldn't be read as an Excel workbook."); }
            var title = form["title"].ToString();
            if (string.IsNullOrWhiteSpace(title)) title = Path.GetFileNameWithoutExtension(up.FileName);
            var req = new DesignSave(title, form["documentId"].ToString(), form["category"].ToString(), $"Converted from {Path.GetFileName(up.FileName)}", form["recordPrefix"].ToString(), null);
            return await BuiltFormEndpoints.CreateDesign(req, def, db, current, audit);
        }).RequireAny(Permissions.FormsManage);
    }
}
