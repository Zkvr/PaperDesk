using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using PaperDesk.Core;

namespace PaperDesk.Storage;

/// <summary>Explicit, reversible attachment change. Existing IDs must match the editor's last snapshot.</summary>
public sealed record AttachmentEdit(Guid[] Before, Guid[] After, NoteImage[] Restore);

/// <summary>One isolated account database. Notes and immutable outgoing snapshots commit together.</summary>
public sealed class NoteStore : INoteStore, IDisposable
{
    public const int MaxTextImportMiB = 16;
    private readonly SqliteConnection db;
    private readonly object gate = new();
    private readonly Guid owner;
    public event Action? Changed;
    // A null ID invalidates the library; a text edit invalidates one note.
    public event Action<Guid?>? Updated;

    private void Notify(Guid? edit = null)
    {
        Updated?.Invoke(edit);
        Changed?.Invoke();
    }
    static NoteStore() => SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());

    public NoteStore(string path, Guid ownerId = default)
    {
        owner = ownerId;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        try
        {
            db.Open();
            Exec("PRAGMA busy_timeout=5000;");
            using (var check = Command("PRAGMA quick_check"))
                if ((string?)check.ExecuteScalar() != "ok") throw new InvalidDataException(L.T("База повреждена. Исходный файл сохранён; восстановите резервную копию в другом профиле."));
            Exec("PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL;");
            using var migration = db.BeginTransaction();
            Exec("""
                CREATE TABLE IF NOT EXISTS notes(id TEXT PRIMARY KEY, json TEXT NOT NULL, generation INTEGER NOT NULL, dirty INTEGER NOT NULL, conflict TEXT);
                CREATE TABLE IF NOT EXISTS outbox(note_id TEXT PRIMARY KEY, operation_id TEXT NOT NULL UNIQUE, json TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS placements(id TEXT PRIMARY KEY, json TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS desktop_stacks(id TEXT PRIMARY KEY, json TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS recovery(id INTEGER PRIMARY KEY, json TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS purged(id TEXT PRIMARY KEY);
                CREATE TABLE IF NOT EXISTS note_images(note_id TEXT NOT NULL, id TEXT NOT NULL, png BLOB NOT NULL, layout TEXT, PRIMARY KEY(note_id,id));
                """);
            using (var layoutColumn = Command("SELECT 1 FROM pragma_table_info('note_images') WHERE name='layout'"))
                if (layoutColumn.ExecuteScalar() == null) Exec("ALTER TABLE note_images ADD COLUMN layout TEXT");
            Exec("PRAGMA user_version=1");
            migration.Commit();
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }

    public IReadOnlyList<LocalNote> All()
    {
        lock (gate)
        {
            using var c = Command("SELECT json,generation,dirty,conflict FROM notes");
            using var r = c.ExecuteReader(); var list = new List<LocalNote>();
            while (r.Read()) list.Add(ReadLocal(r));
            return list.OrderByDescending(x => x.Note.UpdatedAt).ToList();
        }
    }
    public LocalNote? Find(Guid id)
    {
        lock (gate)
        {
            using var c = Command("SELECT json,generation,dirty,conflict FROM notes WHERE id=$id", ("$id", id.ToString()));
            using var r = c.ExecuteReader(); return r.Read() ? ReadLocal(r) : null;
        }
    }
    public bool HasNotes()
    {
        lock (gate)
        {
            using var command = Command("SELECT 1 FROM notes LIMIT 1");
            return command.ExecuteScalar() != null;
        }
    }
    public void Save(Note note)
    {
        lock (gate) { using var tx = db.BeginTransaction(); SaveInternal(note); tx.Commit(); }
        Notify();
    }
    public Guid CreateSheet(Placement placement)
    {
        var note = new Note();
        lock (gate)
        {
            using var tx = db.BeginTransaction();
            SaveInternal(note);
            PutPlacement(placement with { NoteId = note.Id });
            tx.Commit();
        }
        Notify();
        return note.Id;
    }
    public Guid? Duplicate(Guid id)
    {
        Guid copyId;
        lock (gate)
        {
            if (Find(id)?.Note is not { DeletedAt: null } source) return null;
            using var tx = db.BeginTransaction();
            var copy = new Note
            {
                Title = string.IsNullOrWhiteSpace(source.Title) ? L.T("Копия заметки") : L.F("{0} — копия", source.Title),
                Body = source.Body,
                IsClip = source.IsClip
            };
            copyId = copy.Id;
            SaveInternal(copy);
            CopyPresentation(id, copyId);
            tx.Commit();
        }
        Notify();
        return copyId;
    }
    private void CopyPresentation(Guid id, Guid copyId)
    {
        PutPlacement(GetPlacement(id) with
        {
            NoteId = copyId, StackId = null, BesideStack = false, Visible = false, Favorite = false, Topmost = false
        });
        foreach (var (imageId, layout) in ImageLayouts(id))
        {
            var png = ReadImage(id, imageId) ?? throw new InvalidDataException("Missing attachment during duplication.");
            PutImage(new NoteImage(copyId, Guid.NewGuid(), png, layout));
        }
    }
    public bool SaveText(Guid id, string? title, string? body, string shownTitle, string shownBody,
        IReadOnlyDictionary<Guid, NoteImageLayout>? imageLayouts = null, AttachmentEdit? attachments = null)
    {
        if (title == null && body == null && attachments == null) return true;
        lock (gate)
        {
            using var tx = db.BeginTransaction();
            if (Find(id) is not { } row) return false;
            var current = row.Note;
            var updated = current with { Title = title ?? current.Title, Body = body ?? current.Body };
            // Restored images already have the original anchors. Shift only images in the old document.
            if (body != null && imageLayouts == null && current.Body != body) ShiftPictureAnchors(id, current.Body, body);
            if (attachments != null)
            {
                if (current.ArchivedAt != null || current.DeletedAt != null ||
                    (body != null && current.Body != shownBody && current.Body != body) ||
                    !ApplyAttachmentEdit(id, attachments)) return false;
            }
            else if (updated == current && imageLayouts is not { Count: > 0 }) return true;
            if (imageLayouts != null && current is { ArchivedAt: null, DeletedAt: null })
                foreach (var (imageId, layout) in imageLayouts)
                    PutImageLayout(id, imageId, layout);
            if (updated != current || attachments != null)
            {
                var divergence = (title != null && current.Title != shownTitle && current.Title != title)
                    || (body != null && current.Body != shownBody && current.Body != body);
                if (divergence) Recover(current);
                if (divergence && !row.Dirty && current.Revision > 0)
                    Put(new LocalNote(updated with { UpdatedAt = DateTimeOffset.UtcNow }, row.Generation + 1, true, current));
                else
                    SaveInternal(updated);
            }
            tx.Commit();
        }
        // Membership changes also invalidate thumbnails and the front of a clip.
        Notify(attachments == null ? id : null);
        return true;
    }

    private bool ApplyAttachmentEdit(Guid id, AttachmentEdit edit)
    {
        if (edit.After.Length > NoteImage.MaxPerNote || edit.After.Distinct().Count() != edit.After.Length ||
            !ImageIds(id).SequenceEqual(edit.Before)) return false;
        var added = edit.After.Except(edit.Before).ToHashSet();
        if (added.Count != edit.Restore.Length ||
            edit.Restore.Any(p => p.NoteId != id || !added.Remove(p.Id) || !BackupPng.IsIntact(p.Png))) return false;
        foreach (var removed in edit.Before.Except(edit.After))
            Exec("DELETE FROM note_images WHERE note_id=$note AND id=$id", ("$note", id.ToString()), ("$id", removed.ToString()));
        if (edit.Restore.Length == 0) return true;

        // rowid defines the cover image and the order for equal anchors. Reinsert only the
        // suffix after the first restored item to preserve that order on undo.
        var existing = ImageLayouts(id);
        var prefix = 0;
        while (prefix < existing.Count && existing[prefix].Id == edit.After[prefix]) prefix++;
        var suffix = edit.Restore.ToDictionary(picture => picture.Id);
        foreach (var (key, layout) in existing.Skip(prefix))
        {
            if (ReadImage(id, key) is not { } png) return false;
            suffix.Add(key, new(id, key, png, layout));
            Exec("DELETE FROM note_images WHERE note_id=$note AND id=$id", ("$note", id.ToString()), ("$id", key.ToString()));
        }
        foreach (var key in edit.After.Skip(prefix)) PutImage(suffix[key]);
        return true;
    }

    private void SaveInternal(Note note, bool preserveUpdatedAt = false)
    {
        if (IsPurged(note.Id)) return;
        var before = Find(note.Id);
        var n = note with
        {
            OwnerId = owner,
            Revision = before?.Note.Revision ?? 0,
            UpdatedAt = preserveUpdatedAt ? note.UpdatedAt : DateTimeOffset.UtcNow
        };
        var row = new LocalNote(n, (before?.Generation ?? 0) + 1, true, before?.Conflict);
        Put(row);
        if (row.Conflict == null && FindOutgoing(note.Id) is not { Rejected: false })
        {
            RemoveOutgoing(note.Id);
            Enqueue(row);
        }
    }
    private IReadOnlyList<Outgoing> Outbox()
    {
        lock (gate)
        {
            using var c = Command("SELECT json FROM outbox ORDER BY rowid");
            using var r = c.ExecuteReader(); var result = new List<Outgoing>();
            while (r.Read()) result.Add(Json.Read<Outgoing>(r.GetString(0)));
            return result;
        }
    }
    public IReadOnlyList<Outgoing> Pending() => Outbox().Where(op => !op.Rejected).ToList();
    public IReadOnlySet<Guid> RejectedNotes() => Outbox().Where(op => op.Rejected).Select(op => op.Note.Id).ToHashSet();
    public bool IsRejected(Guid id)
    {
        lock (gate) return FindOutgoing(id) is { Rejected: true };
    }
    public bool HasPending(Guid id)
    {
        lock (gate) return FindOutgoing(id) is { Rejected: false };
    }

    public void MarkRejected(Outgoing operation)
    {
        lock (gate)
        {
            using var tx = db.BeginTransaction();
            if (!HasOperation(operation) || Find(operation.Note.Id) is not { } row) return;
            if (row.Generation == operation.Generation)
                Exec("UPDATE outbox SET json=$json WHERE operation_id=$op", ("$json", Json.Write(operation with { Rejected = true })), ("$op", operation.OperationId.ToString()));
            else
            {
                RemoveOutgoing(operation.Note.Id);
                Enqueue(row);
            }
            tx.Commit();
        }
        Notify();
    }
    public void Acknowledge(Outgoing operation, Note server)
    {
        ValidateReply(operation, server);
        lock (gate)
        {
            using var tx = db.BeginTransaction();
            if (!HasOperation(operation)) return;
            var current = Find(server.Id)!; RemoveOutgoing(server.Id);
            if (current.Generation == operation.Generation) Put(current with { Note = server, Dirty = false, Conflict = null });
            else { var next = current with { Note = current.Note with { Revision = server.Revision }, Conflict = null }; Put(next); Enqueue(next); }
            tx.Commit();
        }
        Notify();
    }
    public void SetConflict(Outgoing operation, Note server)
    {
        ValidateReply(operation, server);
        lock (gate)
        {
            using var tx = db.BeginTransaction(); if (!HasOperation(operation)) return;
            var current = Find(operation.Note.Id)!; Recover(server); Put(current with { Conflict = server }); RemoveOutgoing(server.Id); tx.Commit();
        }
        Notify();
    }
    public void ApplyRemote(Note server)
    {
        ValidateRemote(server);
        if (server.PurgedAt != null) { ApplyPurge([server.Id]); return; }
        lock (gate)
        {
            if (IsPurged(server.Id)) return;
            var current = Find(server.Id);
            if (current?.Dirty == true || (current != null && current.Note.Revision >= server.Revision)) return;
            Put(new LocalNote(server, current?.Generation ?? 0, false, null));
        }
        Notify();
    }

    public IReadOnlyList<Note> ChangeStates(IEnumerable<Guid> ids, string action)
    {
        var changed = new List<Note>();
        lock (gate)
        {
            using var tx = db.BeginTransaction();
            var now = DateTimeOffset.UtcNow;
            foreach (var id in ids.Distinct())
            {
                if (Find(id)?.Note is not { } current) continue;
                var next = action switch
                {
                    "archive" when current.ArchivedAt == null && current.DeletedAt == null => current with { ArchivedAt = now },
                    "trash" when current.DeletedAt == null => current with { DeletedAt = now },
                    "restore" when current.ArchivedAt != null || current.DeletedAt != null => current with { ArchivedAt = null, DeletedAt = null },
                    _ => current
                };
                if (next == current) continue;
                changed.Add(current);
                SaveInternal(next);
                if (action == "restore" && GetPlacement(id) is { Visible: true } placement)
                    PutPlacement(placement with { Visible = false });
            }
            tx.Commit();
        }
        if (changed.Count > 0) Notify();
        return changed;
    }

    public void RestoreStates(IEnumerable<Note> previous)
    {
        lock (gate)
        {
            using var tx = db.BeginTransaction();
            foreach (var note in previous)
                if (Find(note.Id)?.Note is { } current)
                    SaveInternal(current with { ArchivedAt = note.ArchivedAt, DeletedAt = note.DeletedAt });
            tx.Commit();
        }
        Notify();
    }

    public void PurgeTrash(IEnumerable<Guid> ids)
    {
        lock (gate)
        {
            var selected = ids.Distinct().ToArray();
            if (selected.Any(id => Find(id)?.Note.DeletedAt == null))
                throw new InvalidOperationException(L.T("Окончательно удалить можно только заметки из корзины."));
            ApplyPurge(selected);
        }
    }

    public void ApplyPurge(IEnumerable<Guid> ids)
    {
        var selected = ids.ToHashSet();
        lock (gate)
        {
            selected.RemoveWhere(IsPurged);
            if (selected.Count == 0) return;
            using var tx = db.BeginTransaction();
            foreach (var id in selected)
            {
                Exec("INSERT INTO purged(id) VALUES($id)", ("$id", id.ToString()));
                RemoveOutgoing(id);
                Exec("DELETE FROM notes WHERE id=$id; DELETE FROM placements WHERE id=$id; DELETE FROM note_images WHERE note_id=$id;", ("$id", id.ToString()));
            }
            var recoveryIds = new List<long>();
            using (var command = Command("SELECT id,json FROM recovery"))
            using (var rows = command.ExecuteReader())
                while (rows.Read())
                    if (selected.Contains(Json.Read<Note>(rows.GetString(1)).Id)) recoveryIds.Add(rows.GetInt64(0));
            foreach (var id in recoveryIds) Exec("DELETE FROM recovery WHERE id=$id", ("$id", id));
            tx.Commit();
        }
        Notify();
    }

    private bool IsPurged(Guid id)
    {
        using var command = Command("SELECT 1 FROM purged WHERE id=$id", ("$id", id.ToString()));
        return command.ExecuteScalar() != null;
    }
    public void Resolve(Guid id, string choice)
    {
        if (choice is not ("local" or "remote" or "both")) throw new ArgumentException(L.T("Неизвестный выбор версии"));
        lock (gate)
        {
            using var tx = db.BeginTransaction(); var current = Find(id)!;
            var remote = current.Conflict ?? throw new InvalidOperationException(L.T("Нет конфликта"));
            Recover(current.Note); Recover(remote); RemoveOutgoing(id);
            if (choice == "local") { var next = current with { Note = current.Note with { Revision = remote.Revision }, Conflict = null, Generation = current.Generation + 1 }; Put(next); Enqueue(next); }
            else
            {
                Put(current with { Note = remote, Dirty = false, Conflict = null });
                if (choice == "both")
                {
                    var copy = current.Note with { Id = Guid.NewGuid(), Revision = 0,
                        Title = current.Note.Title + L.T(" (локальная копия)"), DeletedAt = null };
                    SaveInternal(copy);
                    CopyPresentation(id, copy.Id);
                }
            }
            tx.Commit();
        }
        Notify();
    }
    public Placement GetPlacement(Guid id)
    {
        lock (gate)
        {
            using var c = Command("SELECT json FROM placements WHERE id=$id", ("$id", id.ToString()));
            return c.ExecuteScalar() is string json ? SafePlacement(Json.Read<Placement>(json)) : new Placement { NoteId = id, StackId = null };
        }
    }
    public IReadOnlyDictionary<Guid, Placement> AllPlacements()
    {
        lock (gate)
        {
            using var c = Command("SELECT id,json FROM placements");
            using var r = c.ExecuteReader();
            var placements = new Dictionary<Guid, Placement>();
            while (r.Read()) placements.Add(Guid.Parse(r.GetString(0)), SafePlacement(Json.Read<Placement>(r.GetString(1))));
            return placements;
        }
    }
    public IReadOnlyList<DesktopStack> AllStacks()
    {
        lock (gate)
        {
            using var c = Command("SELECT json FROM desktop_stacks");
            using var r = c.ExecuteReader();
            var stacks = new List<DesktopStack>();
            while (r.Read()) stacks.Add(Json.Read<DesktopStack>(r.GetString(0)));
            return stacks;
        }
    }
    public DesktopStack? GetStack(Guid id)
    {
        lock (gate)
        {
            using var c = Command("SELECT json FROM desktop_stacks WHERE id=$id", ("$id", id.ToString()));
            return c.ExecuteScalar() is string json ? Json.Read<DesktopStack>(json) : null;
        }
    }
    // Layout stays on this device and has no effect on the outbox.
    public void SaveStack(DesktopStack stack)
    {
        lock (gate) PutStack(stack);
        // Stack geometry belongs in backups. The controller already reconciles affected windows.
        Changed?.Invoke();
    }
    private void PutStack(DesktopStack stack)
    {
        var name = stack.Name?.Trim() ?? "";
        var bounds = SafePlacement(new Placement { X = stack.X, Y = stack.Y, Width = stack.Width, Height = stack.Height });
        var safe = stack with
        {
            Name = name[..Math.Min(name.Length, DesktopStack.MaxNameLength)],
            X = bounds.X, Y = bounds.Y,
            Width = double.IsFinite(bounds.Width) ? Math.Clamp(bounds.Width, 200, 1600) : 330,
            Height = double.IsFinite(bounds.Height) ? Math.Clamp(bounds.Height, 170, 1400) : 370
        };
        Exec("INSERT INTO desktop_stacks(id,json) VALUES($id,$json) ON CONFLICT(id) DO UPDATE SET json=$json",
            ("$id", safe.Id.ToString()), ("$json", Json.Write(safe)));
    }
    public void SavePlacement(Placement p)
    {
        lock (gate) PutPlacement(p);
        Notify();
    }
    public void SavePlacements(IEnumerable<Placement> placements, params DesktopStack[] stacks)
    {
        lock (gate)
        {
            using var tx = db.BeginTransaction();
            foreach (var placement in placements) PutPlacement(placement);
            foreach (var stack in stacks) PutStack(stack);
            tx.Commit();
        }
        Notify();
    }
    private void PutPlacement(Placement p) => Exec(
        "INSERT INTO placements(id,json) VALUES($id,$json) ON CONFLICT(id) DO UPDATE SET json=$json",
        ("$id", p.NoteId.ToString()), ("$json", Json.Write(SafePlacement(p))));

    private static Placement SafePlacement(Placement p)
    {
        var defaults = new Placement();
        var color = p.Color;
        var validColor = color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(Uri.IsHexDigit);
        return p with
        {
            BesideStack = p.BesideStack && p.StackId is Guid id && id != Guid.Empty,
            Color = validColor ? color! : defaults.Color,
            Font = p.Font is "Onest" or "Caveat" or "Segoe UI" or "Georgia" or "Consolas" ? p.Font : defaults.Font,
            Texture = p.Texture is "fibres" or "smooth" or "linen" ? p.Texture : defaults.Texture,
            Corners = p.Corners is "folded" or "round" or "square" ? p.Corners : defaults.Corners,
            Shadow = p.Shadow is "none" or "soft" or "deep" ? p.Shadow : defaults.Shadow,
            TracingOpacity = double.IsFinite(p.TracingOpacity) ? Math.Clamp(p.TracingOpacity, .25, 1) : defaults.TracingOpacity,
            Opacity = double.IsFinite(p.Opacity) ? Math.Clamp(p.Opacity, Placement.MinimumOpacity, 1) : defaults.Opacity,
            X = double.IsFinite(p.X) && Math.Abs(p.X) < 1_000_000 ? p.X : defaults.X,
            Y = double.IsFinite(p.Y) && Math.Abs(p.Y) < 1_000_000 ? p.Y : defaults.Y,
            Width = double.IsFinite(p.Width) ? Math.Clamp(p.Width, 200, 1600) : defaults.Width,
            Height = double.IsFinite(p.Height) ? Math.Clamp(p.Height, 170, 1400) : defaults.Height
        };
    }
    public IReadOnlyList<Guid> ImageIds(Guid noteId) => ImageLayouts(noteId).Select(picture => picture.Id).ToArray();

    public IReadOnlyList<(Guid Id, NoteImageLayout? Layout)> ImageLayouts(Guid noteId)
    {
        lock (gate)
        {
            using var c = Command("SELECT id,layout FROM note_images WHERE note_id=$note ORDER BY rowid", ("$note", noteId.ToString()));
            using var rows = c.ExecuteReader();
            var pictures = new List<(Guid, NoteImageLayout?)>();
            while (rows.Read()) pictures.Add((Guid.Parse(rows.GetString(0)), ReadImageLayout(rows, 1)));
            return pictures;
        }
    }

    public IReadOnlySet<Guid> NotesWithImages()
    {
        lock (gate)
        {
            using var c = Command("SELECT DISTINCT note_id FROM note_images");
            using var rows = c.ExecuteReader();
            var ids = new HashSet<Guid>();
            while (rows.Read()) ids.Add(Guid.Parse(rows.GetString(0)));
            return ids;
        }
    }

    public IReadOnlyDictionary<Guid, (Guid First, int Count)> ImageSummaries()
    {
        lock (gate)
        {
            // Same order as ImageLayouts. Never select the PNGs for a library refresh.
            using var c = Command("""
                SELECT n.note_id, n.id, s.total FROM note_images n
                JOIN (SELECT MIN(rowid) AS first_row, COUNT(*) AS total FROM note_images GROUP BY note_id) s
                ON n.rowid = s.first_row
                """);
            using var rows = c.ExecuteReader();
            var result = new Dictionary<Guid, (Guid, int)>();
            while (rows.Read())
                result.Add(Guid.Parse(rows.GetString(0)), (Guid.Parse(rows.GetString(1)), rows.GetInt32(2)));
            return result;
        }
    }

    public byte[]? ReadImage(Guid noteId, Guid id)
    {
        lock (gate)
        {
            using var c = Command("SELECT png FROM note_images WHERE note_id=$note AND id=$id",
                ("$note", noteId.ToString()), ("$id", id.ToString()));
            return c.ExecuteScalar() as byte[];
        }
    }

    public Guid CreateClip(byte[] png, Placement placement, Guid? besideProject = null)
    {
        if (!BackupPng.IsIntact(png)) throw new InvalidDataException("Invalid clip image.");
        var note = new Note { IsClip = true };
        lock (gate)
        {
            using var tx = db.BeginTransaction();
            SaveInternal(note);
            PutPlacement(placement with
            {
                NoteId = note.Id, StackId = besideProject, BesideStack = besideProject != null, Visible = besideProject == null
            });
            PutImage(new NoteImage(note.Id, Guid.NewGuid(), png, new NoteImageLayout(0, 0, 1, ImageTextMode.Inline)));
            tx.Commit();
        }
        Notify();
        return note.Id;
    }

    public bool AddImages(Guid noteId, IReadOnlyList<byte[]> pictures, NoteImageLayout? position = null)
    {
        if (pictures.Count == 0 || pictures.Any(png => !BackupPng.IsIntact(png))) return false;
        lock (gate)
        {
            if (Find(noteId)?.Note is not { ArchivedAt: null, DeletedAt: null } ||
                pictures.Count > NoteImage.MaxPerNote - ImageIds(noteId).Count) return false;
            using var tx = db.BeginTransaction();
            for (var i = 0; i < pictures.Count; i++)
                PutImage(new NoteImage(noteId, Guid.NewGuid(), pictures[i], i == 0 || position?.Mode == ImageTextMode.Inline ? position : null));
            tx.Commit();
        }
        Notify();
        return true;
    }

    public void SaveImageLayout(Guid noteId, Guid id, NoteImageLayout layout)
    {
        lock (gate)
        {
            if (Find(noteId)?.Note is not { ArchivedAt: null, DeletedAt: null }) return;
            PutImageLayout(noteId, id, layout);
        }
        Notify();
    }

    private void PutImageLayout(Guid noteId, Guid id, NoteImageLayout layout) =>
        Exec("UPDATE note_images SET layout=$layout WHERE note_id=$note AND id=$id",
            ("$layout", Json.Write(layout.Bounded())), ("$note", noteId.ToString()), ("$id", id.ToString()));

    private void ShiftPictureAnchors(Guid noteId, string before, string after)
    {
        var prefix = 0;
        while (prefix < before.Length && prefix < after.Length && before[prefix] == after[prefix]) prefix++;
        var endBefore = before.Length;
        var endAfter = after.Length;
        while (endBefore > prefix && endAfter > prefix && before[endBefore - 1] == after[endAfter - 1])
        { endBefore--; endAfter--; }
        var removed = before.AsSpan(prefix, endBefore - prefix).Count('\n');
        var inserted = after.AsSpan(prefix, endAfter - prefix).Count('\n');
        if (removed == inserted) return;
        var first = before.AsSpan(0, prefix).Count('\n');
        foreach (var (id, layout) in ImageLayouts(noteId))
        {
            if (layout is not { Mode: not ImageTextMode.Overlay } || layout.Anchor <= first) continue;
            var anchor = Math.Max(first + inserted, layout.Anchor + inserted - removed);
            Exec("UPDATE note_images SET layout=$layout WHERE note_id=$note AND id=$id",
                ("$layout", Json.Write(layout with { Anchor = anchor })), ("$note", noteId.ToString()), ("$id", id.ToString()));
        }
    }

    public void RemoveImage(Guid noteId, Guid id)
    {
        lock (gate)
        {
            if (Find(noteId)?.Note is not { ArchivedAt: null, DeletedAt: null }) return;
            Exec("DELETE FROM note_images WHERE note_id=$note AND id=$id", ("$note", noteId.ToString()), ("$id", id.ToString()));
        }
        Notify();
    }

    private void PutImage(NoteImage picture) => Exec("INSERT INTO note_images(note_id,id,png,layout) VALUES($note,$id,$png,$layout)",
        ("$note", picture.NoteId.ToString()), ("$id", picture.Id.ToString()), ("$png", picture.Png),
        ("$layout", picture.Layout is { } layout ? Json.Write(layout.Bounded()) : null));

    private static NoteImageLayout? ReadImageLayout(SqliteDataReader row, int index) =>
        row.IsDBNull(index) ? null : Json.Read<NoteImageLayout>(row.GetString(index)).Bounded();

    // A pre-upgrade recovery point preserves the full database, including WAL
    // transactions, history and account-specific state, without replacing any file.
    public void SnapshotDatabase(string destination)
    {
        lock (gate)
        {
            using (File.Open(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            using var copy = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = destination, Pooling = false, Mode = SqliteOpenMode.ReadWrite
            }.ToString());
            copy.Open();
            db.BackupDatabase(copy);
            using var check = copy.CreateCommand();
            check.CommandText = "PRAGMA quick_check";
            if ((string?)check.ExecuteScalar() != "ok") throw new InvalidDataException("Profile snapshot validation failed.");
        }
    }

    public string Export() => Json.Write(BackupSnapshot());

    private Backup BackupSnapshot()
    {
        lock (gate)
        {
            var notes = All().Select(x => x.Note).ToList();
            using var c = Command("SELECT json FROM recovery"); using var r = c.ExecuteReader(); var recovery = new List<Note>();
            while (r.Read()) recovery.Add(Json.Read<Note>(r.GetString(0)));
            using var pictures = Command("SELECT note_id,id,png,layout FROM note_images ORDER BY rowid");
            using var pictureRows = pictures.ExecuteReader();
            var images = new List<NoteImage>();
            while (pictureRows.Read())
                images.Add(new NoteImage(Guid.Parse(pictureRows.GetString(0)), Guid.Parse(pictureRows.GetString(1)),
                    (byte[])pictureRows[2], ReadImageLayout(pictureRows, 3)));
            var placements = AllPlacements();
            return new Backup(1, DateTimeOffset.UtcNow, notes, notes.Select(n =>
                placements.GetValueOrDefault(n.Id) ?? new Placement { NoteId = n.Id, StackId = null }).ToList(), recovery,
                AllStacks().ToList(), images.Count == 0 ? null : images);
        }
    }
    public void ExportFile(string path, bool markdown = false)
    {
        var destination = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, ".paperdesk-export-" + Guid.NewGuid().ToString("N") + ".tmp");
        var output = File.Open(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (output)
            {
                if (markdown)
                {
                    using var writer = new StreamWriter(output, new UTF8Encoding(false), leaveOpen: true);
                    var separator = "";
                    foreach (var row in All())
                    {
                        writer.Write(separator);
                        writer.Write("# ");
                        writer.Write(row.Note.Title);
                        writer.Write("\n\n");
                        writer.Write(row.Note.Body);
                        separator = "\n\n---\n\n";
                    }
                }
                else JsonSerializer.Serialize(output, BackupSnapshot(), Json.Options);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, destination, overwrite: true);
        }
        catch
        {
            try { File.Delete(temporary); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    public int ImportFiles(IReadOnlyList<string> paths, bool allowLargeBackup = false) =>
        paths.Count == 0 ? 0 : ImportBatch(paths, path => ImportFile(path, allowLargeBackup));

    /// <summary>Import as local changes. Existing IDs are never overwritten.</summary>
    public int Import(string json) => ImportBatch([json], text => ImportBackup(Json.Read<Backup>(text)));

    private int ImportBatch(IReadOnlyList<string> inputs, Func<string, int> import)
    {
        var imported = 0;
        lock (gate)
        {
            using var tx = db.BeginTransaction();
            foreach (var input in inputs) imported += import(input);
            tx.Commit();
        }
        Notify();
        return imported;
    }

    private int ImportFile(string path, bool allowLargeBackup)
    {
        try
        {
            using var input = File.OpenRead(path);
            if (Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
            {
                if (!allowLargeBackup && input.Length > LargeBackupException.LimitMiB * 1024L * 1024)
                    throw new LargeBackupException(Path.GetFileName(path));
                return ImportBackup(ReadBackupFile(input));
            }
            if (input.Length > MaxTextImportMiB * 1024L * 1024)
                throw new InvalidDataException(string.Format(L.T("Текстовый файл превышает лимит {0} МиБ."), MaxTextImportMiB));
            using var reader = new StreamReader(input, Encoding.UTF8);
            SaveInternal(new Note { Title = Path.GetFileNameWithoutExtension(path), Body = reader.ReadToEnd() });
            return 1;
        }
        catch (Exception ex) when (ex is not LargeBackupException &&
            ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or SqliteException)
        {
            throw new InvalidDataException(Path.GetFileName(path) + "\n" + ex.Message, ex);
        }
    }

    private static Backup ReadBackupFile(FileStream input)
    {
        Span<byte> prefix = stackalloc byte[4];
        var read = input.ReadAtLeast(prefix, prefix.Length, throwOnEndOfStream: false);
        var encoding = prefix[..read] switch
        {
            [0, 0, 0xFE, 0xFF, ..] => new UTF32Encoding(bigEndian: true, byteOrderMark: true),
            [0xFF, 0xFE, 0, 0, ..] => Encoding.UTF32,
            [0xFE, 0xFF, ..] => Encoding.BigEndianUnicode,
            [0xFF, 0xFE, ..] => Encoding.Unicode,
            [0xEF, 0xBB, 0xBF, ..] => Encoding.UTF8,
            _ => null
        };
        input.Position = encoding?.Preamble.Length ?? 0;
        if (encoding == null || encoding.CodePage == Encoding.UTF8.CodePage)
            return ReadUtf8(input);
        using var utf8 = Encoding.CreateTranscodingStream(input, encoding, Encoding.UTF8, leaveOpen: true);
        return ReadUtf8(utf8);

        static Backup ReadUtf8(Stream stream) => JsonSerializer.Deserialize<Backup>(stream, Json.Options) ??
            throw new InvalidDataException(L.T("Пустые данные JSON"));
    }

    private int ImportBackup(Backup backup)
    {
        if (backup.Version != 1 || backup.Notes == null || backup.Notes.Any(InvalidBackupNote) ||
            backup.RecoveryVersions?.Any(InvalidBackupNote) == true ||
            backup.Placements?.Any(placement => placement is null) == true ||
            backup.Stacks?.Any(stack => stack is null) == true)
            throw new InvalidDataException(L.T("Неподдерживаемый формат резервной копии"));
        var sourceIds = backup.Notes.Select(note => note.Id).ToHashSet();
        if (sourceIds.Count != backup.Notes.Count)
            throw new InvalidDataException(L.T("Неподдерживаемый формат резервной копии"));
        if (backup.Images is { } images && (images.Any(picture =>
                picture is null || !sourceIds.Contains(picture.NoteId) || !BackupPng.IsIntact(picture.Png)) ||
            images.GroupBy(picture => picture.NoteId).Any(group => group.Count() > NoteImage.MaxPerNote)))
            throw new InvalidDataException(L.T("В копии есть повреждённые или слишком большие изображения."));

        var importedNotes = new Dictionary<Guid, Guid>(sourceIds.Count);
        var placements = (backup.Placements ?? []).ToLookup(p => p.NoteId);
        var existingStacks = AllStacks().Select(s => s.Id).ToHashSet();
        var importedStacks = (backup.Stacks ?? []).DistinctBy(s => s.Id).ToDictionary(s => s.Id,
            s => s.Id == Guid.Empty ? Guid.Empty : existingStacks.Contains(s.Id) ? Guid.NewGuid() : s.Id);
        foreach (var note in backup.Notes)
        {
            if (note.PurgedAt != null) continue;
            var id = note.OwnerId == owner && Find(note.Id) == null && !IsPurged(note.Id) ? note.Id : Guid.NewGuid();
            SaveInternal(note with { Id = id, OwnerId = owner, Revision = 0 }, preserveUpdatedAt: true);
            importedNotes.Add(note.Id, id);
            var p = placements[note.Id].FirstOrDefault();
            if (p != null) PutPlacement(p with { NoteId = id,
                StackId = p.StackId is Guid stackId ? importedStacks.GetValueOrDefault(stackId) : null });
        }
        foreach (var image in backup.Images ?? [])
            if (importedNotes.TryGetValue(image.NoteId, out var id))
                PutImage(image with { NoteId = id, Id = Guid.NewGuid() });
        foreach (var stack in (backup.Stacks ?? []).DistinctBy(s => s.Id))
            if (stack.Id != Guid.Empty || !existingStacks.Contains(Guid.Empty))
                PutStack(stack with
                {
                    Id = importedStacks[stack.Id], ActiveNoteId = importedNotes.GetValueOrDefault(stack.ActiveNoteId),
                    SheetOrder = stack.SheetOrder?.Where(importedNotes.ContainsKey).Select(id => importedNotes[id]).ToArray()
                });
        var orphanHistoryIds = new Dictionary<Guid, Guid>();
        foreach (var note in backup.RecoveryVersions ?? [])
        {
            if (note.PurgedAt != null) continue;
            if (!importedNotes.TryGetValue(note.Id, out var id))
            {
                if (sourceIds.Contains(note.Id) || IsPurged(note.Id)) continue;
                // Older exports can contain history without its note. Keep it separate from existing notes.
                if (!orphanHistoryIds.TryGetValue(note.Id, out id))
                    orphanHistoryIds.Add(note.Id, id = Guid.NewGuid());
            }
            Recover(note with { Id = id, OwnerId = owner });
        }
        return importedNotes.Count;
    }
    private static bool InvalidBackupNote(Note? note) =>
        note is null || note.Id == Guid.Empty || note.Title == null || note.Body == null;

    private void ValidateRemote(Note note) { if (note.OwnerId != owner) throw new UnauthorizedAccessException(L.T("Заметка другого аккаунта отклонена")); }
    private void ValidateReply(Outgoing operation, Note note)
    {
        ValidateRemote(note);
        if (note.Id != operation.Note.Id) throw new InvalidDataException(L.T("Сервер вернул другую заметку для операции"));
    }
    private static LocalNote ReadLocal(SqliteDataReader r) => new(Json.Read<Note>(r.GetString(0)), r.GetInt64(1), r.GetBoolean(2), r.IsDBNull(3) ? null : Json.Read<Note>(r.GetString(3)));
    private void Put(LocalNote n) => Exec("INSERT INTO notes(id,json,generation,dirty,conflict) VALUES($id,$json,$g,$d,$c) ON CONFLICT(id) DO UPDATE SET json=$json,generation=$g,dirty=$d,conflict=$c", ("$id", n.Note.Id.ToString()), ("$json", Json.Write(n.Note)), ("$g", n.Generation), ("$d", n.Dirty ? 1 : 0), ("$c", n.Conflict == null ? null : Json.Write(n.Conflict)));
    private void Enqueue(LocalNote n) { var op = new Outgoing(Guid.NewGuid(), n.Note, n.Note.Revision, n.Generation); Exec("INSERT INTO outbox(note_id,operation_id,json) VALUES($id,$op,$json)", ("$id", n.Note.Id.ToString()), ("$op", op.OperationId.ToString()), ("$json", Json.Write(op))); }
    private Outgoing? FindOutgoing(Guid id)
    {
        using var c = Command("SELECT json FROM outbox WHERE note_id=$id", ("$id", id.ToString()));
        return c.ExecuteScalar() is string json ? Json.Read<Outgoing>(json) : null;
    }
    private bool HasOperation(Outgoing op) { using var c = Command("SELECT 1 FROM outbox WHERE operation_id=$op", ("$op", op.OperationId.ToString())); return c.ExecuteScalar() != null; }
    private void RemoveOutgoing(Guid id) => Exec("DELETE FROM outbox WHERE note_id=$id", ("$id", id.ToString()));
    private void Recover(Note n) => Exec("INSERT INTO recovery(json) VALUES($json)", ("$json", Json.Write(n)));
    private SqliteCommand Command(string sql, params (string, object?)[] values) { var c = db.CreateCommand(); c.CommandText = sql; foreach (var (key, value) in values) c.Parameters.AddWithValue(key, value ?? DBNull.Value); return c; }
    private void Exec(string sql, params (string, object?)[] values) { using var c = Command(sql, values); c.ExecuteNonQuery(); }
    public void Dispose() { lock (gate) db.Dispose(); }
}
