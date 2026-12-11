using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.Views;

static partial class UiChecks
{
    static void CheckBadgeRestart(string mode, string folder)
    {
        Directory.CreateDirectory(folder);
        var settings = Path.Combine(folder, "settings.json");
        var state = Path.Combine(folder, "id.txt");
        if (mode == "--badge-write")
        {
            Require(!File.Exists(state), "Use a fresh output directory for the write phase");
            File.WriteAllText(settings, "{\"Animations\":false,\"WelcomePending\":false,\"DesktopLayer\":false}");
        }
        using var desk = new DeskController(folder);
        desk.Start();
        var id = mode == "--badge-write" ? Create() : Guid.Parse(File.ReadAllText(state));
        var window = Application.Current.Windows.OfType<StickyWindow>().Single(w => w.NoteId == id);
        var badge = (Button)window.FindName("ClipCaptionBadge");
        var flip = (Button)window.FindName("ClipFlipButton");
        var body = (NoteBodyEditor)window.FindName("BodyBox");
        const string caption = "Согласовать цвет бумаги";
        if (mode == "--badge-write")
        {
            File.WriteAllText(state, id.ToString());
            Require(!badge.IsVisible, "A fresh clip must have no badge");
            Click(flip);
            ((TextBox)window.FindName("TitleBox")).Text = "Копия заметки";
            foreach (var empty in new[] {" \t\r\n", "<p><br/></p><div>&nbsp;</div>", "<p class='empty'><span>&#8203;</span></p>"})
            {
                body.Text = empty;
                Click(flip);
                Require(!badge.IsVisible, "Empty reverse content must have no badge");
                Click(flip);
            }
            body.Text = caption;
            Require(!badge.IsVisible, "Badge belongs on front only");
            Click(flip);
            Require(badge.IsVisible && AutomationProperties.GetName(badge) == (string)badge.ToolTip, "Named badge must explain its action");
            window.UpdateLayout();
            SaveSized((FrameworkElement)window.Content, Path.Combine(folder, "paperclip.png"));
        }
        else if (mode == "--badge-read")
        {
            Require(desk.Store.Find(id)?.Note.Body == caption && badge.IsVisible, "Caption and badge must survive process restart");
            Click(badge);
            Require(body.IsVisible && !badge.IsVisible, "Badge must open reverse");
            body.Text = "";
            Click(flip);
            Require(!badge.IsVisible, "Clearing must immediately remove badge");
        }
        else Require(desk.Store.Find(id)?.Note.Body == "" && !badge.IsVisible, "Cleared badge must stay absent on next process restart");
        Console.WriteLine($"PASS {mode}, PID {Environment.ProcessId}");
        Guid Create()
        {
            var frame = BitmapSource.Create(120, 80, 96, 96, PixelFormats.Bgr24, null, Enumerable.Repeat((byte)155, 120 * 80 * 3).ToArray(), 360);
            return desk.PlaceClip(ScreenClipWindow.Encode(frame), new Rect(160, 160, 350, 280));
        }
        static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }
}
