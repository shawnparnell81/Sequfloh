using System.Collections.Concurrent;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Files;
using Torqd.Api.Services;

namespace Torqd.Api.Messages;

public record DirectStart(Guid UserId);
public record GroupSave(string Name, List<Guid>? MemberIds);
public record MembersAdd(List<Guid> UserIds);
public record MessageEdit(string Body);
public record ReactionToggle(string Emoji);
public record AttachmentSave(Guid? FolderId, bool AsNewVersion = false);

/// <summary>
/// Direct and group messages. People only ever see conversations they belong to; who can message at all, start groups
/// and remove other people's messages comes from their role's permissions.
/// </summary>
public static class MessageEndpoints
{
    public const string FileScopeMessage = "message";
    public const int MaxBody = 4000;
    public const long MaxFileBytes = 100L * 1024 * 1024;
    public const int MaxPins = 20;
    static readonly TimeSpan TypingFor = TimeSpan.FromSeconds(6);
    /// <summary>Who is typing where. Kept in memory only: it is gone in seconds anyway.</summary>
    static readonly ConcurrentDictionary<(Guid Conv, Guid User), (string Name, DateTime At)> Typing = new();

    public static void MapMessages(WebApplication app)
    {
        var g = app.MapGroup("/api/messages");

        // People who can be messaged: active users whose roles allow messages.
        g.MapGet("/people", async (TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            return Results.Ok(await Messagers(db).Where(u => u.Id != me.Id).OrderBy(u => u.DisplayName).Select(u => new { u.Id, u.DisplayName }).ToListAsync());
        }).RequireAny(Permissions.MessagesUse);

        g.MapGet("/conversations", async (TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            return Results.Ok(await ListAsync(db, me.Id));
        }).RequireAny(Permissions.MessagesUse);

        g.MapGet("/unread", async (TorqdDb db, CurrentUser current) =>
        {
            var me = await current.GetAsync();
            if (me is null || !await current.HasAsync(Permissions.MessagesUse)) return Results.Ok(new { total = 0, conversations = 0 });
            var counts = await UnreadQuery(db, me.Id).GroupBy(m => m.ConversationId).Select(x => x.Count()).ToListAsync();
            return Results.Ok(new { total = counts.Sum(), conversations = counts.Count });
        }).RequireAny();

        g.MapPost("/direct", async (DirectStart req, TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            if (req.UserId == me.Id) return Validate.Problem("Pick someone else to message.");
            var other = await Messagers(db).FirstOrDefaultAsync(u => u.Id == req.UserId);
            if (other is null) return Validate.Problem("That person can't use messages.", 404);
            var key = DirectKey(me.Id, other.Id);
            var c = await db.Conversations.FirstOrDefaultAsync(x => x.DirectKey == key);
            if (c is null)
            {
                c = new Conversation { Kind = ConversationKind.Direct, DirectKey = key, CreatedById = me.Id, CreatedByName = me.DisplayName };
                db.Conversations.Add(c);
                db.ConversationMembers.AddRange(new ConversationMember { ConversationId = c.Id, UserId = me.Id }, new ConversationMember { ConversationId = c.Id, UserId = other.Id });
                try { await db.SaveChangesAsync(); }
                catch (DbUpdateException e) when (FileService.IsUnique(e))
                {
                    db.ChangeTracker.Clear();
                    c = await db.Conversations.FirstAsync(x => x.DirectKey == key);
                }
            }
            return Results.Ok(new { id = c.Id });
        }).RequireAny(Permissions.MessagesUse);

        g.MapPost("/groups", async (GroupSave req, TorqdDb db, CurrentUser current, AuditTrail audit) =>
        {
            var me = (await current.GetAsync())!;
            if (Validate.Required(req.Name, "Group name", 120) is { } err) return Validate.Problem(err);
            var ids = (req.MemberIds ?? []).Where(i => i != me.Id).Distinct().ToList();
            var members = await Messagers(db).Where(u => ids.Contains(u.Id)).Select(u => new { u.Id, u.DisplayName }).ToListAsync();
            var c = new Conversation { Kind = ConversationKind.Group, Name = req.Name.Trim(), CreatedById = me.Id, CreatedByName = me.DisplayName };
            db.Conversations.Add(c);
            db.ConversationMembers.Add(new ConversationMember { ConversationId = c.Id, UserId = me.Id, IsOwner = true });
            foreach (var m in members) db.ConversationMembers.Add(new ConversationMember { ConversationId = c.Id, UserId = m.Id, LastReadAt = DateTime.UnixEpoch });
            db.Messages.Add(System(c.Id, $"{me.DisplayName} started {c.Name}{(members.Count > 0 ? $" with {string.Join(", ", members.Select(m => m.DisplayName))}" : "")}."));
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "conversation", c.Id.ToString(), $"Started group {c.Name}");
            return Results.Created($"/api/messages/conversations/{c.Id}", new { id = c.Id });
        }).RequireAny(Permissions.MessagesGroups);

