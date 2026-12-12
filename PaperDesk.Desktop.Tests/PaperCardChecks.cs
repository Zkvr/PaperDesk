using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.ViewModels;
using PaperDesk.Desktop.Views;

static partial class UiChecks
{
    private static void CheckPaperCards(string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "settings.json"), Json.Write(new Settings { Animations = false }));
        using var desk = new DeskController(folder);
        var landscape = Landscape(960, 600);
        var portrait = Landscape(360, 600);
        var photo = Add("", "", "fibres", [landscape, portrait]);
        Add("Поездка", "Закат у озера", "linen", [portrait]);
        Add("Планы", "Встретить рассвет на перевале", "smooth", []);
        var manager = new ManagerWindow(desk) { Width = 1040, MinWidth = 1040, Height = 720, ShowActivated = false };
        manager.Show();
        try
        {
            var cards = (ListBox)manager.FindName("Cards");
            Capture("grid");
            ((Button)manager.FindName("ListViewButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Capture("list");
            var initial = desk.Store.ImageIds(photo);
            desk.Store.RemoveImage(photo, initial[0]);
            ((ManagerViewModel)manager.DataContext).Refresh();
            Capture("replacement");
            desk.Store.RemoveImage(photo, initial[1]);
            ((ManagerViewModel)manager.DataContext).Refresh();
            Capture("empty");

            void Capture(string name)
            {
                manager.UpdateLayout();
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                var frame = new DispatcherFrame();
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
                timer.Tick += (_, _) =>
                {
                    if (Descendants(cards).OfType<Image>().Count(i => i.Source != null && i.IsVisible) == (name == "empty" ? 1 : 2) ||
                        elapsed.Elapsed > TimeSpan.FromSeconds(3)) frame.Continue = false;
                };
                timer.Start();
                Dispatcher.PushFrame(frame);
                timer.Stop();
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                manager.UpdateLayout();
                SaveSized(cards, Path.Combine(folder, name + ".png"), name == "grid" ? 236 : 440);
                var items = Descendants(cards).OfType<ListBoxItem>().ToArray();
                Require(items.Length == 3 && items.All(i => (i.ActualWidth > cards.ActualWidth * .8) == (name != "grid")),
                    "Grouped cards must follow the selected view");
                foreach (var item in items)
                {
                    var card = (NoteCard)item.Content;
                    var thumb = Descendants(item).OfType<Image>().Single(i => i.Name == "Thumbnail");
                    if (!card.HasPicture)
                    {
                        Require(!thumb.IsVisible && thumb.Source == null, "Recycled text cards must release old thumbnails");
                        continue;
                    }
                    var image = thumb.Source as BitmapSource;
                    Require(image != null && image.IsFrozen && Math.Max(image.PixelWidth, image.PixelHeight) == 320 &&
                        thumb.IsVisible && thumb.ActualHeight > 40 && thumb.ActualWidth > 25 && thumb.Stretch == Stretch.Uniform,
                        "Visible thumbnails must be bounded and preserve aspect ratio");
                    var landscapeFirst = card.Id == photo && name is "grid" or "list";
                    Require((image!.PixelWidth > image.PixelHeight) == landscapeFirst &&
                        (card.MorePictures == "+1") == landscapeFirst, "First image and additional count must update together");
                }
                Require(cards.Items.OfType<NoteCard>().Single(c => c.Id == photo).HasPicture == (name != "empty"),
                    "The last image removal must restore the empty card");
                Console.WriteLine($"PASS {name} visible thumbnails, aspect, count, fallback and card width");
            }
        }
        finally { manager.Close(); }

        var samples = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var style in new[] { "smooth", "fibres", "linen" })
            samples.Children.Add(new PaperSurface { Width = 250, Height = 170, Margin = new Thickness(5),
                Texture = style, Child = new TextBlock { Text = PaperDesk.Core.L.T(style switch
                { "smooth" => "Гладкая", "linen" => "Лён", _ => "Волокна" }),
                Margin = new Thickness(16), FontFamily = new FontFamily("Segoe Print"), FontSize = 21,
                Foreground = Brushes.DarkSlateGray } });
        samples.Measure(new Size(780, 180));
        samples.Arrange(new Rect(0, 0, 780, 180));
        samples.UpdateLayout();
        SaveSized(samples, Path.Combine(folder, "textures.png"));
        var render = new RenderTargetBitmap(780, 180, 96, 96, PixelFormats.Pbgra32);
        render.Render(samples);
        var planes = new List<byte[]>();
        for (var i = 0; i < 3; i++)
        {
            var plane = new byte[200 * 80 * 4];
            render.CopyPixels(new Int32Rect(25 + 260 * i, 70, 200, 80), plane, 800, 0);
            foreach (var previous in planes)
            {
                var rms = Math.Sqrt(Enumerable.Range(0, 200 * 80).Average(p => Math.Pow(plane[4 * p + 1] - previous[4 * p + 1], 2)));
                Console.WriteLine($"Texture {planes.IndexOf(previous)} vs {i} RMS {rms:F2}");
                Require(rms > 4, "Paper finishes must differ in the body of the sheet");
            }
            planes.Add(plane);
        }

        var sticky = DesktopCardDrag.CreatePreview(desk, photo);
        try
        {
            sticky.Show();
            sticky.UpdateLayout();
            sticky.SettleOnStack(photo, sticky.PaperScreenBounds(), PaperPose.Flat);
            Require(sticky.OwnedWindows.Count == 0, "Disabled animation must skip the landing overlay");
            CheckLandingWindow(sticky, folder);
        }
        finally { sticky.Close(); }

        Guid Add(string title, string body, string texture, byte[][] images)
        {
            var note = new Note { Title = title, Body = body };
            desk.Store.Save(note);
            desk.Store.SavePlacement(desk.Store.GetPlacement(note.Id) with { Texture = texture, Visible = false });
            if (images.Length > 0) Require(desk.Store.AddImages(note.Id, images), "Seed images");
            return note.Id;
        }
    }

    private static byte[] Landscape(int width, int height)
    {
        var scene = new DrawingVisual();
        using (var dc = scene.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Colors.CornflowerBlue, Colors.PeachPuff, 90), null, new Rect(0, 0, width, height));
            dc.DrawEllipse(Brushes.LemonChiffon, null, new Point(width * .67, 205), 71, 71);
            dc.DrawEllipse(Brushes.SlateBlue, null, new Point(width * .14, 500), width * .74, 235);
            dc.DrawEllipse(Brushes.DarkSlateBlue, null, new Point(width, 545), width * .82, 199);
            dc.DrawRectangle(new LinearGradientBrush(Colors.SteelBlue, Colors.MidnightBlue, 90), null, new Rect(0, 463, width, 137));
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(scene);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
