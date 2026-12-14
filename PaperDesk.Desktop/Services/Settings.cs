namespace PaperDesk.Desktop.Services;

public record Settings
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? LocalProfile { get; init; }
    public bool DesktopLayer { get; init; }
    public bool HideInFullScreen { get; init; } = true;
    public string[] HideForApps { get; init; } = [];
    public string[] KeepVisibleApps { get; init; } = [];
    public bool PinOverApps { get; init; } = true;
    public bool Animations { get; init; } = true;
    public bool NativeEditor { get; init; }
    public bool SnapNotes { get; init; }
    public string Language { get; init; } = "system";
    public string Theme { get; init; } = "graphite";
    public string Hotkey { get; init; } = "Ctrl+Alt+N";
    public string SummonHotkey { get; init; } = "Ctrl+Alt+Space";
    public string ClipHotkey { get; init; } = "Ctrl+Alt+S";
    public bool CheckForUpdates { get; init; } = true;
    public bool AutoStart { get; init; }
    public bool StartInTray { get; init; } = true;
    public bool WelcomePending { get; init; }
    public bool ShowNotesAtStartup { get; init; } = true;
    public bool StackedNotes { get; init; } = true;
    public Guid StackActiveNoteId { get; init; }
    public double StackX { get; init; } = 160;
    public double StackY { get; init; } = 130;
    public double StackWidth { get; init; } = 330;
    public double StackHeight { get; init; } = 370;
}

