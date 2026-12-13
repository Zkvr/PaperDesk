using System.Windows.Interop;
using PaperDesk.Desktop.Views;
using Forms = System.Windows.Forms;

namespace PaperDesk.Desktop.Services;

public sealed partial class DeskController
{
    // Focusing a project is a view, never a batch of persistent hide/show edits.
    // The normal desktop and its minimized stacks are still there when focus ends.
    internal Guid? FocusedProjectId { get; private set; }
    private readonly HashSet<Guid> focusExtras = [];
    private bool suppressedBeforeFocus;
    private HashSet<Guid> minimizedBeforeFocus = [];

    private bool InFocus(Placement placement) => FocusedProjectId == null || placement.StackId == FocusedProjectId;
    private bool Wanted(Placement placement) => placement.Visible ||
        (FocusedProjectId != null && InFocus(placement) && focusExtras.Contains(placement.NoteId));

    internal bool FocusProject(Guid group, bool spread = false)
    {
        if (!Settings.StackedNotes || draggedSheet != null || !IsProject(Store.GetStack(group))) return false;
        FlushWindows();
        if (FocusedProjectId == null)
        {
            suppressedBeforeFocus = notesSuppressed;
            minimizedBeforeFocus = [.. minimizedStacks];
        }
        FocusedProjectId = group;
        focusExtras.Clear();
        var placements = Store.AllPlacements();
        foreach (var row in Store.All())
            if (row.Note is { DeletedAt: null, ArchivedAt: null } &&
                placements.GetValueOrDefault(row.Note.Id) is { Visible: false } p && p.StackId == group)
                focusExtras.Add(p.NoteId);

        minimizedStacks.Remove(group);
        notesSuppressed = false;
        foreach (var window in stickies.Values.ToArray()) ApplyWorkspace(window);
        ReconcileWindows(animateOpening: false);
        if (spread) SpreadProject(group);
        foreach (var window in stickies.Values.Where(w => w.IsVisible && Store.GetPlacement(w.NoteId).StackId == group))
            window.RaiseForWork();
        Changed?.Invoke();
        return true;
    }

    internal void MoveProjectSheet(Guid group, Guid note, int delta)
    {
        if (!IsProject(Store.GetStack(group)) || draggedSheet != null) return;
        var order = ProjectSheets(group).Select(n => n.Id).ToArray();
        var i = Array.IndexOf(order, note);
        var next = i + delta;
        if (i < 0 || next < 0 || next >= order.Length) return;
        (order[i], order[next]) = (order[next], order[i]);
        Store.SaveStack(Stack(group) with { SheetOrder = order });
        ReconcileWindows(animateOpening: false);
        Changed?.Invoke();
    }

    internal void RemoveFromProject(Guid group, Guid note)
    {
        if (draggedSheet != null || !IsProject(Store.GetStack(group))) return;
        var p = Store.GetPlacement(note);
        if (p.StackId != group) return;
        FlushWindows();
        Store.SavePlacement(p with { StackId = null, BesideStack = false, Visible = false });
        focusExtras.Remove(note);
        ReconcileWindows(animateOpening: false);
        Changed?.Invoke();
    }

    internal void LeaveProject()
    {
        if (FocusedProjectId == null || draggedSheet != null) return;
        FlushWindows();
        FocusedProjectId = null;
        focusExtras.Clear();
        notesSuppressed = suppressedBeforeFocus;
        minimizedStacks.Clear();
        minimizedStacks.UnionWith(minimizedBeforeFocus);
        minimizedBeforeFocus.Clear();
        if (notesSuppressed) CloseStickies();
        else
        {
            foreach (var window in stickies.Values.ToArray())
                if (window.StackId is Guid id && minimizedStacks.Contains(id)) window.Hide();
            ReconcileWindows(animateOpening: false);
            foreach (var window in stickies.Values.ToArray()) ApplyWorkspace(window);
        }
        Changed?.Invoke();
    }

    internal void MarkAsProject(Guid id, bool project)
    {
        if (!Settings.StackedNotes || id == Guid.Empty || draggedSheet != null || Store.GetStack(id) is not { } stack) return;
        if (FocusedProjectId == id && !project) LeaveProject();
        var changes = project ? [] : Store.AllPlacements().Values
            .Where(p => p.StackId == id && p.BesideStack).Select(p => p with { BesideStack = false }).ToList();
        Store.SavePlacements(changes, stack with { Project = project, ProjectSource = project ? stack.ProjectSource : null });
        ReconcileWindows(animateOpening: false);
        Changed?.Invoke();
    }

