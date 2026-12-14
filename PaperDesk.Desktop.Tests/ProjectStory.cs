using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Views;
using static ReleaseArtwork;

static partial class UiChecks
{
    private sealed partial class Story
    {
        private BitmapSource Wallpaper() => Raster(width, height, dc =>
        {
            Paper(dc, new Rect(0, 0, width, height), 32);
            Emblem(dc, "Alps", new Rect(435, height - 315, 840, 283), accent);
            dc.PushTransform(new RotateTransform(-6, 250, height - 185));
            Type(dc, "Keep exploring", new Point(50, height - 233), 66, ink, true);
            Emblem(dc, "Scribble", new Rect(237, height - 150, 192, 12), accent);
            dc.Pop();
            Jet(dc, 48, height - 123, .49);
        });

        private static void WaitForPictures(FrameworkElement element, bool cover = false)
        {
            PumpUntil(() =>
            {
                var ready = Descendants(element).OfType<Image>().Where(i => i.IsVisible && i.Source != null).ToArray();
                return ready.Any(i => i.Name == "Thumbnail") && (!cover || ready.Any(i => i.Name == "Print"));
            }, "Render the actual image on the card and the folder.");
            Idle();
        }

        private void ProjectStory()
        {
            var data = SeedFolders(desk, photo);
            var project = data.Folder;
            desk.Store.SaveStack(desk.Stack(project) with { X = 32, Y = 32, Width = 365, Height = 410 });
            foreach (var item in desk.ProjectSheets(project))
            {
                var placement = desk.Store.GetPlacement(item.Id);
                desk.Store.SavePlacement(placement with { Font = "Caveat", FontSize = 25 });
            }
            desk.Start();
            var manager = new ManagerWindow(desk) { Width = 1220, Height = 802, ShowActivated = false };
            try
            {
                manager.Show();
                manager.StopMotion();
                var room = manager.ProjectRoom;
                var kitchen = desk.Store.AllStacks().Single(s => s.Name == "Kitchen").Id;
                manager.OpenProjects(project);
                manager.UpdateLayout();
                WaitForPictures(room, true);
                var root = manager.RootFrame;
                var board = Print(root);
                Png(board, Path.Combine(output, "folders.png"));
                width = board.PixelWidth;
                height = board.PixelHeight;
                var wall = Wallpaper();
                void Visit(Guid id)
                {
                    room.Select(id);
                    manager.UpdateLayout();
                    if (id == project) WaitForPictures(room, true);
                    manager.StopMotion();
                    Idle();
                    board = Print(root);
                }
                void Show(Point point, double pulse = 0, int hold = 1) => Emit(dc =>
                {
                    dc.DrawImage(wall, At(wall, new Point()));
                    dc.DrawImage(board, At(board, new Point()));
                    Pointer(dc, point, pulse);
                }, hold);
                var enter = new Point(width + 5, height + 5);
                var folder = Center((ListBoxItem)room.Folders.ItemContainerGenerator.ContainerFromItem(room.Folders.SelectedItem), root);
                Visit(kitchen);
                Show(enter, hold: 15);
                RunFrames(21, t => Show(Travel(enter, folder, t, 80)));
                RunFrames(4, t => Show(folder, t));
                Visit(project);
                Require(room.Score.Text == "1 of 3 done" && room.TaskTitle.Text == "Pack the camera", "Show the first open task.");
                Show(folder, hold: 19);
                var spread = Center(room.ArrangeSheets, root);
                RunFrames(16, t => Show(Travel(folder, spread, t, 17)));
                RunFrames(4, t => Show(spread, t));
                Click(room.ArrangeSheets);
                Idle();
                var sheets = Application.Current.Windows.OfType<StickyWindow>().Where(c => c.IsVisible).ToArray();
                Require(sheets.Length == 3 && manager.WindowState == WindowState.Minimized && desk.FocusedProjectId == project,
                    "Spread out must isolate exactly the project's three live sheets.");
                foreach (var sheet in sheets)
                {
                    sheet.StopMotion();
                    sheet.UpdateLayout();
                }
                Point Place(StickyWindow sheet) => new(sheet.Left, sheet.Top + 35);
                var trip = sheets.Single(c => c.NoteId == data.Trip);
                var check = Descendants(trip.BodyBox).OfType<CheckBox>().ElementAt(1);
                var task = Place(trip) + (Vector)Center(check, (FrameworkElement)trip.Content);
                BitmapSource Desk() => Raster(width, height, dc =>
                {
                    dc.DrawImage(wall, At(wall, new Point()));
                    foreach (var sheet in sheets)
                    {
                        var paper = Print(sheet);
                        var area = At(paper, Place(sheet));
                        Require(new Rect(0, 0, width, height).Contains(area), $"Check your display size. Sheet outside camera: {area}");
                        dc.DrawImage(paper, area);
                    }
                });
                board = Desk();
                Png(board, Path.Combine(output, "spread.png"));
                Show(spread, hold: 18);
                RunFrames(25, t => Show(Travel(spread, task, t, 54)));
                RunFrames(4, t => Show(task, t));
                check.IsChecked = true;
                check.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                trip.Flush();
                Idle();
                board = Desk();
                Show(task, hold: 14);
                var leave = new Point(407, height + 7);
                RunFrames(14, t => Show(Travel(task, leave, t, 5)));
                manager.WindowState = WindowState.Normal;
                manager.UpdateLayout();
                Visit(project);
                Require(room.Score.Text == "2 of 3 done" && room.TaskTitle.Text == "Grab snacks", "The completed task must advance the folder.");
                Show(leave, hold: 21);
                var back = Center(manager.ReturnDesk, root);
                RunFrames(20, t => Show(Travel(leave, back, t, 68)));
                RunFrames(4, t => Show(back, t));
                Click(manager.ReturnDesk);
                Require(desk.FocusedProjectId == null, "Restore the everyday desk.");
                Visit(project);
                Show(back, hold: 10);
                var tray = Center((ListBoxItem)room.Folders.ItemContainerGenerator.ContainerFromIndex(2), root);
                RunFrames(13, t => Show(Travel(back, tray, t, 12)));
                RunFrames(3, t => Show(tray, t));
                Visit(kitchen);
                RunFrames(13, t => Show(Travel(tray, enter, t, 8)));
                Hold(6);
                Console.WriteLine("PASS focus, spread, check off a real task and return to the original desk");
            }
            finally { manager.Close(); }
        }
    }
}