        // The chat on a work order: one per order; opening it joins you.
        g.MapPost("/wo/{woId:guid}", async (Guid woId, TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            if (!await current.HasAsync(Permissions.WoView)) return Results.NotFound();
            var wo = await db.WorkOrders.AsNoTracking().Where(w => w.Id == woId).Select(w => new { w.Id, w.Number }).FirstOrDefaultAsync();
            if (wo is null) return Results.NotFound();
            var c = await JoinLinkedAsync(db, me, x => x.WorkOrderId == woId,
                () => new Conversation { Kind = ConversationKind.WorkOrder, WorkOrderId = woId, Name = Cap(wo.Number) }, announce: false);
            return Results.Ok(new { id = c.Id });
        }).RequireAny(Permissions.MessagesUse);

        // One open channel per product line; anyone who uses messages can join or leave.
        g.MapGet("/channels", async (TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var lines = await db.ProductLines.AsNoTracking().Where(p => !p.IsHidden).OrderBy(p => p.SortOrder).ThenBy(p => p.Name).Select(p => new { p.Id, p.Name, p.Description }).ToListAsync();
            var chans = await db.Conversations.AsNoTracking().Where(c => c.ProductLineId != null)
                .Select(c => new { c.Id, c.ProductLineId, members = db.ConversationMembers.Count(m => m.ConversationId == c.Id), joined = db.ConversationMembers.Any(m => m.ConversationId == c.Id && m.UserId == me.Id) }).ToListAsync();
            return Results.Ok(lines.Select(p =>
            {
                var ch = chans.FirstOrDefault(c => c.ProductLineId == p.Id);
                return new { productLineId = p.Id, p.Name, p.Description, conversationId = ch?.Id, members = ch?.members ?? 0, joined = ch?.joined ?? false };
            }));
        }).RequireAny(Permissions.MessagesUse);

        g.MapPost("/channels/{lineId:guid}/join", async (Guid lineId, TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var line = await db.ProductLines.AsNoTracking().FirstOrDefaultAsync(p => p.Id == lineId && !p.IsHidden);
            if (line is null) return Results.NotFound();
            var c = await JoinLinkedAsync(db, me, x => x.ProductLineId == lineId,
                () => new Conversation { Kind = ConversationKind.Channel, ProductLineId = lineId, Name = Cap(line.Name) }, announce: true);
            return Results.Ok(new { id = c.Id });
        }).RequireAny(Permissions.MessagesUse);

        g.MapGet("/conversations/{id:guid}", async (Guid id, TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var c = await db.Conversations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (c is null || !await IsMemberAsync(db, id, me.Id)) return Results.NotFound();
            var members = await db.ConversationMembers.AsNoTracking().Where(m => m.ConversationId == id)
                .Join(db.Users, m => m.UserId, u => u.Id, (m, u) => new { u.Id, u.DisplayName, u.IsActive, m.IsOwner, m.JoinedAt }).OrderByDescending(m => m.IsOwner).ThenBy(m => m.DisplayName).ToListAsync();
            var files = await db.MessageAttachments.AsNoTracking()
                .Join(db.Messages.Where(m => m.ConversationId == id && m.DeletedAt == null), a => a.MessageId, m => m.Id, (a, m) => new { a.Id, a.FileId, a.Name, a.Version, a.Size, m.SenderName, m.CreatedAt, messageId = m.Id })
                .OrderByDescending(a => a.CreatedAt).ToListAsync();
            var pinned = await db.Messages.AsNoTracking().Where(m => m.ConversationId == id && m.PinnedAt != null && m.DeletedAt == null)
                .OrderByDescending(m => m.PinnedAt).Take(MaxPins).Select(m => new { m.Id, m.SenderName, m.Body, m.CreatedAt, m.PinnedAt, m.PinnedByName }).ToListAsync();
            return Results.Ok(new
            {
                c.Id, c.Kind, name = await NameForAsync(db, c, me.Id), c.CreatedByName, c.CreatedAt, members, files, pinned, c.WorkOrderId, c.ProductLineId,
                canManage = c.Kind == ConversationKind.Group && (members.Any(m => m.Id == me.Id && m.IsOwner) || await current.HasAsync(Permissions.MessagesGroups)),
                canModerate = await current.HasAsync(Permissions.MessagesManage),
            });
        }).RequireAny(Permissions.MessagesUse);

