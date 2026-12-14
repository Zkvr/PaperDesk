using PaperDesk.Desktop.Services;

namespace PaperDesk.Desktop.Views;

internal partial class UpdatePane : UserControl
{
    private readonly UpdateCenter center;
    private readonly string localNotes = InstalledNotes();
    internal Func<bool>? CanInstall { get; set; }
    internal bool Automatic => Auto.IsChecked == true;

    internal UpdatePane(UpdateCenter updates, bool automatic)
    {
        center = updates;
        InitializeComponent();
        Auto.IsChecked = automatic;
        Loaded += (_, _) => { center.Changed += Render; Render(); };
        Unloaded += (_, _) => center.Changed -= Render;
        Render();
    }

    private static string InstalledNotes()
    {
        var assembly = typeof(UpdatePane).Assembly;
        using var stream = (L.IsRussian ? assembly.GetManifestResourceStream("PaperDesk.News.ru") : null)
            ?? assembly.GetManifestResourceStream("PaperDesk.News.en");
        if (stream == null) return "";
        using var text = new StreamReader(stream);
        return text.ReadToEnd().Trim();
    }

    private void Render()
    {
        var phase = center.Phase;
        var release = center.Available;
        var installed = center.Installed;
        var ready = phase == UpdatePhase.Ready;
        var downloading = phase == UpdatePhase.Downloading;
        InstalledBuild.Text = "PaperDesk " + ReleaseUpdates.CurrentVersion;
        Format.Text = "Windows x64  ·  " + L.T(!center.Supported ? "Сборка для разработки" : installed ? "Установленная версия" : "Переносная версия");
        var size = release == null ? "" : release.Size < 1024 * 512 ? L.F("{0} КБ", Math.Ceiling(release.Size / 1024d)) : L.F("{0} МБ", (release.Size / 1048576d).ToString("0.#", L.DisplayCulture));
        Headline.Text = phase switch
        {
            UpdatePhase.Checking => L.T("Проверяем GitHub Releases…"),
            UpdatePhase.Current => L.T("Установлена последняя версия"),
            UpdatePhase.Available => L.F("Доступна PaperDesk {0}", release?.Version ?? ""),
            UpdatePhase.Downloading => L.F("Загрузка обновления {0}%", center.Progress),
            UpdatePhase.Ready => L.F("Версия {0} готова к установке", release?.Version ?? ""),
            UpdatePhase.Installing => L.T("Сохраняем заметки и готовим обновление…"),
            UpdatePhase.Restarting => L.T("Запускаем обновление…"),
            _ => L.T(center.Supported ? "Обновления PaperDesk" : "Обновления доступны в готовой сборке")
        };
        Detail.Text = phase switch
        {
            UpdatePhase.Available => L.F("Проверена подпись списка файлов. Размер загрузки {0}.", size),
            UpdatePhase.Downloading => L.F("Загружаем {0}. После загрузки проверим файл.", size),
            UpdatePhase.Ready when installed => L.T("Файл проверен. PaperDesk сохранит копию библиотеки и настроек, закроется и запустит установщик."),
            UpdatePhase.Ready => L.T("Файл проверен. Новая версия откроется в соседней папке с текущими заметками. Сохраните прежнюю папку с данными."),
            UpdatePhase.Checking => L.T("Сверяем версию и данные выпуска."),
            UpdatePhase.Current => L.T("Более новых выпусков на GitHub пока нет."),
            UpdatePhase.Installing or UpdatePhase.Restarting => L.T("Дождитесь завершения операции."),
            _ => L.T("Вы сами выбираете, когда скачать и установить новую версию.")
        };
        Glyph.Kind = ready || phase == UpdatePhase.Current ? "Check" : phase == UpdatePhase.Checking ? "Flip" : "Import";
        Failure.Text = center.Issue switch
        {
            UpdateIssue.Verification => L.T("Подлинность обновления не подтверждена. Файл не запущен. Повторите проверку позже."),
            UpdateIssue.Network => L.T("Не удалось связаться с GitHub. Проверьте подключение и повторите попытку."),
            UpdateIssue.Save => L.T("Не удалось сохранить все изменения или резервную копию. Проверьте черновики и свободное место."),
            UpdateIssue.FolderExists => L.T("Папка этой версии уже существует. Она оставлена без изменений. Можно сохранить ZIP отдельно."),
            UpdateIssue.Disk => L.T("Проверьте свободное место и доступ к папке для обновления."),
            UpdateIssue.Launch => L.T("Windows не запустила обновление. Текущая версия остаётся открытой."),
            UpdateIssue.Canceled => L.T("Операция отменена."),
            _ => ""
        };
        Failure.Visibility = Show(Failure.Text.Length != 0);
        Failure.SetResourceReference(TextBlock.ForegroundProperty, center.Issue == UpdateIssue.Canceled ? "MutedInk" : "WarningInk");
        Detail.Visibility = Show(phase != UpdatePhase.Idle || center.Issue == UpdateIssue.None);
        Track.Visibility = Show(downloading);
        Fill.RenderTransform = new ScaleTransform(center.Progress / 100d, 1);
        Check.Visibility = Show(!center.Busy && !ready && center.Supported);
        Primary.Visibility = Show(ready || phase == UpdatePhase.Available);
        Primary.Content = ready ? L.T(installed ? "Установить и закрыть" : "Запустить новую версию") : L.T("Скачать обновление");
        Primary.IsEnabled = center.Issue != UpdateIssue.FolderExists;
        Cancel.Visibility = Show(center.CanCancel);
        SaveCopy.Visibility = Show(ready && !installed);
        Actions.Visibility = Show(Primary.Visibility == Visibility.Visible || center.CanCancel);
        ChangesTitle.Text = release == null ? L.F("Новое в PaperDesk {0}", ReleaseUpdates.CurrentVersion) : L.T("Что нового");
        Notes.Text = release?.Notes ?? localNotes;
        Changes.Visibility = Show(Notes.Text.Length != 0);
        Auto.IsEnabled = center.Supported;
        LastCheck.Visibility = Show(center.LastCheck != default);
        LastCheck.Text = center.LastCheck == default ? "" :
            L.F("Последняя проверка {0}", center.LastCheck.ToLocalTime().ToString("g", L.DisplayCulture));
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
    private async void CheckClick(object sender, RoutedEventArgs e) => await center.CheckAsync();
    private async void PrimaryClick(object sender, RoutedEventArgs e)
    {
        if (center.Phase == UpdatePhase.Ready)
        {
            if (CanInstall?.Invoke() != false) await center.InstallAsync();
        }
        else await center.DownloadAsync();
    }
    private void CancelClick(object sender, RoutedEventArgs e) => center.Cancel();
    private async void SaveClick(object sender, RoutedEventArgs e) => await center.SavePortableAsync(Window.GetWindow(this));
}