    internal Guid? CreateProjectSheet(Guid group, bool showOnDesk)
    {
        if (!Settings.StackedNotes || !IsProject(Store.GetStack(group))) return null;
        if (showOnDesk && FocusedProjectId != group && !FocusProject(group)) return null;
        var id = Store.CreateSheet(new Placement { StackId = group, Topmost = true });
        if (showOnDesk) ShowSticky(id);
        return id;
    }

    internal IReadOnlyList<Note> ProjectSheets(Guid group)
    {
        var placements = Store.AllPlacements();
        return OrderStack(group, Store.All().Where(row => placements.GetValueOrDefault(row.Note.Id)?.StackId == group)
            .Select(row => row.Note));
    }

    internal void SpreadProject(Guid group)
    {
        if (FocusedProjectId != group || draggedSheet != null) return;
        var stack = Stack(group);
        var notes = StackNotes(group);
        if (notes.Count < 2) return;
        FlushWindows();
        var work = ProjectWorkArea(group);
        var occupied = OccupiedBounds();
        var width = Math.Clamp(stack.Width, 250, Math.Min(380, Math.Max(250, (work.Width - 48) / 3)));
        var height = Math.Clamp(stack.Height, 235, Math.Min(430, Math.Max(235, (work.Height - 44) / 2)));
        // Keep a readable anchor. A large project must never spawn hundreds of windows.
        var room = Math.Clamp((int)(work.Width / width) * (int)(work.Height / height), 2, 6);
        var changes = new List<Placement>();
        foreach (var note in notes.Where(note => note.Id != stack.ActiveNoteId).Take(Math.Max(0, room - occupied.Count)))
        {
            var bounds = FreeSpace(width, height, occupied, work);
            occupied.Add(bounds);
            changes.Add(Store.GetPlacement(note.Id) with
            {
                BesideStack = true, X = bounds.Left, Y = bounds.Top, Width = width, Height = height
            });
        }
        if (changes.Count == 0) return;
        Store.SavePlacements(changes);
        ReconcileWindows();
        Changed?.Invoke();
    }

    internal void GatherProject(Guid group)
    {
        if (!Settings.StackedNotes || draggedSheet != null || !IsProject(Store.GetStack(group))) return;
        FlushWindows();
        var loose = Store.AllPlacements().Values.Where(p => p.StackId == group && p.BesideStack).ToArray();
        if (loose.Length == 0) return;
        Store.SavePlacements(loose.Select(p => p with { BesideStack = false }));
        minimizedStacks.Remove(group);
        ReconcileWindows();
        Changed?.Invoke();
    }

    internal void PlaceBeside(Guid id, bool beside)
    {
        if (!Settings.StackedNotes || draggedSheet != null || Store.GetPlacement(id) is not { StackId: Guid group } p ||
            !IsProject(Store.GetStack(group)) || Store.Find(id)?.Note is not { DeletedAt: null, ArchivedAt: null }) return;
        if (FocusedProjectId != group && !FocusProject(group)) return;
        if (beside && !p.BesideStack)
        {
            var bounds = FreeSpace(Math.Min(p.Width, 400), Math.Min(p.Height, 450), OccupiedBounds(), ProjectWorkArea(group));
            p = p with { X = bounds.X, Y = bounds.Y, Width = bounds.Width, Height = bounds.Height };
        }
        Store.SavePlacement(p with { BesideStack = beside });
        ShowSticky(id);
        Changed?.Invoke();
    }

    private Rect ProjectWorkArea(Guid group)
    {
        var top = stickies.Values.FirstOrDefault(w => w.IsVisible && w.StackId == group);
        if (top == null || PresentationSource.FromVisual(top) is not HwndSource source) return SystemParameters.WorkArea;
        var area = Forms.Screen.FromHandle(source.Handle).WorkingArea;
        return Rect.Transform(new Rect(area.X, area.Y, area.Width, area.Height), source.CompositionTarget.TransformFromDevice);
    }
}