        g.MapPut("/conversations/{id:guid}", async (Guid id, GroupSave req, TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var c = await db.Conversations.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null || !await IsMemberAsync(db, id, me.Id)) return Results.NotFound();
            if (!await CanManageAsync(db, current, c, me.Id)) return Validate.Problem("Only the group's owner, or someone allowed to manage groups, can rename it.", 403);
            if (Validate.Required(req.Name, "Group name", 120) is { } err) return Validate.Problem(err);
            if (c.Name != req.Name.Trim()) { db.Messages.Add(System(id, $"{me.DisplayName} renamed the group to {req.Name.Trim()}.")); c.Name = req.Name.Trim(); }
            await db.SaveChangesAsync();
            return Results.Ok(new { id });
        }).RequireAny(Permissions.MessagesUse);

        g.MapPost("/conversations/{id:guid}/members", async (Guid id, MembersAdd req, TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var c = await db.Conversations.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null || !await IsMemberAsync(db, id, me.Id)) return Results.NotFound();
            if (!await CanManageAsync(db, current, c, me.Id)) return Validate.Problem("Only the group's owner, or someone allowed to manage groups, can add people.", 403);
            var have = await db.ConversationMembers.Where(m => m.ConversationId == id).Select(m => m.UserId).ToListAsync();
            var add = await Messagers(db).Where(u => req.UserIds.Contains(u.Id) && !have.Contains(u.Id)).Select(u => new { u.Id, u.DisplayName }).ToListAsync();
            if (add.Count == 0) return Validate.Problem("Pick at least one person who isn't in the group yet.");
            foreach (var u in add) db.ConversationMembers.Add(new ConversationMember { ConversationId = id, UserId = u.Id, LastReadAt = DateTime.UnixEpoch });
            db.Messages.Add(System(id, $"{me.DisplayName} added {string.Join(", ", add.Select(u => u.DisplayName))}."));
            c.LastMessageAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { added = add.Count });
        }).RequireAny(Permissions.MessagesUse);

        // Remove someone (owner or group manager) or leave (yourself).
        g.MapDelete("/conversations/{id:guid}/members/{userId:guid}", async (Guid id, Guid userId, TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var c = await db.Conversations.FirstOrDefaultAsync(x => x.Id == id);
            if (c is null || !await IsMemberAsync(db, id, me.Id)) return Results.NotFound();
            if (c.Kind == ConversationKind.Direct) return Validate.Problem("Direct conversations always keep both people.", 409);
            if (userId != me.Id && !await CanManageAsync(db, current, c, me.Id)) return Validate.Problem("Only the group's owner, or someone allowed to manage groups, can remove people.", 403);
            var m = await db.ConversationMembers.FirstOrDefaultAsync(x => x.ConversationId == id && x.UserId == userId);
            if (m is null) return Results.NotFound();
            var name = await db.Users.Where(u => u.Id == userId).Select(u => u.DisplayName).FirstAsync();
            db.ConversationMembers.Remove(m);
            db.Messages.Add(System(id, userId == me.Id ? $"{name} left." : $"{me.DisplayName} removed {name}."));
            await db.SaveChangesAsync();
            // The owner left: the longest-standing member becomes the owner.
            if (m.IsOwner && await db.ConversationMembers.Where(x => x.ConversationId == id).OrderBy(x => x.JoinedAt).FirstOrDefaultAsync() is { } next) { next.IsOwner = true; await db.SaveChangesAsync(); }
            return Results.NoContent();
        }).RequireAny(Permissions.MessagesUse);

        g.MapGet("/conversations/{id:guid}/messages", async (Guid id, DateTime? before, int? take, TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            if (!await IsMemberAsync(db, id, me.Id)) return Results.NotFound();
            var n = Math.Clamp(take ?? 100, 1, 300);
            var q = db.Messages.AsNoTracking().Where(m => m.ConversationId == id);
            if (before is { } b) q = q.Where(m => m.CreatedAt < b.ToUniversalTime());
            var page = await q.OrderByDescending(m => m.CreatedAt).Take(n + 1).ToListAsync();
            var more = page.Count > n;
            page = page.Take(n).OrderBy(m => m.CreatedAt).ToList();
            var ids = page.Select(m => m.Id).ToList();
            var atts = await db.MessageAttachments.AsNoTracking().Where(a => ids.Contains(a.MessageId)).ToListAsync();
            var reacts = await db.MessageReactions.AsNoTracking().Where(r => ids.Contains(r.MessageId)).OrderBy(r => r.CreatedAt).ToListAsync();
            var readers = await db.ConversationMembers.AsNoTracking().Where(m => m.ConversationId == id && m.UserId != me.Id).Select(m => m.LastReadAt).ToListAsync();
            return Results.Ok(new
            {
                more,
                typing = TypingIn(id, me.Id),
                messages = page.Select(m => new
                {
                    m.Id, m.Kind, m.SenderId, m.SenderName, body = m.DeletedAt is null ? m.Body : "", m.CreatedAt, m.EditedAt, deleted = m.DeletedAt is not null, mine = m.SenderId == me.Id,
                    m.PinnedAt, m.PinnedByName,
                    // Seen by everyone else (for your own messages).
                    seen = m.SenderId == me.Id && readers.Count > 0 && readers.All(r => r >= m.CreatedAt),
                    attachments = m.DeletedAt is null ? atts.Where(a => a.MessageId == m.Id).Select(a => new { a.Id, a.FileId, a.Name, a.Version, a.Size }) : [],
                    reactions = reacts.Where(r => r.MessageId == m.Id).GroupBy(r => r.Emoji).Select(x => new { emoji = x.Key, count = x.Count(), mine = x.Any(r => r.UserId == me.Id), names = x.Select(r => r.UserName) }),
                }),
            });
        }).RequireAny(Permissions.MessagesUse);

        g.MapPost("/conversations/{id:guid}/read", async (Guid id, TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var m = await Memberships(db, me.Id).FirstOrDefaultAsync(x => x.ConversationId == id);
            if (m is null) return Results.NotFound();
            m.LastReadAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAny(Permissions.MessagesUse);

        // The composer says "I'm typing" every few seconds while someone types; others see it with the next refresh.
        g.MapPost("/conversations/{id:guid}/typing", async (Guid id, TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            if (!await IsMemberAsync(db, id, me.Id)) return Results.NotFound();
            Typing[(id, me.Id)] = (me.DisplayName, DateTime.UtcNow);
            return Results.NoContent();
        }).RequireAny(Permissions.MessagesUse);

        // Send: a form with "body" and any number of "file" parts. Files keep their exact names.
        g.MapPost("/conversations/{id:guid}/messages", async (Guid id, HttpRequest request, TorqdDb db, FileService files, CurrentUser current, CancellationToken ct) =>
        {
            var me = (await current.GetAsync())!;
            var c = await db.Conversations.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (c is null || !await IsMemberAsync(db, id, me.Id)) return Results.NotFound();
            if (!request.HasFormContentType) return Validate.Problem("Send the message as a form.");
            var form = await request.ReadFormAsync(ct);
            var body = (form["body"].ToString() ?? "").Trim();
            if (body.Length > MaxBody) return Validate.Problem($"Messages can be up to {MaxBody} characters.");
            if (body.Length == 0 && form.Files.Count == 0) return Validate.Problem("Type a message or attach a file.");
            if (form.Files.Count > 0 && form.Files.Any(f => f.Length > MaxFileBytes)) return Validate.Problem("Files can be up to 100 MB each.");
            foreach (var f in form.Files) if (FileNames.Problem(Path.GetFileName(f.FileName)) is { } p) return Validate.Problem($"{Path.GetFileName(f.FileName)}: {p}");

            var msg = new Message { ConversationId = id, SenderId = me.Id, SenderName = me.DisplayName, Body = body };
            db.Messages.Add(msg);
            if (c.Kind is ConversationKind.WorkOrder or ConversationKind.Channel && body.Contains('@')) await AddMentionedAsync(db, c, body, msg.CreatedAt, ct);
            var actor = new Actor(me.Id, me.DisplayName);
            foreach (var f in form.Files)
            {
                var name = Path.GetFileName(f.FileName);
                await using var s = f.OpenReadStream();
                var r = await files.AddOwnedAsync(FileScopeMessage, id, null, name, s, actor, "Sent in a message", ct);
                if (r.Outcome == "conflict" && r.File is not null)
                {
                    await using var s2 = f.OpenReadStream();
                    r = await files.AddVersionAsync(r.File, s2, actor, "Sent again in a message", ct);
                }
                if (r.File is null || r.Outcome is not ("created" or "versioned")) return Validate.Problem(r.Message ?? $"Couldn't store {name}.", 409);
                db.MessageAttachments.Add(new MessageAttachment { MessageId = msg.Id, FileId = r.File.Id, Version = r.File.CurrentVersion, Name = r.File.Name, Size = r.File.Size });
            }
            c.LastMessageAt = msg.CreatedAt;
            var mine = await db.ConversationMembers.FirstAsync(x => x.ConversationId == id && x.UserId == me.Id, ct);
            mine.LastReadAt = msg.CreatedAt;
            await db.SaveChangesAsync(ct);
            Typing.TryRemove((id, me.Id), out _);
            return Results.Created($"/api/messages/conversations/{id}/messages", new { id = msg.Id });
        }).RequireAny(Permissions.MessagesUse);

        g.MapPut("/{mid:guid}", async (Guid mid, MessageEdit req, TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var m = await db.Messages.FirstOrDefaultAsync(x => x.Id == mid);
            if (m is null || !await IsMemberAsync(db, m.ConversationId, me.Id)) return Results.NotFound();
            if (m.SenderId != me.Id || m.Kind != MessageKind.Text || m.DeletedAt is not null) return Validate.Problem("You can only edit your own messages.", 403);
            var body = (req.Body ?? "").Trim();
            if (body.Length > MaxBody) return Validate.Problem($"Messages can be up to {MaxBody} characters.");
            if (body.Length == 0 && !await db.MessageAttachments.AnyAsync(a => a.MessageId == mid)) return Validate.Problem("A message needs some text. Delete it instead.");
            if (m.Body != body) { m.Body = body; m.EditedAt = DateTime.UtcNow; await db.SaveChangesAsync(); }
            return Results.Ok(new { id = mid });
        }).RequireAny(Permissions.MessagesUse);

        // Delete your own message, or anyone's with the moderate permission. Its files are removed unless another message still uses them.
        g.MapDelete("/{mid:guid}", async (Guid mid, TorqdDb db, FileService files, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            var me = (await current.GetAsync())!;
            var m = await db.Messages.FirstOrDefaultAsync(x => x.Id == mid, ct);
            if (m is null || !await IsMemberAsync(db, m.ConversationId, me.Id)) return Results.NotFound();
            if (m.Kind != MessageKind.Text || m.DeletedAt is not null) return Validate.Problem("That message can't be deleted.", 409);
            var moderator = m.SenderId != me.Id;
            if (moderator && !await current.HasAsync(Permissions.MessagesManage)) return Validate.Problem("You can only delete your own messages.", 403);
            var atts = await db.MessageAttachments.Where(a => a.MessageId == mid).ToListAsync(ct);
            m.DeletedAt = DateTime.UtcNow; m.Body = ""; m.PinnedAt = null; m.PinnedByName = null;
            db.MessageAttachments.RemoveRange(atts);
            await db.MessageReactions.Where(r => r.MessageId == mid).ExecuteDeleteAsync(ct);
            await db.SaveChangesAsync(ct);
            foreach (var fid in atts.Select(a => a.FileId).Distinct())
                if (!await db.MessageAttachments.AnyAsync(a => a.FileId == fid, ct) && await db.Files.FirstOrDefaultAsync(f => f.Id == fid, ct) is { } f)
                    await files.DeleteFileAsync(f, ct);
            if (moderator) await audit.RecordAsync("delete", "message", mid.ToString(), $"Removed a message from {m.SenderName}");
            return Results.NoContent();
        }).RequireAny(Permissions.MessagesUse);

        // Pin or unpin a message for everyone in the conversation.
        g.MapPost("/{mid:guid}/pin", async (Guid mid, TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var m = await db.Messages.FirstOrDefaultAsync(x => x.Id == mid);
            if (m is null || !await IsMemberAsync(db, m.ConversationId, me.Id)) return Results.NotFound();
            if (m.DeletedAt is not null || m.Kind != MessageKind.Text) return Validate.Problem("That message can't be pinned.", 409);
            if (m.PinnedAt is null)
            {
                if (await db.Messages.CountAsync(x => x.ConversationId == m.ConversationId && x.PinnedAt != null && x.DeletedAt == null) >= MaxPins)
                    return Validate.Problem($"A conversation can have up to {MaxPins} pinned messages. Unpin one first.", 409);
                m.PinnedAt = DateTime.UtcNow; m.PinnedByName = me.DisplayName;
            }
            else { m.PinnedAt = null; m.PinnedByName = null; }
            await db.SaveChangesAsync();
            return Results.Ok(new { pinned = m.PinnedAt is not null });
        }).RequireAny(Permissions.MessagesUse);

        g.MapPost("/{mid:guid}/reactions", async (Guid mid, ReactionToggle req, TorqdDb db, CurrentUser current) =>
        {
            var me = (await current.GetAsync())!;
            var m = await db.Messages.AsNoTracking().FirstOrDefaultAsync(x => x.Id == mid);
            if (m is null || !await IsMemberAsync(db, m.ConversationId, me.Id)) return Results.NotFound();
            if (m.DeletedAt is not null || m.Kind != MessageKind.Text) return Validate.Problem("That message can't take reactions.", 409);
            var emoji = (req.Emoji ?? "").Trim();
            if (!IsEmoji(emoji)) return Validate.Problem("Pick an emoji.");
            var have = await db.MessageReactions.FirstOrDefaultAsync(r => r.MessageId == mid && r.UserId == me.Id && r.Emoji == emoji);
            if (have is not null) db.MessageReactions.Remove(have);
            else db.MessageReactions.Add(new MessageReaction { MessageId = mid, UserId = me.Id, Emoji = emoji, UserName = me.DisplayName });
            await db.SaveChangesAsync();
            return Results.Ok(new { on = have is null });
        }).RequireAny(Permissions.MessagesUse);

        g.MapGet("/attachments/{aid:guid}/content", async (Guid aid, int? v, bool? inline, TorqdDb db, IFileStore store, CurrentUser current, HttpResponse response, CancellationToken ct) =>
        {
            var (a, f, ver) = await AttachmentAsync(db, current, aid, v, ct);
            if (ver is null) return Results.NotFound();
            return inline == true ? await FileServing.InlineAsync(f!.Name, f.ContentType, ver.StorageKey, store, response, ct)
                : Results.File(await store.OpenReadAsync(ver.StorageKey, ct), f!.ContentType, f.Name);
        }).RequireAny(Permissions.MessagesUse);

        g.MapGet("/attachments/{aid:guid}/preview", async (Guid aid, TorqdDb db, IFileStore store, CurrentUser current, CancellationToken ct) =>
        {
            var (_, f, ver) = await AttachmentAsync(db, current, aid, null, ct);
            return ver is null ? Results.NotFound() : await FileServing.PreviewAsync(f!.Name, ver.StorageKey, ver.Size, store, ct);
        }).RequireAny(Permissions.MessagesUse);

        // Put a received file into the File Explorer, in the folder the person picks, under its exact name.
        g.MapPost("/attachments/{aid:guid}/save-to-files", async (Guid aid, AttachmentSave req, TorqdDb db, IFileStore store, FileService files, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            if (!await current.HasAsync(Permissions.FilesUpload)) return Validate.Problem("Saving into Files needs permission to upload files.", 403);
            var (_, f, ver) = await AttachmentAsync(db, current, aid, null, ct);
            if (ver is null) return Results.NotFound();
            if (req.FolderId is { } fo && !await db.Folders.AnyAsync(x => x.Id == fo, ct)) return Validate.Problem("That folder doesn't exist.", 404);
            var ms = new MemoryStream();
            await using (var src = await store.OpenReadAsync(ver.StorageKey, ct)) await src.CopyToAsync(ms, ct);
            ms.Position = 0;
            var r = await files.AddAsync(req.FolderId, f!.Name, ms, req.AsNewVersion ? AddMode.Version : AddMode.New, await FileEndpoints.ActorAsync(current), "Saved from a message", ct);
            if (r.Outcome == "conflict") return Results.Json(new { error = $"{f.Name} is already in that folder.", conflict = true, existingFileId = r.File?.Id }, statusCode: 409);
            if (r.File is null || r.Outcome is not ("created" or "versioned")) return Validate.Problem(r.Message ?? "Couldn't save it there.", 409);
            await audit.RecordAsync("create", "file", r.File.Id.ToString(), $"Saved {f.Name} from a message to Files");
            return Results.Ok(new { fileId = r.File.Id, outcome = r.Outcome, version = r.File.CurrentVersion });
        }).RequireAny(Permissions.MessagesUse);
    }

    // ---------- helpers ----------

    public static IQueryable<User> Messagers(TorqdDb db) => db.Users.AsNoTracking().Where(u => u.IsActive &&
        db.UserRoles.Any(ur => ur.UserId == u.Id && db.RolePermissions.Any(rp => rp.RoleId == ur.RoleId && rp.Permission == Permissions.MessagesUse)));

    static string[] TypingIn(Guid conv, Guid me)
    {
        var cutoff = DateTime.UtcNow - TypingFor;
        foreach (var k in Typing.Where(t => t.Value.At < cutoff).Select(t => t.Key).ToList()) Typing.TryRemove(k, out _);
        return Typing.Where(t => t.Key.Conv == conv && t.Key.User != me).Select(t => t.Value.Name).OrderBy(n => n).ToArray();
    }

    /// <summary>Unread messages that may @mention this person by name; check each with <see cref="MentionedNames"/>, since "@Ann" is also in "@Ann Lee".</summary>
    public static IQueryable<Message> UnreadMentions(TorqdDb db, Guid me, string displayName)
    {
        var tag = "@" + displayName;
        return UnreadQuery(db, me).Where(m => m.Body.Contains(tag));
    }

    static string Cap(string s) => s.Length > 120 ? s[..120] : s;

    /// <summary>Finds or makes the one conversation linked to a work order or product line, and joins you to it.</summary>
    static async Task<Conversation> JoinLinkedAsync(TorqdDb db, User me, Expression<Func<Conversation, bool>> which, Func<Conversation> make, bool announce)
    {
        var c = await db.Conversations.FirstOrDefaultAsync(which);
        if (c is null)
        {
            c = make();
            c.CreatedById = me.Id; c.CreatedByName = me.DisplayName;
            db.Conversations.Add(c);
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { db.ChangeTracker.Clear(); c = await db.Conversations.FirstAsync(which); } // made at the same moment by someone else
        }
        if (!await IsMemberAsync(db, c.Id, me.Id))
        {
            db.ConversationMembers.Add(new ConversationMember { ConversationId = c.Id, UserId = me.Id });
            if (announce) db.Messages.Add(System(c.Id, $"{me.DisplayName} joined."));
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { db.ChangeTracker.Clear(); } // joined at the same moment in another tab
        }
        return c;
    }

    /// <summary>In a work order chat or channel, @naming someone who hasn't joined brings them in, so the mention reaches their bell.</summary>
    static async Task AddMentionedAsync(TorqdDb db, Conversation c, string body, DateTime at, CancellationToken ct)
    {
        var have = db.ConversationMembers.Where(m => m.ConversationId == c.Id).Select(m => m.UserId);
        var q = Messagers(db).Where(u => !have.Contains(u.Id));
        if (c.Kind == ConversationKind.WorkOrder)
            q = q.Where(u => db.UserRoles.Any(ur => ur.UserId == u.Id && db.RolePermissions.Any(rp => rp.RoleId == ur.RoleId && rp.Permission == Permissions.WoView)));
        var candidates = await q.Select(u => new { u.Id, u.DisplayName }).ToListAsync(ct);
        // Every account's name, active or not, so "@Ann Lee" never enrolls "Ann" (the bell matches the same way).
        var everyone = await db.Users.Select(u => u.DisplayName).ToListAsync(ct);
        var mentioned = MentionedNames(body, everyone);
        var named = candidates.Where(u => mentioned.Contains(u.DisplayName)).ToList();
        if (named.Count == 0) return;
        // A millisecond before the message, so the mention counts as unread for them.
        foreach (var u in named) db.ConversationMembers.Add(new ConversationMember { ConversationId = c.Id, UserId = u.Id, JoinedAt = at, LastReadAt = at.AddMilliseconds(-1) });
        db.Messages.Add(new Message { ConversationId = c.Id, Kind = MessageKind.System, SenderName = "TORQ'D", Body = $"{string.Join(", ", named.Select(u => u.DisplayName))} joined from a mention.", CreatedAt = at.AddMilliseconds(1) });
    }

    public static string DirectKey(Guid a, Guid b) => string.CompareOrdinal(a.ToString(), b.ToString()) < 0 ? $"{a}:{b}" : $"{b}:{a}";

    public static Task<bool> IsMemberAsync(TorqdDb db, Guid conversationId, Guid userId) =>
        Memberships(db, userId).AnyAsync(m => m.ConversationId == conversationId);

    /// <summary>The conversations someone is in and may still read: work order chats drop out if they lose work order access.</summary>
    public static IQueryable<ConversationMember> Memberships(TorqdDb db, Guid userId) =>
        db.ConversationMembers.Where(m => m.UserId == userId &&
            (db.Conversations.Any(c => c.Id == m.ConversationId && c.Kind != ConversationKind.WorkOrder) ||
             db.UserRoles.Any(ur => ur.UserId == userId && db.RolePermissions.Any(rp => rp.RoleId == ur.RoleId && rp.Permission == Permissions.WoView))));

    /// <summary>Who a message @mentions, out of these names. The longest name wins, so "@Ann Lee" doesn't also mention Ann.</summary>
    public static HashSet<string> MentionedNames(string body, IEnumerable<string> names)
    {
        var found = new HashSet<string>();
        var taken = new bool[body.Length];
        foreach (var name in names.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().OrderByDescending(n => n.Length))
        {
            var tag = "@" + name;
            for (var i = body.IndexOf(tag, StringComparison.Ordinal); i >= 0; i = body.IndexOf(tag, i + 1, StringComparison.Ordinal))
            {
                var end = i + tag.Length;
                if (taken[i] || (end < body.Length && char.IsLetterOrDigit(body[end]))) continue;
                found.Add(name);
                for (var k = i; k < end; k++) taken[k] = true;
            }
        }
        return found;
    }

    static async Task<bool> CanManageAsync(TorqdDb db, CurrentUser current, Conversation c, Guid me) =>
        c.Kind == ConversationKind.Group && (await db.ConversationMembers.AnyAsync(m => m.ConversationId == c.Id && m.UserId == me && m.IsOwner) || await current.HasAsync(Permissions.MessagesGroups));

    public static IQueryable<Message> UnreadQuery(TorqdDb db, Guid me) =>
        Memberships(db, me)
            .Join(db.Messages, cm => cm.ConversationId, m => m.ConversationId, (cm, m) => new { cm, m })
            .Where(x => x.m.CreatedAt > x.cm.LastReadAt && x.m.SenderId != me && x.m.DeletedAt == null && x.m.Kind == MessageKind.Text)
            .Select(x => x.m);

    static Message System(Guid conversationId, string text) => new() { ConversationId = conversationId, Kind = MessageKind.System, SenderName = "TORQ'D", Body = text };

    /// <summary>Accepts a short emoji (one grapheme or a short sequence), not words.</summary>
    public static bool IsEmoji(string s) => s.Length is > 0 and <= 16 && !s.Any(char.IsWhiteSpace) && !s.Any(ch => ch < 128 && char.IsLetterOrDigit(ch)) && s.Any(ch => ch > 127);

    static async Task<string> NameForAsync(TorqdDb db, Conversation c, Guid me)
    {
        if (c.Kind != ConversationKind.Direct) return c.Name ?? "Group";
        return await db.ConversationMembers.Where(m => m.ConversationId == c.Id && m.UserId != me).Join(db.Users, m => m.UserId, u => u.Id, (m, u) => u.DisplayName).FirstOrDefaultAsync() ?? "Just you";
    }

    static async Task<object> ListAsync(TorqdDb db, Guid me)
    {
        var convs = await Memberships(db, me).AsNoTracking()
            .Join(db.Conversations, m => m.ConversationId, c => c.Id, (m, c) => new { c, m.LastReadAt }).ToListAsync();
        var ids = convs.Select(x => x.c.Id).ToList();
        var members = await db.ConversationMembers.AsNoTracking().Where(m => ids.Contains(m.ConversationId))
            .Join(db.Users, m => m.UserId, u => u.Id, (m, u) => new { m.ConversationId, u.Id, u.DisplayName }).ToListAsync();
        var last = await db.Messages.AsNoTracking().Where(m => ids.Contains(m.ConversationId))
            .GroupBy(m => m.ConversationId).Select(x => x.OrderByDescending(m => m.CreatedAt).First()).ToListAsync();
        var lastIds = last.Select(m => m.Id).ToList();
        var lastFiles = await db.MessageAttachments.AsNoTracking().Where(a => lastIds.Contains(a.MessageId)).GroupBy(a => a.MessageId).Select(x => new { x.Key, n = x.Count(), first = x.Min(a => a.Name) }).ToListAsync();
        var unread = await UnreadQuery(db, me).GroupBy(m => m.ConversationId).Select(x => new { x.Key, n = x.Count() }).ToListAsync();
        return convs.Select(x =>
        {
            var others = members.Where(m => m.ConversationId == x.c.Id && m.Id != me).Select(m => m.DisplayName).OrderBy(n => n).ToList();
            var lm = last.FirstOrDefault(m => m.ConversationId == x.c.Id);
            var lf = lm is null ? null : lastFiles.FirstOrDefault(f => f.Key == lm.Id);
            var preview = lm is null ? "" : lm.DeletedAt is not null ? "Message deleted" : lm.Body.Length > 0 ? lm.Body : lf is null ? "" : lf.n == 1 ? $"📎 {lf.first}" : $"📎 {lf.n} files";
            return new
            {
                x.c.Id, x.c.Kind, name = x.c.Kind != ConversationKind.Direct ? x.c.Name : others.FirstOrDefault() ?? "Just you", members = others,
                peerId = x.c.Kind == ConversationKind.Direct ? members.FirstOrDefault(m => m.ConversationId == x.c.Id && m.Id != me)?.Id : null,
                lastAt = lm?.CreatedAt ?? x.c.CreatedAt, lastFrom = lm is null || lm.Kind == MessageKind.System ? null : lm.SenderId == me ? "You" : lm.SenderName,
                preview = preview.Length > 140 ? preview[..140] + "…" : preview, unread = unread.FirstOrDefault(u => u.Key == x.c.Id)?.n ?? 0,
            };
        }).OrderByDescending(x => x.lastAt).ToList();
    }

    static async Task<(MessageAttachment? a, StoredFile? f, FileVersion? v)> AttachmentAsync(TorqdDb db, CurrentUser current, Guid aid, int? v, CancellationToken ct)
    {
        var me = (await current.GetAsync())!;
        var a = await db.MessageAttachments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == aid, ct);
        if (a is null) return (null, null, null);
        var convId = await db.Messages.Where(m => m.Id == a.MessageId).Select(m => m.ConversationId).FirstAsync(ct);
        if (!await IsMemberAsync(db, convId, me.Id)) return (null, null, null);
        var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == a.FileId, ct);
        if (f is null) return (null, null, null);
        var ver = await db.FileVersions.AsNoTracking().FirstOrDefaultAsync(x => x.FileId == f.Id && x.Number == (v ?? a.Version), ct);
        return (a, f, ver);
    }
}
