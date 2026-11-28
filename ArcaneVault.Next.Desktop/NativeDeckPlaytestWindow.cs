using ArcaneVault.Next.Collection;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ArcaneVault.Next.Desktop;

/// <summary>
/// Modeless, in-memory deck goldfishing. Deliberately no collection, deck
/// persistence, Arena telemetry or rules enforcement.
/// </summary>
public sealed class NativeDeckPlaytestWindow : Window
{
    private readonly NativeDeckPlaytest session;
    private readonly Dictionary<NativeDeckPlaytest.Zone, ListBox> lists = [];
    private readonly Dictionary<NativeDeckPlaytest.Zone, TextBlock> headings = [];
    private readonly TextBlock summary = new();
    private readonly TextBlock message = new();
    private readonly ComboBox destination = new();
    private int? selectedId;
    private NativeDeckPlaytest.Zone? selectedZone;
    private bool refreshing;

    private static readonly Brush BackgroundBrush = new SolidColorBrush(Color.FromRgb(18, 23, 34));
    private static readonly Brush PanelBrush = new SolidColorBrush(Color.FromRgb(29, 36, 51));
    private static readonly Brush AccentBrush = new SolidColorBrush(Color.FromRgb(181, 155, 252));

    public NativeDeckPlaytestWindow(string deckName, string mainboard, string? commander,
        string? format)
    {
        session = new NativeDeckPlaytest(mainboard, commander, format);
        Title = "Playtest — " + (string.IsNullOrWhiteSpace(deckName) ? "Draft" : deckName);
        Width = 1120;
        Height = 760;
        MinWidth = 880;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = BackgroundBrush;
        Foreground = Brushes.White;

        var root = new DockPanel { Margin = new Thickness(16) };
        Content = root;
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        header.Children.Add(new TextBlock
        {
            Text = "Solo Playtest", FontSize = 23, FontWeight = FontWeights.Bold,
            Foreground = AccentBrush
        });
        header.Children.Add(new TextBlock
        {
            Text = "A tabletop sandbox. Move cards manually; no rules are enforced or saved.",
            Foreground = Brushes.LightGray, Margin = new Thickness(0, 3, 0, 12)
        });
        var commands = new WrapPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(commands);
        AddButton(commands, "New game", () =>
        {
            session.NewGame();
            selectedId = null; selectedZone = null;
            Refresh("New game · opening seven drawn");
        });
        AddButton(commands, "Mulligan", () =>
            Execute(() => session.Mulligan(), "Mulligan hand drawn"));
        AddButton(commands, "Bottom selected", () =>
            Execute(() =>
            {
                if (selectedZone != NativeDeckPlaytest.Zone.Hand || selectedId is null)
                    throw new InvalidOperationException("Choose a card in hand to bottom.");
                session.Bottom(selectedId.Value);
                selectedId = null; selectedZone = null;
            }, "Card moved to bottom of library"));
        AddButton(commands, "Draw", () =>
            Execute(() => session.Draw(), "Drew a card"));
        AddButton(commands, "Next turn", () =>
            Execute(() => session.NextTurn(), "Next turn · untapped and drew"));
        AddButton(commands, "Shuffle library", () =>
            Execute(() => session.ShuffleLibrary(), "Library shuffled"));
        AddButton(commands, "Undo", () =>
        {
            if (session.Undo())
            {
                selectedId = null; selectedZone = null;
                Refresh("Last action undone");
            }
            else Refresh("Nothing to undo");
        });

        summary.Foreground = AccentBrush;
        summary.FontWeight = FontWeights.SemiBold;
        summary.Margin = new Thickness(0, 12, 0, 5);
        header.Children.Add(summary);

        var footer = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        var moves = new WrapPanel();
        footer.Children.Add(moves);
        moves.Children.Add(new TextBlock
        {
            Text = "Move selected card to:", VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0)
        });
        destination.Width = 145;
        destination.Height = 32;
        destination.Margin = new Thickness(0, 0, 10, 4);
        destination.ItemsSource = Enum.GetValues<NativeDeckPlaytest.Zone>();
        destination.SelectedItem = NativeDeckPlaytest.Zone.Battlefield;
        moves.Children.Add(destination);
        AddButton(moves, "Move card", MoveSelected);
        AddButton(moves, "Tap / untap", () =>
            Execute(() =>
            {
                if (selectedZone != NativeDeckPlaytest.Zone.Battlefield || selectedId is null)
                    throw new InvalidOperationException("Select a battlefield card to tap.");
                session.ToggleTap(selectedId.Value);
            }, "Tapped state updated"));
        message.TextWrapping = TextWrapping.Wrap;
        message.Foreground = Brushes.LightGray;
        message.Margin = new Thickness(0, 8, 0, 0);
        footer.Children.Add(message);

