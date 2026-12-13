namespace PaperDesk.Desktop.Controls;

/// <summary>Only the host can restore original pixels. Keep deleted data scoped to one open document.</summary>
internal sealed class AttachmentHistory
{
    private readonly Dictionary<Guid, (NoteImage Image, int Position)> removed = [];
    internal void Clear() => removed.Clear();

    internal AttachmentEdit? Prepare(NoteStore store, Guid note, Guid[] deleting, Guid[] restoring)
    {
        if (deleting.Length + restoring.Length == 0 || deleting.Length > NoteImage.MaxPerNote ||
            restoring.Length > NoteImage.MaxPerNote || deleting.Intersect(restoring).Any()) return null;
        var layouts = store.ImageLayouts(note);
        var before = layouts.Select(i => i.Id).ToArray();
        if (deleting.Distinct().Count() != deleting.Length || deleting.Any(id => !before.Contains(id)) ||
            restoring.Distinct().Count() != restoring.Length || restoring.Any(id => before.Contains(id) ||
                !removed.TryGetValue(id, out var saved) || saved.Image.NoteId != note)) return null;
        var after = before.Except(deleting).ToList();
        if (after.Count + restoring.Length > NoteImage.MaxPerNote) return null;
        var recovered = restoring.Select(key => removed[key]).OrderBy(i => i.Position).ToList();
        foreach (var item in recovered) after.Insert(Math.Min(after.Count, item.Position), item.Image.Id);
        // Keep enough history for a complete deletion of one full sheet, with bounded memory.
        var snapshots = new List<(NoteImage Image, int Position)>();
        foreach (var id in deleting)
        {
            var index = Array.IndexOf(before, id);
            if (store.ReadImage(note, id) is not { } png) return null;
            snapshots.Add((new(note, id, png, layouts[index].Layout), index));
        }
        foreach (var item in snapshots)
        {
            removed.Remove(item.Image.Id);
            if (removed.Count == NoteImage.MaxPerNote) removed.Remove(removed.Keys.First());
            removed[item.Image.Id] = item;
        }
        return new AttachmentEdit(before, after.ToArray(), recovered.Select(i => i.Image).ToArray());
    }
}
