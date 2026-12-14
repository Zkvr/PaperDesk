using System.Windows.Automation;
using PaperDesk.Desktop.Services;

namespace PaperDesk.Desktop.Views;

public partial class ManagerWindow
{
    private ReleaseUpdate? availableUpdate;

    private void ConfigureUpdates()
    {
        void RefreshNotice() => ShowUpdate(desk.Updates.Available);
        desk.Updates.Changed += RefreshNotice;
        Closed += (_, _) => desk.Updates.Changed -= RefreshNotice;
        RefreshNotice();
    }

    internal void ShowUpdate(ReleaseUpdate? release)
    {
        availableUpdate = release;
        UpdateButton.Visibility = release == null ? Visibility.Collapsed : Visibility.Visible;
        if (release == null) return;
        var label = L.F("Скачать обновление {0}", release.Tag);
        UpdateButton.ToolTip = label;
        AutomationProperties.SetName(UpdateButton, label);
    }

    private void OpenUpdates(object sender, RoutedEventArgs args) => desk.ShowUpdates();
}
