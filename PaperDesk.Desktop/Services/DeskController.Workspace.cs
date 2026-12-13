using System.Windows.Interop;
using System.Windows.Threading;
using PaperDesk.Desktop.Views;
using PaperDesk.Desktop.Win32Interop;
using Bounds = System.Drawing.Rectangle;

namespace PaperDesk.Desktop.Services;

public sealed partial class DeskController
{
    private readonly DispatcherTimer workspaceTimer = new(DispatcherPriority.Background)
        { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly WorkspacePolicy workspace = new();
    private QuietArea quietArea;
    private readonly HashSet<StickyWindow> pausedWindows = [];
    private bool suspendedShortcuts;

    private void StartWorkspace()
    {
        workspaceTimer.Tick += (_, _) => CheckWorkspace();
        workspaceTimer.Start();
        CheckWorkspace();
    }

    private void CheckWorkspace()
    {
        if (disposed || draggedSheet != null) return;
        if (workspace.Sample(Settings) is { } area) SetQuietArea(area);
    }

    internal void SetQuietArea(QuietArea area)
    {
        if (area == quietArea || disposed) return;
        quietArea = area;
        // Don't consume registered shortcuts meant for an immersive app.
        if (area != default && !suspendedShortcuts)
        {
            hotkey.Clear();
            summonHotkey.Clear();
            clipHotkey.Clear();
            suspendedShortcuts = true;
        }
        else if (area == default && suspendedShortcuts)
        {
            suspendedShortcuts = false;
            RegisterShortcuts();
        }
        foreach (var window in stickies.Values.ToArray()) ApplyWorkspace(window);
    }

    private void RegisterShortcuts()
    {
        HotkeyWarning = "";
        RegisterAtStartup(hotkey, Settings.Hotkey, L.T("Новый листик"));
        RegisterAtStartup(summonHotkey, Settings.SummonHotkey, L.T("Вызвать заметки"));
        RegisterAtStartup(clipHotkey, Settings.ClipHotkey, L.T("Вырезать фрагмент"));
    }

    private bool ShouldPause(StickyWindow window)
    {
        if (FocusedProjectId != null && !InFocus(Store.GetPlacement(window.NoteId))) return true;
        if (quietArea == default) return false;
        if (quietArea.AllScreens) return true;
        var handle = new WindowInteropHelper(window).Handle;
        return handle != 0 && Native.GetWindowRect(handle, out var r) &&
            quietArea.Covers(Bounds.FromLTRB(r.Left, r.Top, r.Right, r.Bottom));
    }

    internal void ApplyWorkspace(StickyWindow window)
    {
        if (disposed || window.IsCrumpling || window.IsDragging) return;
        if (ShouldPause(window))
        {
            if (window.IsVisible)
            {
                pausedWindows.Add(window);
                window.Hide();
            }
        }
        else if (pausedWindows.Remove(window) &&
            !(window.StackId is Guid id && minimizedStacks.Contains(id)) &&
            stickies.GetValueOrDefault(window.NoteId) == window)
        {
            // Hide/Show keeps the editor, draft, stack position and any tracing mode intact.
            window.ShowActivated = false;
            window.Show();
        }
    }

    private void ShowInWorkspace(StickyWindow window)
    {
        if (ShouldPause(window))
        {
            pausedWindows.Add(window);
            return;
        }
        pausedWindows.Remove(window);
        window.ShowActivated = false;
        window.Show();
        ApplyWorkspace(window);
    }

    internal bool IsPaused(StickyWindow window) => pausedWindows.Contains(window);
    private void ResumeEditing()
    {
        foreach (var window in stickies.Values.ToArray()) window.SetInteraction(SheetInteraction.Edit);
    }
}
