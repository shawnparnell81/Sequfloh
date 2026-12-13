using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Services;

namespace Torqd.Api.Endpoints;

/// <summary>
/// Each person's own choices, stored on their account. A missing value means "use the company default or the usual order",
/// which is how the app behaves before anyone saves a choice.
/// </summary>
public static class UserPreferenceEndpoints
{
    public const int MaxJson = 100_000;
    static readonly string[] Themes = ["", "light", "dark", "system"];

    public static string Key(Guid id) => $"userpref.{id:D}";

    public static void MapUserPreferences(this WebApplication app)
    {
        app.MapGet("/api/me/preferences", async (TorqdDb db, CurrentUser current) =>
        {
            var me = await current.GetAsync();
            if (me is null) return Results.Unauthorized();
            var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == Key(me.Id));
            return Results.Ok(Parse(row?.Value));
        }).RequireAny();

        app.MapPut("/api/me/preferences", async (JsonElement body, TorqdDb db, CurrentUser current) =>
        {
            var me = await current.GetAsync();
            if (me is null) return Results.Unauthorized();
            if (body.ValueKind != JsonValueKind.Object) return Validate.Problem("Send the choices as an object.");
            var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == Key(me.Id));
            var doc = row is null ? new JsonObject() : Parse(row.Value);
            foreach (var p in body.EnumerateObject())
            {
                if (Apply(doc, p) is { } bad) return Validate.Problem(bad);
            }
            var json = doc.ToJsonString();
            if (json.Length > MaxJson) return Validate.Problem("That's too much to save.");
            if (doc.Count == 0)
            {
                if (row is not null) db.Settings.Remove(row);
            }
            else if (row is null) db.Settings.Add(new AppSetting { Key = Key(me.Id), Value = json });
            else row.Value = json;
            await db.SaveChangesAsync();
            return Results.Ok(doc);
        }).RequireAny();
    }

    static JsonObject Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new JsonObject();
        try { return JsonNode.Parse(json) as JsonObject ?? new JsonObject(); }
        catch { return new JsonObject(); }
    }

    static string? Apply(JsonObject doc, JsonProperty p)
    {
        switch (p.Name)
        {
            case "theme":
                if (p.Value.ValueKind == JsonValueKind.Null) { doc.Remove("theme"); return null; }
                var theme = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : "\0";
                if (!Themes.Contains(theme)) return "Pick light, dark, match system, or the company default.";
                doc["theme"] = theme;
                return null;
            case "look":
                if (p.Value.ValueKind == JsonValueKind.Null) { doc.Remove("look"); return null; }
                if (p.Value.ValueKind != JsonValueKind.Object) return "The look has to be an object.";
                var accent = p.Value.TryGetProperty("accent", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null;
                if (accent is not null && !System.Text.RegularExpressions.Regex.IsMatch(accent, "^#[0-9A-Fa-f]{6}$")) return "Pick an accent color like #2563eb.";
                var contrast = p.Value.TryGetProperty("contrast", out var c) && c.ValueKind == JsonValueKind.True;
                var soft = p.Value.TryGetProperty("soft", out var s) && s.ValueKind == JsonValueKind.True;
                doc["look"] = new JsonObject { ["accent"] = accent, ["contrast"] = contrast, ["soft"] = soft };
                return null;
            case "dateFormat":
                if (p.Value.ValueKind == JsonValueKind.Null) { doc.Remove("dateFormat"); return null; }
                var df = p.Value.GetString() ?? "";
                if (!MoreSettings.DateFormats.Contains(df)) return "Pick a date format from the list.";
                doc["dateFormat"] = df;
                return null;
            case "landing":
                if (p.Value.ValueKind == JsonValueKind.Null) { doc.Remove("landing"); return null; }
                var landing = p.Value.GetString() ?? "";
                if (!MoreSettings.Landings.Contains(landing)) return "Pick a start page from the list.";
                doc["landing"] = landing;
                return null;
            case "menuOrder":
                return Paths(doc, "menuOrder", p.Value, 40);
            case "pageOrder":
                return PathMap(doc, "pageOrder", p.Value);
            case "folderOrder":
                return IdMap(doc, "folderOrder", p.Value);
            default:
                return null;
        }
    }

    static string? Paths(JsonObject doc, string name, JsonElement v, int max)
    {
        if (v.ValueKind == JsonValueKind.Null) { doc.Remove(name); return null; }
        if (v.ValueKind != JsonValueKind.Array) return "The order has to be a list.";
        var arr = new JsonArray();
        foreach (var item in v.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } path || !path.StartsWith('/') || path.Length > 80) return "Each item has to be a page path.";
            arr.Add(path);
            if (arr.Count > max) return "That list is too long.";
        }
        doc[name] = arr;
        return null;
    }

    static string? PathMap(JsonObject doc, string name, JsonElement v)
    {
        if (v.ValueKind == JsonValueKind.Null) { doc.Remove(name); return null; }
        if (v.ValueKind != JsonValueKind.Object) return "The page order has to be an object.";
        var obj = new JsonObject();
        foreach (var prop in v.EnumerateObject())
        {
            if (prop.Name.Length > 40 || prop.Value.ValueKind != JsonValueKind.Array) return "Each tab's pages have to be a list.";
            var arr = new JsonArray();
            foreach (var item in prop.Value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } path || !path.StartsWith('/') || path.Length > 120) return "Each page has to be a path.";
                arr.Add(path);
                if (arr.Count > 40) return "That list is too long.";
            }
            obj[prop.Name] = arr;
            if (obj.Count > 20) return "That's too many tabs.";
        }
        doc[name] = obj;
        return null;
    }

    static string? IdMap(JsonObject doc, string name, JsonElement v)
    {
        if (v.ValueKind == JsonValueKind.Null) { doc.Remove(name); return null; }
        if (v.ValueKind != JsonValueKind.Object) return "The folder order has to be an object.";
        var obj = new JsonObject();
        foreach (var prop in v.EnumerateObject())
        {
            if (prop.Name != "root" && !Guid.TryParse(prop.Name, out _)) return "A folder order key has to be a folder.";
            if (prop.Value.ValueKind != JsonValueKind.Array) return "Each folder's order has to be a list.";
            var arr = new JsonArray();
            foreach (var item in prop.Value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || !Guid.TryParse(item.GetString(), out _)) return "Each folder id has to be an id.";
                arr.Add(item.GetString());
                if (arr.Count > 500) return "That folder list is too long.";
            }
            obj[prop.Name] = arr;
            if (obj.Count > 100) return "That's too many folders.";
        }
        doc[name] = obj;
        return null;
    }
}
