using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.ViewModels;
using PaperDesk.Desktop.Views;
using static ReleaseArtwork;

static partial class UiChecks
{
    private sealed partial class Story
    {
        private void Gallery()
        {
            void Download(string filename, string text, bool zip)
            {
                var foreground = zip ? ink : Brushes.White;
                var art = Raster(436, 78, dc =>
                {
                    dc.DrawRoundedRectangle(zip ? Paint("#FFFDF6") : accent, Stroke(zip ? ink : accent, 2.2),
                        new Rect(3, 3, 430, 72), 36, 36);
                    dc.PushTransform(new TranslateTransform(29, 24));
                    if (zip)
                    {
                        dc.DrawGeometry(Paint("#FFDF61"), Stroke(ink, 2.2),
                            Geometry.Parse("F1 M1 22V2H13L16 6H32V25H1Z M1 25L5 11H36L31 25Z"));
                    }
                    else
                    {
                        dc.DrawImage(Mark, new Rect(-4, -5, 40, 40));
                    }
                    dc.Pop();
                    Type(dc, text, new Point(zip ? 99 : 81, 29), 23, foreground, false, FontWeights.SemiBold);
                    dc.DrawGeometry(null, Stroke(foreground, 2.5), Geometry.Parse("M389 27V45M380 37L389 46L398 37M377 51H401"));
                }, 2);
                Png(art, Path.Combine(output, filename + ".png"));
            }
            Download("install", "Download for Windows", false);
            Download("portable", "Get the portable ZIP", true);

            var data = SeedFolders(desk, photo);
            desk.Store.SavePlacement(desk.Store.GetPlacement(data.Trip) with { Font = "Caveat", FontSize = 23 });
            var manager = new ManagerWindow(desk) { Width = 1300, Height = 830, ShowActivated = false };
            try
            {
                void Save(string basename)
                {
                    manager.StopMotion();
                    manager.UpdateLayout();
                    Idle();
                    Png(Print(manager.RootFrame), Path.Combine(output, basename + ".png"));
                }
                manager.Show();
                manager.UpdateLayout();
                WaitForPictures(manager.Cards);
                Save("library");
                manager.Cards.SelectedItem = manager.Cards.Items.Cast<NoteCard>().Single(n => n.Id == data.Trip);
                Save("manager");
                Require(manager.EditBody.Text == desk.Store.Find(data.Trip)!.Note.Body, "Display the real checklist.");
                desk.UpdateSettings(desk.Settings with { Theme = "ink" });
                WaitForPictures(manager.Cards);
                Save("manager-ink");
                manager.OpenProjects(data.Folder);
                manager.UpdateLayout();
                WaitForPictures(manager.ProjectRoom, true);
                Save("folders-ink");
                desk.UpdateSettings(desk.Settings with { Theme = "notebook" });
                WaitForPictures(manager.ProjectRoom, true);
                Save("folders");
                Console.WriteLine("PASS real notebook, checklist and projects on both paper and ink");
            }
            finally { manager.Close(); }
        }
    }
}
