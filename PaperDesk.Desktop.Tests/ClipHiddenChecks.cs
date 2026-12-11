using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PaperDesk.Core;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.Views;

static partial class UiChecks
{
    private static void CheckClipWhileHidden(string folder)
    {
        var root = Path.Combine(folder, "profile-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "settings.json"), "{\"WelcomePending\":false,\"Animations\":false}");
        using var desk = new DeskController(root);
        desk.Start();

        var loose = Add("loose");
        var top = Add("stack-top");
        var underneath = Add("stack-underneath");
        var hidden = Add("previously-hidden");
        desk.ShowSticky(loose);
        desk.ShowSticky(hidden);
        Application.Current.Windows.OfType<StickyWindow>().Single(w => w.NoteId == hidden).Close();
        var stack = desk.CreateStack("synthetic-stack");
        desk.AssignStack([top, underneath], stack);
        var minimized = Add("minimized-top");
        var minimizedStack = desk.CreateStack("synthetic-minimized");
        desk.AssignStack([minimized], minimizedStack);
        desk.MinimizeStack(minimizedStack);
        var bitmap = BitmapSource.Create(20, 20, 96, 96, PixelFormats.Bgr24, null, new byte[20 * 20 * 3], 60);
        var png = ScreenClipWindow.Encode(bitmap);
        var normal = Place(280);
        Snapshot("normal-capture-before-hide", [loose, top, normal]);

        desk.ToggleDesktopNotes();
        Snapshot("after-global-hide", []);
        Require(desk.Store.GetPlacement(loose).Visible && desk.Store.GetPlacement(top).Visible &&
            !desk.Store.GetPlacement(hidden).Visible, "Global hide must preserve the stored visibility flags");

        var clip = Place(300);
        Snapshot("first-capture-while-hidden", [clip]);
        Require(desk.IsOnDesktop(desk.Store.GetPlacement(clip)) && !desk.IsOnDesktop(desk.Store.GetPlacement(loose)),
            "The manager must only mark the newly captured card as visible");
        var second = desk.PlaceClip(png, new Rect(320, 240, 280, 220));
        Snapshot("second-capture-while-hidden", [clip, second]);
        var firstWindow = Application.Current.Windows.OfType<StickyWindow>().Single(w => w.NoteId == clip);
        var secondWindow = Application.Current.Windows.OfType<StickyWindow>().Single(w => w.NoteId == second);
        var imageId = desk.Store.ImageIds(clip).Single();
        Require(desk.Store.Find(clip)?.Note.IsClip == true && desk.Store.ReadImage(clip, imageId) is { } stored &&
            stored.SequenceEqual(png) && desk.Store.GetPlacement(clip) is { Visible: true, StackId: null },
            "The clip must be stored as its own visible note with the original PNG");

        desk.ToggleDesktopNotes();
        Snapshot("one-return-after-clips", [loose, top, normal, clip, second]);
        Require(firstWindow.IsVisible && secondWindow.IsVisible, "Returning must retain existing clip windows");
        desk.ToggleDesktopNotes();
        Snapshot("next-hide", []);
        desk.ToggleDesktopNotes();
        Snapshot("next-return", [loose, top, normal, clip, second]);
        var third = Place(340);
        Snapshot("normal-capture-after-return", [loose, top, normal, clip, second, third]);
        Require(desk.Store.GetStack(stack)?.ActiveNoteId == top && desk.Store.GetStack(minimizedStack)?.ActiveNoteId == minimized &&
            !desk.Store.GetPlacement(hidden).Visible, "Capture and return must preserve stack selection and individually hidden notes");
        desk.ToggleDesktopNotes();
        var dismissed = Place(360);
        desk.HideSticky(dismissed);
        Snapshot("dismiss-during-global-hide", []);
        desk.ToggleDesktopNotes();
        Snapshot("return-after-dismiss", [loose, top, normal, clip, second, third]);
        Require(!desk.Store.GetPlacement(dismissed).Visible, "A dismissed clip must remain hidden on return");
        Console.WriteLine("PASS normal captures, two captures during global hide, one return without duplicates, next hide and return, hidden note and minimized stack");

        Guid Place(int x) => desk.PlaceClip(png, new Rect(x, 240, 280, 220), new Vector(26, 24));

        Guid Add(string title)
        {
            var note = new Note { Title = title };
            desk.Store.Save(note);
            return note.Id;
        }

        void Snapshot(string stage, Guid[] expected)
        {
            var windows = Application.Current.Windows.OfType<StickyWindow>().Where(w => w.IsVisible)
                .Select(w => w.NoteId).ToArray();
            Require(windows.ToHashSet().SetEquals(expected) && windows.Length == expected.Length,
                "Unexpected visible windows at " + stage);
            Console.WriteLine($"PASS {stage} ({windows.Length} windows)");
        }
    }
}