        var zonesGrid = new Grid();
        for (int col = 0; col < 3; col++)
            zonesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int row = 0; row < 2; row++)
            zonesGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(zonesGrid);
        AddZone(zonesGrid, NativeDeckPlaytest.Zone.Hand, 0, 0);
        AddZone(zonesGrid, NativeDeckPlaytest.Zone.Battlefield, 0, 1);
        AddZone(zonesGrid, NativeDeckPlaytest.Zone.Command, 0, 2);
        AddZone(zonesGrid, NativeDeckPlaytest.Zone.Graveyard, 1, 0);
        AddZone(zonesGrid, NativeDeckPlaytest.Zone.Exile, 1, 1);
        var info = new Border
        {
            Margin = new Thickness(4), Padding = new Thickness(16),
            Background = PanelBrush, CornerRadius = new CornerRadius(8)
        };
        Grid.SetRow(info, 1); Grid.SetColumn(info, 2);
        zonesGrid.Children.Add(info);
        info.Child = new TextBlock
        {
            Text = "How to play\n\nSelect a card in a zone, choose its destination, and click Move card.\n\nMove cards to the library to put them on top. Use Bottom selected during a London mulligan.\n\nNext turn untaps the battlefield and draws one card.\n\nUse Undo to reverse your last action.",
            TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray,
            FontSize = 13
        };
        Refresh("Opening seven drawn");
    }

    private void AddZone(Grid layout, NativeDeckPlaytest.Zone zone, int row, int col)
    {
        var panel = new DockPanel { Margin = new Thickness(4) };
        var border = new Border
        {
            Background = PanelBrush, CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10), Child = panel
        };
        Grid.SetRow(border, row);
        Grid.SetColumn(border, col);
        layout.Children.Add(border);
        var heading = new TextBlock
        {
            FontWeight = FontWeights.Bold, Foreground = AccentBrush,
            Margin = new Thickness(0, 0, 0, 8), FontSize = 15
        };
        headings[zone] = heading;
        DockPanel.SetDock(heading, Dock.Top);
        panel.Children.Add(heading);
        var list = new ListBox
        {
            Background = BackgroundBrush, Foreground = Brushes.White,
            BorderThickness = new Thickness(0), DisplayMemberPath = nameof(NativeDeckPlaytest.Card.Display),
            SelectionMode = SelectionMode.Single
        };
        list.SelectionChanged += (_, _) =>
        {
            if (refreshing || list.SelectedItem is not NativeDeckPlaytest.Card card)
                return;
            selectedId = card.Id;
            selectedZone = zone;
            refreshing = true;
            try
            {
                foreach (var other in lists)
                    if (other.Key != zone) other.Value.SelectedItem = null;
            }
            finally { refreshing = false; }
        };
        lists[zone] = list;
        panel.Children.Add(list);
    }

    private static void AddButton(Panel row, string label, Action command)
    {
        var button = new Button
        {
            Content = label, Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 7, 5), MinHeight = 30,
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromRgb(62, 52, 91)),
            BorderBrush = AccentBrush
        };
        button.Click += (_, _) => command();
        row.Children.Add(button);
    }

    private void Execute(Action action, string success)
    {
        try
        {
            action();
            Refresh(success);
        }
        catch (Exception ex) when (ex is InvalidOperationException or
            InvalidDataException or ArgumentException)
        {
            Refresh(ex.Message);
        }
    }

    private void MoveSelected() => Execute(() =>
    {
        if (selectedId is null || selectedZone is null)
            throw new InvalidOperationException("Select a card to move.");
        if (destination.SelectedItem is not NativeDeckPlaytest.Zone to)
            throw new InvalidOperationException("Choose a destination.");
        session.Move(selectedId.Value, selectedZone.Value, to);
        selectedId = null; selectedZone = null;
    }, "Card moved");

    private void Refresh(string status)
    {
        refreshing = true;
        try
        {
            foreach (var pair in lists)
            {
                pair.Value.ItemsSource = null;
                pair.Value.ItemsSource = session.Cards(pair.Key).ToArray();
                pair.Value.SelectedItem = session.Cards(pair.Key)
                    .FirstOrDefault(c => c.Id == selectedId && pair.Key == selectedZone);
                headings[pair.Key].Text = pair.Key + " (" + session.Count(pair.Key) + ")";
            }
        }
        finally { refreshing = false; }
        summary.Text = $"Turn {session.Turn}   ·   Library {session.Count(NativeDeckPlaytest.Zone.Library)}" +
            $"   ·   Hand {session.Count(NativeDeckPlaytest.Zone.Hand)}" +
            $"   ·   Mulligans {session.Mulligans}" +
            (session.BottomRemaining > 0 ? $"   ·   Bottom {session.BottomRemaining} more" : "");
        message.Text = status;
    }
}
