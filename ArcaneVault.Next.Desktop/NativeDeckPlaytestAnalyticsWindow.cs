using ArcaneVault.Next.Collection;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ArcaneVault.Next.Desktop;

/// <summary>Modeless read-only EDH Lab / deck playtest analytics panel.</summary>
public sealed class NativeDeckPlaytestAnalyticsWindow : Window
{
    private readonly Func<NativeDeckPlaytest.AnalyticsReport> getReport;
    private readonly Func<string> exportCsv;
    private readonly TextBlock summary = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock advisory = new() { TextWrapping = TextWrapping.Wrap };
    private readonly DataGrid turns = new()
    {
        IsReadOnly = true, AutoGenerateColumns = true,
        CanUserAddRows = false, CanUserDeleteRows = false,
        SelectionMode = DataGridSelectionMode.Single,
        HeadersVisibility = DataGridHeadersVisibility.Column,
        MinHeight = 185
    };

    public NativeDeckPlaytestAnalyticsWindow(
        Func<NativeDeckPlaytest.AnalyticsReport> getReport,
        Func<string> exportCsv)
    {
        this.getReport = getReport;
        this.exportCsv = exportCsv;
        Title = "Playtest Analytics";
        Width = 625; Height = 710;
        MinWidth = 445; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(18,23,34));
        Foreground = Brushes.White;

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Content = scroll;
        var layout = new StackPanel { Margin = new Thickness(18) };
        scroll.Content = layout;
        layout.Children.Add(new TextBlock
        {
            Text = "Playtest Analytics", FontSize = 23,
            FontWeight = FontWeights.Bold, Foreground = Brushes.White
        });
        layout.Children.Add(new TextBlock
        {
            Text = "Observed solo trials · manual actions · no rules simulation",
            Foreground = Brushes.LightGray, Margin = new Thickness(0,4,0,12)
        });
        var actions = new WrapPanel { Margin = new Thickness(0,0,0,12) };
        layout.Children.Add(actions);
        var refresh = new Button { Content = "Refresh", Padding = new Thickness(12,6,12,6),
            Margin = new Thickness(0,0,8,0) };
        refresh.Click += (_, _) => RefreshReport();
        actions.Children.Add(refresh);
        var export = new Button { Content = "Export CSV", Padding = new Thickness(12,6,12,6) };
        export.Click += (_, _) => Export();
        actions.Children.Add(export);
        summary.FontSize = 14;
        summary.LineHeight = 25;
        layout.Children.Add(summary);
        advisory.Foreground = new SolidColorBrush(Color.FromRgb(181,155,252));
        advisory.Margin = new Thickness(0,16,0,12);
        layout.Children.Add(advisory);
        layout.Children.Add(new TextBlock
        {
            Text = "Current trial · turn by turn", FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0,4,0,8)
        });
        turns.Background = new SolidColorBrush(Color.FromRgb(29,36,51));
        turns.Foreground = Brushes.Black;
        layout.Children.Add(turns);
        layout.Children.Add(new TextBlock
        {
            Text = "Land plays count only cards moved from hand to battlefield and identified as lands. "
                 + "Untapped lands are not a mana-production calculation. "
                 + "Automatic abilities, extra land-drop permissions, MDFCs and spell costs are not simulated. "
                 + "Trials reset with the playtest window; this report is session-only.",
            TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray,
            Margin = new Thickness(0,15,0,0)
        });
        RefreshReport();
    }

    public void RefreshReport()
    {
        var r = getReport();
        summary.Text =
            $"Trials: {r.Games}   ·   Current turn: {r.CurrentTurn}   ·   Mulligans: {r.Mulligans}\n" +
            $"Opening hands sampled: {r.OpeningHands}\n" +
            $"Zero-land openers: {r.ZeroLandOpenings}   ·   5+ land openers: {r.HighLandOpenings}\n" +
            $"Average lands in kept hands: {r.AverageKeptLands:F2}\n" +
            $"Current kept opener: {r.CurrentOpeningLands} land(s)\n" +
            $"Current trial: {r.CurrentLandsPlayed} land plays · {r.CurrentLandDraws} land draws\n" +
            $"Battlefield: {r.CurrentLandOnBattlefield} lands · {r.CurrentUntappedLands} untapped\n" +
            $"Turn 3 reached: {r.TrialsReachingTurnThree} trials\n" +
            $"3 land plays by turn 3: {r.TrialsWithThreeLandPlaysByTurnThree} trials";
        advisory.Text = r.Advisory;
        turns.ItemsSource = r.Turns;
    }

    private void Export()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export Playtest Analytics",
            FileName = "ArcaneVault-Playtest-Analytics.csv",
            DefaultExt = ".csv",
            Filter = "CSV files (*.csv)|*.csv",
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, exportCsv(), new System.Text.UTF8Encoding(true));
            advisory.Text = "Analytics exported.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            ArgumentException)
        {
            advisory.Text = "Export failed: " + ex.Message;
        }
    }
}
