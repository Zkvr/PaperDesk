using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Threading;

namespace PaperDesk.Desktop.Services;

internal interface IReleaseFeed
{
    Task<ReleaseUpdate?> FindAsync(string currentVersion, bool installed, CancellationToken token);
    Task<string> DownloadAsync(ReleaseUpdate update, string folder, IProgress<int>? progress, CancellationToken token);
}

internal enum UpdatePhase { Idle, Checking, Current, Available, Downloading, Ready, Installing, Restarting }
internal enum UpdateIssue { None, Network, Verification, Save, FolderExists, Disk, Launch, Canceled }

internal sealed class UpdateCenter : IDisposable
{
    private sealed record History(string Version, DateTimeOffset Checked, string? Notified, bool Pending);
    private readonly DeskController desk;
    private readonly IReleaseFeed feed;
    private readonly bool installed;
    private readonly string historyFile;
    private readonly DispatcherTimer timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(30) };
    private CancellationTokenSource? active;
    private DateTimeOffset retryAfter;
    private History history = new("", default, null, false);
    private string? workspace, package;
    private bool disposed, autoCheck;
    internal UpdatePhase Phase { get; private set; }
    internal UpdateIssue Issue { get; private set; }
    internal ReleaseUpdate? Available { get; private set; }
    internal int Progress { get; private set; }
    internal bool Installed => installed;
    internal bool Supported { get; }
    internal bool CanCancel => Phase is UpdatePhase.Checking or UpdatePhase.Downloading;
    internal bool Busy => CanCancel || Phase is UpdatePhase.Installing or UpdatePhase.Restarting;
    internal DateTimeOffset LastCheck => history.Checked;
    internal event Action? Changed;
    internal event Action<ReleaseUpdate>? Notification;

    internal UpdateCenter(DeskController controller, IReleaseFeed? source = null, bool? installedCopy = null)
    {
        desk = controller;
        feed = source ?? ReleaseUpdates.Shared;
        installed = installedCopy ?? ProfileStorage.IsInstalled(AppContext.BaseDirectory);
        Supported = installedCopy.HasValue || installed || PortableUpdate.IsPortable(AppContext.BaseDirectory);
        historyFile = Path.Combine(desk.DataRoot, "update-history.json");
        try
        {
            if (File.Exists(historyFile) && new FileInfo(historyFile).Length <= 4096 &&
                Json.Read<History>(File.ReadAllText(historyFile)) is { } saved && saved.Version == ReleaseUpdates.CurrentVersion &&
                saved.Checked <= DateTimeOffset.UtcNow)
                history = saved;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        { ErrorLog.Write(desk.DataRoot, ErrorLog.Area.Update, ex); }
        timer.Tick += async (_, _) =>
        {
            timer.Interval = TimeSpan.FromMinutes(15);
            await TickAsync(DateTimeOffset.UtcNow);
        };
    }

    internal void Start()
    {
        if (!Supported || Application.Current is not App) return;
        _ = Task.Run(PortableUpdate.CleanFinished);
        Configure();
    }

    internal void Configure()
    {
        if (!desk.Settings.CheckForUpdates)
        {
            timer.Stop();
            if (autoCheck) Cancel();
        }
        else if (Supported && !disposed && Application.Current is App && !timer.IsEnabled)
        {
            timer.Interval = TimeSpan.FromSeconds(30);
            timer.Start();
        }
    }

    internal Task TickAsync(DateTimeOffset now)
    {
        if (!desk.Settings.CheckForUpdates || desk.Quiet || disposed || Busy || !Supported) return Task.CompletedTask;
        if (Available != null && history.Notified != Available.Tag) Announce();
        if (Phase == UpdatePhase.Ready || now < retryAfter ||
            ((!history.Pending || Available != null) && now - history.Checked < TimeSpan.FromDays(1))) return Task.CompletedTask;
        return CheckAsync(automatic: true);
    }

    internal async Task CheckAsync(bool automatic = false)
    {
        if (Busy || disposed || !Supported || Phase == UpdatePhase.Ready) return;
        using var source = active = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        autoCheck = automatic;
        var previous = Phase;
        Set(UpdatePhase.Checking);
        try
        {
            var release = await feed.FindAsync(ReleaseUpdates.CurrentVersion, installed, source.Token);
            source.Token.ThrowIfCancellationRequested();
            Available = release;
            history = new(ReleaseUpdates.CurrentVersion, DateTimeOffset.UtcNow, automatic ? history.Notified : release?.Tag, release != null);
            retryAfter = default;
            SaveHistory();
            Set(release == null ? UpdatePhase.Current : UpdatePhase.Available);
            if (automatic && !desk.Quiet && desk.Settings.CheckForUpdates) Announce();
        }
        catch (Exception ex) when (Expected(ex))
        {
            retryAfter = DateTimeOffset.UtcNow.AddHours(2);
            if (ex is OperationCanceledException && userCanceled) Set(previous, UpdateIssue.Canceled);
            else
            {
                ErrorLog.Write(desk.DataRoot, ErrorLog.Area.Update, ex);
                Available = null;
                Set(UpdatePhase.Idle, Failure(ex));
            }
        }
        finally { userCanceled = autoCheck = false; active = null; }
    }

    private bool userCanceled;
    internal void Cancel()
    {
        if (!CanCancel || active == null) return;
        userCanceled = true;
        active.Cancel();
    }

    private void Announce()
    {
        if (Available is not { } release || history.Notified == release.Tag || Notification == null) return;
        Notification.Invoke(release);
        history = history with { Notified = release.Tag };
        SaveHistory();
    }

    private void SaveHistory()
    {
        try
        {
            var temp = historyFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temp, Json.Write(history));
            File.Move(temp, historyFile, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { ErrorLog.Write(desk.DataRoot, ErrorLog.Area.Update, ex); }
    }

    internal async Task DownloadAsync()
    {
        if (Busy || disposed || Phase != UpdatePhase.Available || Available is not { } update) return;
        using var source = active = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        Progress = 0;
        Set(UpdatePhase.Downloading);
        string? work = null;
        try
        {
            work = PortableUpdate.CreateWorkspace();
            var progress = new Progress<int>(value =>
            {
                if (active != source || disposed || Phase != UpdatePhase.Downloading) return;
                Progress = value;
                Changed?.Invoke();
            });
            var file = await feed.DownloadAsync(update, work, progress, source.Token);
            source.Token.ThrowIfCancellationRequested();
            workspace = work;
            work = null;
            package = file;
            Progress = 100;
            Set(UpdatePhase.Ready);
        }
        catch (Exception ex) when (Expected(ex))
        {
            if (ex is OperationCanceledException && userCanceled) Set(UpdatePhase.Available, UpdateIssue.Canceled);
            else
            {
                ErrorLog.Write(desk.DataRoot, ErrorLog.Area.Update, ex);
                var failure = Failure(ex);
                if (failure == UpdateIssue.Verification) Available = null;
                Set(Available == null ? UpdatePhase.Idle : UpdatePhase.Available, failure);
            }
        }
        finally
        {
            active = null;
            userCanceled = false;
            if (work != null) await Task.Run(() => PortableUpdate.DeleteWorkspace(work));
        }
    }

    internal async Task SavePortableAsync(Window owner)
    {
        if (disposed || Phase != UpdatePhase.Ready || Available is not { Installed: false } update || package == null) return;
        try
        {
            await using var locked = await ReleaseUpdates.OpenVerified(update, package, CancellationToken.None);
            await PortableUpdate.OfferZip(package, desk.DataRoot, owner, CancellationToken.None);
        }
        catch (Exception ex) when (Expected(ex))
        {
            ErrorLog.Write(desk.DataRoot, ErrorLog.Area.Update, ex);
            Set(UpdatePhase.Ready, Failure(ex));
        }
    }

    internal async Task InstallAsync()
    {
        if (disposed || Phase != UpdatePhase.Ready || Available is not { } update || package == null || workspace == null) return;
        using var source = active = new CancellationTokenSource();
        var token = source.Token;
        Set(UpdatePhase.Installing);
        var failure = UpdateIssue.Verification;
        Window[] windows = [];
        try
        {
            await using var locked = await ReleaseUpdates.OpenVerified(update, package, token);
            if (installed) ReleaseUpdates.RequireVersion(package, update.Version);
            token.ThrowIfCancellationRequested();
            failure = UpdateIssue.Save;
            if (desk.UpdateBlocked || !await desk.FlushForExitAsync() || desk.HasUnsavedEdits || desk.UpdateBlocked)
            {
                Set(UpdatePhase.Ready, UpdateIssue.Save);
                return;
            }
            token.ThrowIfCancellationRequested();
            windows = Application.Current.Windows.OfType<Window>().Where(window => window.IsEnabled).ToArray();
            foreach (var window in windows) window.IsEnabled = false;
            var settings = desk.Settings;
            await Task.Run(() => ProfileBackups.BeforeUpdate(desk.Store, desk.DataRoot, desk.BackupFolder, settings), token);
            token.ThrowIfCancellationRequested();
            failure = UpdateIssue.Disk;
            var path = installed ? package : await Task.Run(() => PortableInstall.Extract(
                locked, AppContext.BaseDirectory, desk.DataRoot, update.Version, token), token);
            token.ThrowIfCancellationRequested();
            failure = UpdateIssue.Launch;
            var start = BuildLaunch(update, path, AppContext.BaseDirectory, desk.DataRoot);
            using var next = Process.Start(start) ?? throw new IOException("Unable to start the update.");
            PortableUpdate.MarkFinished(workspace, next);
            workspace = package = null;
            Set(UpdatePhase.Restarting);
            desk.ExitAfterFlush();
        }
        catch (Exception ex) when (Expected(ex))
        {
            ErrorLog.Write(desk.DataRoot, ErrorLog.Area.Update, ex);
            if (failure == UpdateIssue.Verification)
            {
                Discard();
                Available = null;
                Set(UpdatePhase.Idle, UpdateIssue.Verification);
            }
            else Set(UpdatePhase.Ready, ex is UpdateFolderExistsException ? UpdateIssue.FolderExists : failure);
        }
        finally
        {
            if (!disposed && Phase != UpdatePhase.Restarting)
                foreach (var window in windows) window.IsEnabled = true;
            active = null;
        }
    }

    internal static ProcessStartInfo BuildLaunch(ReleaseUpdate update, string path, string application, string data)
    {
        var start = new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path)! };
        if (update.Installed)
        {
            start.ArgumentList.Add("/DIR=" + Path.TrimEndingDirectorySeparator(application));
            start.ArgumentList.Add("/PaperDeskData=" + data);
        }
        else
        {
            using var current = Process.GetCurrentProcess();
            start.ArgumentList.Add("--data");
            start.ArgumentList.Add(data);
            start.ArgumentList.Add("--after-update");
            start.ArgumentList.Add(current.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            start.ArgumentList.Add(current.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
            start.ArgumentList.Add(new DirectoryInfo(application).Name);
        }
        return start;
    }

    internal static async Task WaitForPreviousAsync(string[] args)
    {
        if (args is not ["--data", _, "--after-update", var id, var stamp, _] ||
            !int.TryParse(id, out var pid) || !long.TryParse(stamp, out var ticks) || pid == Environment.ProcessId) return;
        try
        {
            using var previous = Process.GetProcessById(pid);
            if (previous.StartTime.ToUniversalTime().Ticks == ticks)
                await previous.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception or TimeoutException)
        { } // The usual single-profile mutex still guards startup.
    }

    private void Set(UpdatePhase phase, UpdateIssue issue = UpdateIssue.None)
    {
        Phase = phase;
        Issue = issue;
        if (!disposed) Changed?.Invoke();
    }

    private static UpdateIssue Failure(Exception ex) => ex switch
    {
        InvalidDataException or JsonException or CryptographicException => UpdateIssue.Verification,
        HttpRequestException or OperationCanceledException => UpdateIssue.Network,
        _ => UpdateIssue.Disk
    };

    private static bool Expected(Exception ex) => ex is HttpRequestException or OperationCanceledException or
        JsonException or CryptographicException or UnauthorizedAccessException or IOException or InvalidDataException or
        Win32Exception or Microsoft.Data.Sqlite.SqliteException or InvalidOperationException or ArgumentException or NotSupportedException;

    private void Discard()
    {
        var old = workspace;
        workspace = package = null;
        if (old != null) PortableUpdate.DeleteWorkspace(old);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        timer.Stop();
        active?.Cancel();
        Discard();
    }
}
