using System.Text;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Files;

namespace Torqd.Api.Forms;

/// <summary>
/// One-time copy of the filled forms kept in the File Room under ISO Compliance documents / 06_Test_Data_Projects into Filled Forms.
/// The File Room files are only read. Every copy keeps its exact file name; its reference is the folder it came from.
/// Run with: dotnet Torqd.Api.dll --import-filled [--dry-run]
/// </summary>
public static class FilledImport
{
    /// <summary>Top folder under 06_Test_Data_Projects (lower case) to the Filled Forms section it goes to.</summary>
    internal static readonly Dictionary<string, (string Kind, string Label)> Sections = new()
    {
        ["validation documents"] = (FormKind.Validation, "Validation"),
        ["development_documents"] = (FormKind.Development, "Development"),
        ["salt_spray_test reports"] = (FormKind.SaltSpray, "Salt Spray Test Reports"),
        ["supplier_comparisions"] = (FormKind.Supplier, "Supplier Comparisons"),
    };
    internal static readonly string[] SkipExtensions = [".rar", ".jpg"];

    public record Item(StoredFile File, string Folder, string Kind, string Label);

    public static async Task<int> RunAsync(IServiceProvider services, bool dryRun, string authorEmail = "sparnell@dm-access.com", int batch = 50, int retries = 20, int retryWaitMs = 15000)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<TorqdDb>();
        var iso = await db.Folders.AsNoTracking().SingleAsync(f => f.ParentId == null && f.NameKey == "iso compliance documents");
        var root = await db.Folders.AsNoTracking().SingleAsync(f => f.ParentId == iso.Id && f.NameKey == "06_test_data_projects");
        var folders = await db.Folders.AsNoTracking().ToListAsync();
        var byParent = folders.ToLookup(f => f.ParentId);

        var plan = new List<Item>();
        var skipped = new Dictionary<string, int>();
        void Skip(string why) => skipped[why] = skipped.GetValueOrDefault(why) + 1;
        async Task Walk(Guid folderId, string path, (string Kind, string Label)? section)
        {
            foreach (var f in await db.Files.AsNoTracking().Where(x => x.FolderId == folderId && x.Scope == FileScope.Files && x.ArchivedAt == null).OrderBy(x => x.NameKey).ToListAsync())
            {
                var s = section;
                if (s is null && f.NameKey.StartsWith("lst-dev-001")) s = (FormKind.Development, "Development");
                if (s is null) Skip($"not in a mapped folder ({path})");
                else if (f.Name.StartsWith("~$")) Skip("Excel lock file (~$)");
                else if (SkipExtensions.Contains(Path.GetExtension(f.NameKey))) Skip($"{Path.GetExtension(f.NameKey)} file");
                else plan.Add(new(f, path, s.Value.Kind, s.Value.Label));
            }
            foreach (var c in byParent[folderId].OrderBy(c => c.NameKey))
                await Walk(c.Id, path + " / " + c.Name, section ?? (Sections.TryGetValue(c.NameKey, out var m) ? m : null));
        }
        await Walk(root.Id, root.Name, null);

        var filledBefore = await db.FilledForms.CountAsync();
        Console.WriteLine($"Filled forms before: {filledBefore}");
        foreach (var g in plan.GroupBy(p => p.Label)) Console.WriteLine($"Plan {g.Key}: {g.Count()}");
        foreach (var s in skipped) Console.WriteLine($"Skip {s.Key}: {s.Value}");

        var user = await db.Users.AsNoTracking().Where(u => u.IsActive && u.Email == authorEmail).FirstAsync();
        var actor = new Actor(user.Id, user.DisplayName);

        // Already in Filled Forms: same section, same reference (source folder) and same file name.
        var existing = (await (from ff in db.FilledForms join f in db.Files on ff.FileId equals f.Id join t in db.FormTemplates on ff.TemplateId equals t.Id
                               select new { t.Kind, ff.Reference, f.NameKey }).ToListAsync())
            .Select(x => (x.Kind, x.Reference, x.NameKey)).ToHashSet();
        var todo = plan.Where(p => !existing.Contains((p.Kind, p.Folder, p.File.NameKey))).ToList();
        Console.WriteLine($"Already in Filled Forms (skipped): {plan.Count - todo.Count}");
        if (dryRun) { Console.WriteLine($"Dry run: would copy {todo.Count}"); return 0; }

