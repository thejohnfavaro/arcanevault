using ArcaneVault.Next.Collection;
using ArcaneVault.Next.Domain;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media.Imaging;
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
    private readonly string? catalogPath;
    private readonly bool arenaArtwork;
    private readonly CancellationTokenSource artLifetime = new();
    private readonly SemaphoreSlim artGate = new(3, 3);
    private readonly Dictionary<string, BitmapSource?> artCache =
        new(StringComparer.OrdinalIgnoreCase);
    private const int ArtCacheLimit = 96;
    private sealed record CardDrag(int Id, NativeDeckPlaytest.Zone From);
    private Point dragStart;

    private static readonly Brush BackgroundBrush = new SolidColorBrush(Color.FromRgb(18, 23, 34));
    private static readonly Brush PanelBrush = new SolidColorBrush(Color.FromRgb(29, 36, 51));
    private static readonly Brush AccentBrush = new SolidColorBrush(Color.FromRgb(181, 155, 252));

    public NativeDeckPlaytestWindow(string deckName, string mainboard, string? commander,
        string? format, string? localCatalogPath = null)
    {
        catalogPath = localCatalogPath;
        arenaArtwork = string.Equals(format?.Trim(), "Arena Brawl", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(format?.Trim(), "Arena Standard", StringComparison.OrdinalIgnoreCase);
        Closed += (_, _) => artLifetime.Cancel();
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
            Text = "Drag cards between zones, draw from the library, or use the controls below.",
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
            AllowDrop = true,
            Margin = new Thickness(4), Padding = new Thickness(16),
            Background = PanelBrush, CornerRadius = new CornerRadius(8)
        };
        Grid.SetRow(info, 1); Grid.SetColumn(info, 2);
        zonesGrid.Children.Add(info);
        info.Child = new TextBlock
        {
            Text = "Library\n\nDrag a card here to put it on top.\n\nClick Draw or Next turn to take the top card.\n\nMulligans require putting cards on the bottom.\n\nThis is a manual tabletop sandbox.",
            TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray,
            FontSize = 13
        };
        info.Drop += (_, e) => DropCard(e, NativeDeckPlaytest.Zone.Library);
        info.DragOver += AcceptCardDrag;
        libraryText = (TextBlock)info.Child;
        Refresh("Opening seven drawn");
    }

    private TextBlock? libraryText;

    private void AcceptCardDrag(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(CardDrag)) || session.BottomRemaining > 0)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }
        e.Effects = DragDropEffects.Move;
        e.Handled = true;
    }

    private void DropCard(DragEventArgs e, NativeDeckPlaytest.Zone to)
    {
        if (e.Data.GetData(typeof(CardDrag)) is not CardDrag card) return;
        Execute(() =>
        {
            session.Move(card.Id, card.From, to);
            selectedId = null;
            selectedZone = null;
        }, "Card moved to " + to);
        e.Handled = true;
    }

    private async void LoadCardArtwork(object sender, RoutedEventArgs e)
    {
        if (sender is not Image image || image.DataContext is not NativeDeckPlaytest.Card card)
            return;
        string name = ArenaDeckCardName.Identity(card.Name);
        image.Source = null;
        if (string.IsNullOrWhiteSpace(catalogPath) || artLifetime.IsCancellationRequested)
            return;
        if (artCache.TryGetValue(name, out var already))
        {
            image.Source = already;
            return;
        }
        var token = artLifetime.Token;
        bool entered = false;
        try
        {
            await artGate.WaitAsync(token);
            entered = true;
            if (!artCache.TryGetValue(name, out var art))
            {
                string url = await Task.Run(() =>
                {
                    token.ThrowIfCancellationRequested();
                    var details = CollectionCatalogReview.ReadDetails(catalogPath!, name);
                    if (details is null) return "";
                    return arenaArtwork
                        ? NativePrintingArtwork.Read(catalogPath!, name,
                            limit: 1, cancellation: token, arenaOnly: true)
                            .Printings.FirstOrDefault()?.ImageUrl ?? ""
                        : details.ArtworkUrl;
                }, token);
                byte[]? bytes = NativeCardArtwork.IsTrustedArtworkUrl(url)
                    ? await NativeCardArtwork.LoadAsync(url, token) : null;
                art = bytes is null ? null : await Task.Run(() =>
                {
                    using var stream = new MemoryStream(bytes);
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.DecodePixelWidth = 96;
                    bitmap.StreamSource = stream;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    return (BitmapSource)bitmap;
                }, token);
                if (artCache.Count >= ArtCacheLimit) artCache.Clear();
                artCache[name] = art;
            }
            if (!token.IsCancellationRequested && image.IsLoaded &&
                image.DataContext is NativeDeckPlaytest.Card current && current.Id == card.Id)
                image.Source = art;
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or
            HttpRequestException or InvalidDataException or ArgumentException)
        {
            // Missing/offline card art never blocks play.
        }
        finally
        {
            if (entered) artGate.Release();
        }
    }

    private void StartCardDrag(object sender, MouseEventArgs e, NativeDeckPlaytest.Zone zone)
    {
        if (e.LeftButton != MouseButtonState.Pressed || session.BottomRemaining > 0 ||
            sender is not ListBox list || list.SelectedItem is not NativeDeckPlaytest.Card card)
            return;
        Point current = e.GetPosition(list);
        if (Math.Abs(current.X - dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;
        DragDrop.DoDragDrop(list,
            new DataObject(typeof(CardDrag), new CardDrag(card.Id, zone)),
            DragDropEffects.Move);
    }

    private static DataTemplate CardTileTemplate()
    {
        var row = new FrameworkElementFactory(typeof(StackPanel));
        row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        var image = new FrameworkElementFactory(typeof(Image));
        image.SetValue(FrameworkElement.WidthProperty, 60.0);
        image.SetValue(FrameworkElement.HeightProperty, 84.0);
        image.SetValue(Image.StretchProperty, Stretch.Uniform);
        image.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
        image.AddHandler(FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, e) => { }));
        row.AppendChild(image);
        var name = new FrameworkElementFactory(typeof(TextBlock));
        name.SetBinding(TextBlock.TextProperty, new Binding(nameof(NativeDeckPlaytest.Card.Display)));
        name.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        name.SetValue(TextBlock.ForegroundProperty, Brushes.White);
        name.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        row.AppendChild(name);
        return new DataTemplate { VisualTree = row };
    }

    private static IEnumerable<T> FindDescendants<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var descendant in FindDescendants<T>(child)) yield return descendant;
        }
    }

    private void AddZone(Grid layout, NativeDeckPlaytest.Zone zone, int row, int col)
    {
        var panel = new DockPanel { Margin = new Thickness(4), AllowDrop = true };
        var border = new Border
        {
            Background = PanelBrush, CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10), Child = panel, AllowDrop = true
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
            BorderThickness = new Thickness(0),
            SelectionMode = SelectionMode.Single,
            ItemTemplate = CardTileTemplate()
        };
        list.AllowDrop = true;
        list.DragOver += AcceptCardDrag;
        list.Drop += (_, e) => DropCard(e, zone);
        border.DragOver += AcceptCardDrag;
        border.Drop += (_, e) => DropCard(e, zone);
        panel.Drop += (_, e) => DropCard(e, zone);
        list.PreviewMouseLeftButtonDown += (_, e) => dragStart = e.GetPosition(list);
        list.PreviewMouseMove += (_, e) => StartCardDrag(list, e, zone);
        list.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
        {
            if (sender is ListBox host)
                host.Dispatcher.BeginInvoke(new Action(() =>
                {
                    foreach (var tile in FindDescendants<Image>(host))
                        LoadCardArtwork(tile, new RoutedEventArgs());
                }));
        }));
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
        if (libraryText is not null)
            libraryText.Text = "Library (" + session.Count(NativeDeckPlaytest.Zone.Library) +
                ")\\n\\nDrop cards here to place them on top.\\n\\n" +
                "Use Draw, Next turn, or Shuffle library.";
        message.Text = status;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            foreach (var list in lists.Values)
                foreach (var image in FindDescendants<Image>(list))
                    if (image.Source is null) LoadCardArtwork(image, new RoutedEventArgs());
        }));
    }
}
