using ArcaneVault.Next.Collection;
using Microsoft.Win32;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ArcaneVault.Next.Desktop;

/// <summary>Modeless read-only EDH Lab / deck playtest analytics panel.</summary>
public sealed class NativeDeckPlaytestAnalyticsWindow : Window
{
    private readonly Func<NativeDeckPlaytest.AnalyticsReport> getReport;
    private readonly Func<string> exportCsv;
    private readonly Func<NativeDeckPlaytest.ConsistencySnapshot> captureSnapshot;
    private NativeDeckPlaytest.ConsistencySnapshot? baseline;
    private readonly TextBlock compareStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock compareGuidance = new() { TextWrapping = TextWrapping.Wrap };
    private readonly DataGrid comparison = new()
    {
        IsReadOnly = true, AutoGenerateColumns = true,
        CanUserAddRows = false, CanUserDeleteRows = false,
        HeadersVisibility = DataGridHeadersVisibility.Column,
        MinHeight = 185
    };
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
        Func<string> exportCsv,
        Func<NativeDeckPlaytest.ConsistencySnapshot> captureSnapshot)
    {
        this.getReport = getReport;
        this.exportCsv = exportCsv;
        this.captureSnapshot = captureSnapshot;
        Title = "Playtest Analytics";
        Width = 740; Height = 840;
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
        layout.Children.Add(new Separator { Margin = new Thickness(0,14,0,14) });
        layout.Children.Add(new TextBlock
        {
            Text = "EDH Lab · Consistency comparison",
            FontSize = 18, FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White
        });
        layout.Children.Add(new TextBlock
        {
            Text = "Save a baseline, revise the deck, then load it in another playtest.",
            Foreground = Brushes.LightGray, Margin = new Thickness(0,4,0,9),
            TextWrapping = TextWrapping.Wrap
        });
        var compareActions = new WrapPanel { Margin = new Thickness(0,0,0,10) };
        layout.Children.Add(compareActions);
        var saveBaseline = new Button
        {
            Content = "Save this baseline", Padding = new Thickness(12,6,12,6),
            Margin = new Thickness(0,0,8,4)
        };
        saveBaseline.Click += (_, _) => SaveBaseline();
        compareActions.Children.Add(saveBaseline);
        var loadBaseline = new Button
        {
            Content = "Compare to baseline", Padding = new Thickness(12,6,12,6),
            Margin = new Thickness(0,0,8,4)
        };
        loadBaseline.Click += (_, _) => LoadBaseline();
        compareActions.Children.Add(loadBaseline);
        var clearBaseline = new Button
        {
            Content = "Clear comparison", Padding = new Thickness(12,6,12,6)
        };
        clearBaseline.Click += (_, _) => { baseline = null; RefreshComparison(); };
        compareActions.Children.Add(clearBaseline);
        compareStatus.Foreground = Brushes.LightGray;
        compareStatus.Margin = new Thickness(0,0,0,8);
        layout.Children.Add(compareStatus);
        comparison.Background = new SolidColorBrush(Color.FromRgb(29,36,51));
        comparison.Foreground = Brushes.Black;
        layout.Children.Add(comparison);
        compareGuidance.Foreground = new SolidColorBrush(Color.FromRgb(181,155,252));
        compareGuidance.Margin = new Thickness(0,10,0,0);
        layout.Children.Add(compareGuidance);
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
            $"Average lands in final seven (before bottoming): {r.AverageKeptLands:F2}\n" +
            $"Current kept opener: {r.CurrentOpeningLands} land(s)\n" +
            $"Current trial: {r.CurrentLandsPlayed} land plays · {r.CurrentLandDraws} land draws\n" +
            $"Battlefield: {r.CurrentLandOnBattlefield} lands · {r.CurrentUntappedLands} untapped\n" +
            $"Turn 3 reached: {r.TrialsReachingTurnThree} trials\n" +
            $"3 land plays by turn 3: {r.TrialsWithThreeLandPlaysByTurnThree} trials";
        advisory.Text = r.Advisory;
        turns.ItemsSource = r.Turns;
        RefreshComparison();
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
    private void RefreshComparison()
    {
        if (baseline is null)
        {
            compareStatus.Text = "No baseline loaded.";
            comparison.ItemsSource = null;
            compareGuidance.Text = "";
            return;
        }
        var candidate = captureSnapshot();
        var report = NativeDeckPlaytest.CompareConsistency(baseline, candidate);
        compareStatus.Text = $"Baseline: {baseline.DeckLabel} ({baseline.Format}) · " +
            $"{baseline.Trials} trials\n" +
            $"Current: {candidate.DeckLabel} ({candidate.Format}) · " +
            $"{candidate.Trials} trials";
        comparison.ItemsSource = report.Rows;
        compareGuidance.Text = report.LandBalance + "\n" +
            report.OpeningAssessment + "\n" + report.TurnThreeAssessment +
            "\n" + report.ConfidenceNote;
    }

    private void SaveBaseline()
    {
        var snapshot = captureSnapshot();
        var dialog = new SaveFileDialog
        {
            Title = "Save Playtest Baseline",
            FileName = "ArcaneVault-Playtest-Baseline.json",
            DefaultExt = ".json",
            Filter = "JSON files (*.json)|*.json",
            AddExtension = true, OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            NativeDeckPlaytest.ValidateConsistency(snapshot);
            var json = JsonSerializer.Serialize(snapshot,
                new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(dialog.FileName, json,
                new System.Text.UTF8Encoding(false));
            baseline = snapshot;
            RefreshComparison();
            compareStatus.Text += "\nBaseline saved.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            ArgumentException or JsonException)
        {
            compareStatus.Text = "Could not save baseline: " + ex.Message;
        }
    }

    private void LoadBaseline()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Load Playtest Baseline",
            DefaultExt = ".json",
            Filter = "Arcane Vault baseline (*.json)|*.json",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var file = new FileInfo(dialog.FileName);
            if (file.Length > 64 * 1024)
                throw new InvalidDataException("Baseline file is too large.");
            var snapshot = JsonSerializer.Deserialize<
                NativeDeckPlaytest.ConsistencySnapshot>(
                File.ReadAllText(dialog.FileName));
            NativeDeckPlaytest.ValidateConsistency(snapshot);
            baseline = snapshot;
            RefreshComparison();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            InvalidDataException or ArgumentException or JsonException)
        {
            compareStatus.Text = "Could not load baseline: " + ex.Message;
        }
    }

}
