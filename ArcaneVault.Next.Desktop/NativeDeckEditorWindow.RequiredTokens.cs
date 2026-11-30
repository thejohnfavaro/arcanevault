using ArcaneVault.Next.Collection;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace ArcaneVault.Next.Desktop;

public partial class NativeDeckEditorWindow
{
    private System.Windows.Threading.DispatcherTimer? requiredTokensTimer;
    private int requiredTokensVersion;

    private sealed record RequiredTokenDisplay(
        string Name, string Description, string Sources, string Warning);

    private void OnRequiredTokensNotesChanged(object sender, TextChangedEventArgs e)
    {
        // Notes stay in the unsaved draft until the normal deck Save.
        // Never update collection ownership or token catalog as a side effect.
        UpdateRequiredTokensTabVisibility();
    }

    private void UpdateRequiredTokensTabVisibility()
    {
        if (RequiredTokensTab is null || RequiredTokenNotesBoxUnavailable()) return;
        bool hasTokens = RequiredTokensList?.Items.Count > 0;
        bool hasManual = !string.IsNullOrWhiteSpace(RequiredTokenNotesBox.Text);
        bool visible = hasTokens || hasManual;
        RequiredTokensTab.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (!visible && MainboardModes?.SelectedItem == RequiredTokensTab)
            MainboardModes.SelectedItem = MainboardTextTab;
    }

    private bool RequiredTokenNotesBoxUnavailable() => RequiredTokenNotesBox is null;

    private void OnRequiredTokensRefreshClicked(object sender, RoutedEventArgs e)
        => ScheduleRequiredTokensRefresh(immediate: true);

    private void ScheduleRequiredTokensRefresh(bool immediate = false)
    {
        if (MainboardBox is null || RequiredTokensList is null ||
            RequiredTokensStatus is null || CommanderBox is null ||
            FormatBox is null) return;
        requiredTokensVersion++;
        if (requiredTokensTimer is null)
        {
            requiredTokensTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(350)
            };
            requiredTokensTimer.Tick += async (_, _) =>
            {
                requiredTokensTimer.Stop();
                await RefreshRequiredTokensAsync();
            };
        }
        requiredTokensTimer.Stop();
        requiredTokensTimer.Interval = TimeSpan.FromMilliseconds(immediate ? 1 : 350);
        requiredTokensTimer.Start();
    }

    private async Task RefreshRequiredTokensAsync()
    {
        if (MainboardBox is null || RequiredTokensList is null ||
            RequiredTokensStatus is null) return;
        int version = ++requiredTokensVersion;
        List<(string Name, int Quantity)> entries;
        try
        {
            entries = NativeDeckEditing.ParseMainboard(MainboardBox.Text)
                .Select(x => (x.Name, x.Quantity)).ToList();
            if (UsesCommanderZone(FormatBox.Text) &&
                !string.IsNullOrWhiteSpace(CommanderBox.Text))
                entries.Add((CommanderBox.Text.Trim(), 1));
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or OverflowException)
        {
            RequiredTokensStatus.Text = "Fix the decklist to scan tokens.";
            RequiredTokensList.ItemsSource = null;
            UpdateRequiredTokensTabVisibility();
            return;
        }
        if (string.IsNullOrWhiteSpace(catalogPath) ||
            !System.IO.File.Exists(catalogPath))
        {
            RequiredTokensStatus.Text = "Sync the card catalog to detect tokens offline.";
            RequiredTokensList.ItemsSource = null;
            return;
        }
        RequiredTokensStatus.Text = "Checking token creation...";
        try
        {
            string path = catalogPath;
            var result = await Task.Run(() =>
                NativeDeckRequiredTokens.AnalyzeCatalog(path, entries));
            if (version != requiredTokensVersion) return;
            RequiredTokensList.ItemsSource = result.Tokens.Select(x =>
                new RequiredTokenDisplay(x.Name, x.Description,
                    "Created by: " + string.Join(", ", x.CreatedBy),
                    x.ReviewReason)).ToArray();
            UpdateRequiredTokensTabVisibility();
            RequiredTokensStatus.Text = result.Tokens.Count + " token types" +
                (result.Missing.Count > 0 ?
                    " · " + result.Missing.Count + " cards not found in local catalog" : "") +
                " · Myriad copies omitted.";
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or
            System.IO.IOException or InvalidDataException or ArgumentException)
        {
            if (version != requiredTokensVersion) return;
            RequiredTokensList.ItemsSource = null;
            UpdateRequiredTokensTabVisibility();
            RequiredTokensStatus.Text = "Token scan unavailable: " + ex.Message;
        }
    }
}