        var templates = new Dictionary<string, Guid>();
        foreach (var (kind, label) in Sections.Values)
            templates[kind] = await PlaceholderAsync(sp, kind, label, actor);

        int done = 0, failed = 0;
        var retryWait = TimeSpan.FromMilliseconds(retryWaitMs);
        foreach (var chunk in todo.Chunk(batch))
        {
            using var s2 = services.CreateScope();
            var db2 = s2.ServiceProvider.GetRequiredService<TorqdDb>();
            var store = s2.ServiceProvider.GetRequiredService<IFileStore>();
            var files = s2.ServiceProvider.GetRequiredService<FileService>();
            foreach (var p in chunk)
            {
                // The same filled form id on every try, so a retry after a lost connection picks up the file already saved instead of leaving a stray copy.
                var filled = new FilledForm { TemplateId = templates[p.Kind], Reference = p.Folder, TemplateVersion = 1, CreatedByName = actor.Name, UpdatedByName = actor.Name };
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        db2.ChangeTracker.Clear();
                        var v = await db2.FileVersions.AsNoTracking().FirstAsync(x => x.FileId == p.File.Id && x.Number == p.File.CurrentVersion);
                        var ms = new MemoryStream();
                        await using (var src = await store.OpenReadAsync(v.StorageKey, default)) await src.CopyToAsync(ms);
                        ms.Position = 0;
                        var r = await files.AddOwnedAsync(FileScope.Filled, filled.Id, null, p.File.Name, ms, actor, $"Copied from the File Room: {p.Folder}", default);
                        if (r.File is null) { failed++; Console.WriteLine($"FAIL {p.Folder} / {p.File.Name}: {r.Message}"); break; }
                        filled.FileId = r.File.Id;
                        if (!await db2.FilledForms.AnyAsync(x => x.Id == filled.Id)) { db2.FilledForms.Add(filled); await db2.SaveChangesAsync(); }
                        done++;
                        break;
                    }
                    catch (Exception e) when (attempt < retries)
                    {
                        Console.WriteLine($"RETRY {attempt} {p.Folder} / {p.File.Name}: {e.GetType().Name}");
                        await Task.Delay(retryWait);
                    }
                    catch (Exception e) { failed++; Console.WriteLine($"FAIL {p.Folder} / {p.File.Name}: {e.GetType().Name}: {e.Message}"); break; }
                }
            }
            Console.WriteLine($"Progress {done + failed}/{todo.Count} (copied {done}, failed {failed})");
        }
        Console.WriteLine($"Copied {done}, failed {failed}. Filled forms after: {await db.FilledForms.CountAsync()}");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>The blank the copies hang from, since the files don't say which blank they came from. Retired, so it can't be filled and stays out of the Blank Forms list.</summary>
    internal static async Task<Guid> PlaceholderAsync(IServiceProvider sp, string kind, string label, Actor actor, string? description = null)
    {
        var db = sp.GetRequiredService<TorqdDb>();
        var title = $"Imported – {label}";
        var key = title.ToLowerInvariant();
        if (await db.FormTemplates.FirstOrDefaultAsync(t => t.TitleKey == key) is { } have) return have.Id;
        var t = new FormTemplate
        {
            Title = title, TitleKey = key, Kind = kind, Category = label, IsRetired = true,
            Description = description ?? "Holds the filled forms copied from the File Room (ISO Compliance documents / 06_Test_Data_Projects). Not a real blank.",
            SortOrder = (await db.FormTemplates.MaxAsync(x => (int?)x.SortOrder) ?? 0) + 1, CreatedByName = actor.Name, UpdatedByName = actor.Name,
        };
        var text = $"Placeholder blank for filled forms copied from the File Room (ISO Compliance documents / 06_Test_Data_Projects), section {label}.";
        var r = await sp.GetRequiredService<FileService>().AddOwnedAsync(FileScope.Form, t.Id, null, $"{title}.txt", new MemoryStream(Encoding.UTF8.GetBytes(text)), actor, "Blank form", default);
        if (r.File is null) throw new InvalidOperationException(r.Message);
        t.FileId = r.File.Id;
        db.FormTemplates.Add(t);
        await db.SaveChangesAsync();
        Console.WriteLine($"Created placeholder blank {title}");
        return t.Id;
    }
}
