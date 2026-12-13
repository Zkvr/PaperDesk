using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using PaperDesk.Desktop.Services;

namespace PaperDesk.Desktop.Controls;

public sealed partial class NoteBodyEditor
{
    private const string EditorOrigin = "https://paperdesk-editor.invalid";
    private const string EditorPage = EditorOrigin + "/index.html";
    private const int MaxWebMessage = (BrowserImageDrop.MaxInputBytes + 2) / 3 * 4 + 4096;
    // Text edits carry both the displayed and edited Markdown, plus JSON and image layouts.
    private const int MaxChangeChars = 2 * NoteStore.MaxTextImportMiB * 1024 * 1024 + 64 * 1024;
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private WebView2CompositionControl? webEditor;
    private DispatcherTimer? webStartupTimeout;
    private readonly List<WebDocument> webDocuments = [];
    private DeskController? webDesk;
    private Action? webNewNote;
    private Action? webSearch;
    private bool webQueued, webUnavailable;
    internal bool IsWebActive { get; private set; }
    private Guid flushId;
    private TaskCompletionSource<bool>? pendingFlush;

    internal async Task<bool> FlushWebAsync()
    {
        if (webDocuments.LastOrDefault() is not { } document) return true;
        if (pendingFlush != null || webEditor?.CoreWebView2 is not { } core) return false;
        pendingFlush = new(TaskCreationOptions.RunContinuationsAsynchronously);
        flushId = Guid.NewGuid();
        try
        {
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "flush", revision = document.Revision, id = flushId }));
            return await pendingFlush.Task.WaitAsync(TimeSpan.FromSeconds(10)) && document == webDocuments.LastOrDefault();
        }
        catch (Exception error) when (error is TimeoutException or InvalidOperationException or COMException) { return false; }
        finally { pendingFlush = null; }
    }

    internal async Task<BitmapSource?> CapturePaperInk()
    {
        if (!IsWebActive || webEditor?.CoreWebView2 is not { } core || pictures?.WebNote is not { } note) return null;
        try
        {
            using var stream = new MemoryStream();
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
            if (webEditor?.CoreWebView2 != core || pictures?.WebNote != note) return null;
            stream.Position = 0;
            var image = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            image.Freeze();
            return image;
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    internal void EnableWebEditor(DeskController desk, Action newNote, Action? search = null)
    {
        if (desk.UseNativeEditor) return;
        webDesk = desk;
        webNewNote = newNote;
        webSearch = search;
        Loaded += (_, _) => QueueWebSync();
        IsVisibleChanged += (_, _) => QueueWebSync();
        Unloaded += (_, _) => DisposeWebEditor();
        QueueWebSync();
    }

    internal void QueueWebSync()
    {
        if (webDesk == null || webQueued || webUnavailable) return;
        webQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            webQueued = false;
            // A collapsed inspector must still detach the active document from its browser.
            if (!IsLoaded || (!IsVisible && pictures?.WebNote != null)) return;
            if (webEditor == null && pictures?.WebNote != null) _ = StartWebEditor();
            if (IsWebActive) SyncWebDocument();
        });
    }

    private async Task StartWebEditor()
    {
        var host = new WebView2CompositionControl
        {
            Visibility = Visibility.Hidden,
            DefaultBackgroundColor = System.Drawing.Color.Transparent,
            // Closing the manager preview must never resize the D3D capture to zero.
            MinWidth = 1,
            MinHeight = 1,
        };
        webEditor = host;
        ((Grid)Content).Children.Add(host);
        try
        {
            var options = new CoreWebView2EnvironmentOptions
            {
                AdditionalBrowserArguments = "--disable-background-networking --disable-component-update",
            };
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(webDesk!.DataRoot, "web-editor"), options: options);
            if (webEditor != host) return;
            await host.EnsureCoreWebView2Async(environment);
            if (webEditor != host) return;
            var core = host.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.NavigationStarting += (_, e) => e.Cancel = e.Uri != EditorPage;
            core.FrameNavigationStarting += (_, e) => e.Cancel = true;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.ProcessFailed += (_, e) =>
            {
                if (webEditor == host) FailWebEditor($"process {e.ProcessFailedKind}");
            };
            core.NavigationCompleted += (_, e) =>
            {
                if (webEditor == host && !e.IsSuccess) FailWebEditor($"navigation {e.WebErrorStatus}");
            };
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            core.WebResourceRequested += ServeWebResource;
            core.WebMessageReceived += ReceiveWebMessage;
            webStartupTimeout = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(12) };
            webStartupTimeout.Tick += (_, _) => FailWebEditor("page did not start");
            webStartupTimeout.Start();
            host.Source = new Uri(EditorPage);
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or IOException or
            UnauthorizedAccessException or WebView2RuntimeNotFoundException)
        {
            if (webEditor == host) FailWebEditor($"{error.GetType().Name} 0x{error.HResult:X8}");
        }
    }

    private void ServeWebResource(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (sender is not CoreWebView2 core) return;
        Stream? stream = null;
        var contentType = "text/plain";
        if (e.Request.Method == "GET" && e.Request.Uri.StartsWith(EditorOrigin + "/", StringComparison.Ordinal))
        {
            var path = e.Request.Uri[(EditorOrigin.Length + 1)..];
            contentType = path switch
            {
                "index.html" => "text/html; charset=utf-8",
                "editor.css" => "text/css; charset=utf-8",
                "app.bundle.mjs" => "text/javascript; charset=utf-8",
                _ => contentType,
            };
            try
            {
                if (path is "Onest-400.ttf" or "Onest-700.ttf" or "Caveat-400.ttf" or "Caveat-700.ttf")
                {
                    stream = PaperType.OpenResource(path);
                    contentType = "font/ttf";
                }
                else if (contentType != "text/plain") stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "WebEditor", path));
                else if (path.StartsWith("picture/", StringComparison.Ordinal) && Guid.TryParseExact(path[8..], "D", out var imageId) &&
                    pictures?.WebNote is { } note && note.Store == webDesk?.Store &&
                    note.Store.ReadImage(note.Id, imageId) is { } png)
                {
                    stream = new MemoryStream(png, writable: false);
                    contentType = "image/png";
                }
            }
            catch (IOException) { }
        }
        e.Response = core.Environment.CreateWebResourceResponse(stream ?? Stream.Null, stream == null ? 404 : 200,
            stream == null ? "Not Found" : "OK", $"Content-Type: {contentType}\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff");
    }

    private void FailWebEditor(string reason)
    {
        System.Diagnostics.Trace.TraceWarning("PaperDesk embedded editor fell back to WPF ({0}).", reason);
        webUnavailable = true;
        DisposeWebEditor();
    }

    internal void UseNativeForCurrentNote() => DisposeWebEditor();

    private void DisposeWebEditor()
    {
        if (webEditor is not { } host) return;
        webEditor = null;
        webDesk?.ActiveWebEditors.Remove(this);
        pendingFlush?.TrySetResult(false);
        StopWebStartupTimeout();
        webDocuments.Clear();
        if (host.CoreWebView2 is { } core)
        {
            core.WebResourceRequested -= ServeWebResource;
            core.WebMessageReceived -= ReceiveWebMessage;
        }
        if (IsWebActive)
        {
            IsWebActive = false;
            SetWebEditing(false);
            viewer.Visibility = Visibility.Visible;
            pictures?.UpdateVisibility();
            InvalidateLines();
        }
        ((Grid)Content).Children.Remove(host);
        host.Dispose();
    }

    private void StopWebStartupTimeout()
    {
        webStartupTimeout?.Stop();
        webStartupTimeout = null;
    }

    private void SyncWebDocument()
    {
        if (webEditor is not { CoreWebView2: { } core } host) return;
        var note = pictures?.WebNote;
        if (note == null)
        {
            host.Visibility = Visibility.Hidden;
            return;
        }
        var (store, id, editable) = note.Value;
        if (store != webDesk?.Store || store.Find(id) is not { } row) return;
        host.Visibility = Visibility.Visible;
        var document = webDocuments.LastOrDefault();
        if (document == null || document.Store != store || document.Id != id)
        {
            document = new WebDocument(store, id, row.Note.Body);
            webDocuments.Add(document);
            if (webDocuments.Count > 4) webDocuments.RemoveAt(0);
        }
        document.Body = webDesk.UnsavedDraft(store, id)?.Body ?? row.Note.Body;
        var payload = WebLoad(document, editable);
        if (payload == document.LastLoad) return;
        document.LastLoad = payload;
        core.PostWebMessageAsJson(payload);
    }

    private string WebLoad(WebDocument document, bool editable) => JsonSerializer.Serialize(new
    {
        type = "load", revision = document.Revision, body = document.Body, maxChangeChars = MaxChangeChars,
        images = document.Store.ImageLayouts(document.Id).Select(picture => WebPicture.From(picture.Id, picture.Layout)).ToArray(),
        imageLimit = NoteImage.MaxPerNote,
        editable, font = PaperType.Name(FontFamily), fontSize = FontSize, canSearch = webSearch != null,
        russian = L.IsRussian
    }, WebJson);

    private void SendWebCommand(string type, string? action = null)
    {
        if (!IsWebActive || webEditor?.CoreWebView2 is not { } core || webDocuments.LastOrDefault() is not { } document) return;
        core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type, revision = document.Revision, action }, WebJson));
    }

    private void SetWebEditing(bool editing)
    {
        if (editing == IsEditing) return;
        SetValue(IsEditingPropertyKey, editing);
        IsEditingChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ReceiveWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (e.Source != EditorPage || webEditor == null) return;
        var json = e.WebMessageAsJson;
        if (json.Length > MaxChangeChars) return;
        WebMessage? message;
        try { message = JsonSerializer.Deserialize<WebMessage>(json, WebJson); }
        catch (JsonException) { return; }
        if (json.Length > MaxWebMessage && message?.Type != "change") return;
        if (message?.Type == "ready" && !IsWebActive)
        {
            StopWebStartupTimeout();
            EndEdit();
            IsWebActive = true;
            webDesk!.ActiveWebEditors.Add(this);
            ToolTip = null;
            viewer.Visibility = editor.Visibility = Visibility.Collapsed;
            pictures?.UpdateVisibility();
            SyncWebDocument();
            return;
        }
        if (message == null || webDocuments.Find(document => document.Revision == message.Revision) is not { } current ||
            current.Store != webDesk?.Store || current.Store.Find(current.Id) is not { } row) return;
        var editable = row.Note is { ArchivedAt: null, DeletedAt: null };
        if (message.Type == "flushed" && message.Id == flushId && current == webDocuments.LastOrDefault())
        {
            pendingFlush?.TrySetResult(message.Action == "saved");
            return;
        }
        if (message.Type == "change" && editable && message.Body != null)
        {
            var shownBody = message.Before ?? current.Body;
            var membership = message.Removed is { Length: > 0 } || message.Restored is { Length: > 0 };
            if (membership)
            {
                if (!ApplyPictureChange(current, message, row.Note, shownBody))
                {
                    // A concurrent edit or storage failure must never delete a different image.
                    // Preserve any accompanying text via the regular recovery path, then resync.
                    if (shownBody != message.Body)
                        webDesk!.SaveEditorText(current.Store, current.Id, null, message.Body, row.Note.Title, shownBody);
                    current.LastLoad = null;
                    QueueWebSync();
                    webDesk!.ShowWarning(L.T("Состав изображений изменился. Проверьте листик и повторите действие."));
                    return;
                }
            }
            else
            {
                var layouts = ReadWebLayouts(current, message.Body, message.Images);
                webDesk!.SaveEditorText(current.Store, current.Id, null, message.Body, row.Note.Title, shownBody, layouts);
            }
            current.Body = message.Body;
            current.LastLoad = WebLoad(current, pictures?.WebNote?.CanAttach ?? editable);
            return;
        }
        if (pictures?.WebNote is not { } active || active.Store != current.Store || active.Id != current.Id ||
            current != webDocuments.LastOrDefault()) return;
        var anchor = Math.Clamp(message.Anchor, 0, row.Note.Body.AsSpan().Count('\n') + 1);
        switch (message.Type)
        {
            case "focus": SetWebEditing(message.Editing || formatMenu?.IsOpen == true); break;
            case "formatMenu" when editable: OpenWebFormatMenu(current, message.InTable); break;
            case "title": titleBox?.Focus(); break;
            case "newNote": webNewNote?.Invoke(); break;
            case "search": webSearch?.Invoke(); break;
            case "trace" when Window.GetWindow(this) is Views.StickyWindow sheet:
                sheet.SetInteraction(Views.SheetInteraction.Trace); break;
            case "image" when message.Id is Guid image:
                pictures.WebPicture(image, message.Action ?? "");
                break;
            case "paste" when editable: pictures.Paste(anchor); break;
            case "attach" when editable && message.Data != null:
                try
                {
                    var bytes = Convert.FromBase64String(message.Data);
                    if (bytes.Length <= BrowserImageDrop.MaxInputBytes) pictures.TryAttach(new DataObject("PNG", bytes), anchor: anchor);
                }
                catch (FormatException) { }
                break;
        }
    }

    private static bool ApplyPictureChange(WebDocument current, WebMessage message, Note note, string shownBody)
    {
        if (message.Images is not { Length: <= NoteImage.MaxPerNote } images || images.Any(p => p == null)) return false;
        try
        {
            var edit = current.Attachments.Prepare(current.Store, current.Id, message.Removed ?? [], message.Restored ?? []);
            if (edit == null || edit.After.Length != images.Length || !edit.After.ToHashSet().SetEquals(images.Select(p => p.Id)))
                return false;
            var layouts = ReadWebLayouts(current, message.Body!, images);
            return current.Store.SaveText(current.Id, null, message.Body, note.Title, shownBody, layouts, edit);
        }
        catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static IReadOnlyDictionary<Guid, NoteImageLayout> ReadWebLayouts(WebDocument document, string text, WebPicture[]? pictures)
    {
        var result = new Dictionary<Guid, NoteImageLayout>();
        if (pictures is not { Length: > 0 and <= NoteImage.MaxPerNote }) return result;
        var lines = text.AsSpan().Count('\n') + 1;
        var known = document.Store.ImageLayouts(document.Id).ToDictionary(item => item.Id, item => item.Layout);
        foreach (var picture in pictures)
        {
            if (picture == null || !known.TryGetValue(picture.Id, out var old) ||
                !Enum.TryParse<ImageTextMode>(picture.Mode, true, out var mode) || !Enum.IsDefined(mode)) continue;
            var layout = new NoteImageLayout(picture.X, old?.Y ?? .14, picture.Width, mode, Math.Clamp(picture.Anchor, 0, lines)).Bounded();
            if (old != layout) result[picture.Id] = layout;
        }
        return result;
    }

    private sealed class WebDocument(NoteStore store, Guid id, string body)
    {
        public AttachmentHistory Attachments { get; } = new();
        public Guid Revision { get; } = Guid.NewGuid();
        public NoteStore Store { get; } = store;
        public Guid Id { get; } = id;
        public string Body { get; set; } = body;
        public string? LastLoad { get; set; }
    }

    private sealed record WebMessage(string Type, Guid Revision, string? Body, string? Before, WebPicture[]? Images,
        bool Editing, Guid? Id, string? Action, string? Data, int Anchor, bool InTable, Guid[]? Removed, Guid[]? Restored);

    private sealed record WebPicture(Guid Id, string Mode, double X, double Y, double Width, int Anchor)
    {
        public static WebPicture From(Guid id, NoteImageLayout? saved)
        {
            var layout = saved ?? new NoteImageLayout(.18, .14, .64, ImageTextMode.Inline);
            return new(id, layout.Mode.ToString().ToLowerInvariant(), layout.X, layout.Y, layout.Width, layout.Anchor);
        }
    }
}
