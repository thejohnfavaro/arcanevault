using ArcaneVault.Next.Collection;
using ArcaneVault.Next.Domain;
using System.Windows.Data;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.IO;
using System.Net.Http;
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
    private ListBox? landList;
    private NativeDeckPlaytestAnalyticsWindow? analyticsWindow;
    private bool groupTokens = true;
    private double cardWidth = 96;
    private readonly Dictionary<string,bool> landTypes = new(StringComparer.OrdinalIgnoreCase);
    private readonly TextBox tokenName = new() { Text = "Creature Token", Width = 135, Height = 30, Margin = new Thickness(0, 0, 7, 5) };
    private readonly ComboBox tokenCount = new() { Width = 56, Height = 30, Margin = new Thickness(0, 0, 7, 5) };
    private readonly TextBlock message = new();
    private readonly ComboBox destination = new();
    private int? selectedId;
    private NativeDeckPlaytest.Zone? selectedZone;
    private bool refreshing;
    private readonly string? catalogPath;
    private readonly string deckLabel;
    private readonly string deckFormat;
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
        deckLabel = string.IsNullOrWhiteSpace(deckName) ? "Draft" : deckName;
        deckFormat = format ?? "Unspecified";
        arenaArtwork = string.Equals(format?.Trim(), "Arena Brawl", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(format?.Trim(), "Arena Standard", StringComparison.OrdinalIgnoreCase);
        Closed += (_, _) => artLifetime.Cancel();
        session = new NativeDeckPlaytest(mainboard, commander, format);
        Title = "Playtest — " + (string.IsNullOrWhiteSpace(deckName) ? "Draft" : deckName);
        Width = 1360;
        Height = 820;
        MinWidth = 980;
        MinHeight = 620;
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
            Text = "Drag cards between zones. Inspect a card from its right-click menu.",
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
        AddButton(commands, "Analytics", OpenAnalytics);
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
        var sizeLabel = new TextBlock
        {
            Text = "Card size", Foreground = Brushes.LightGray,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(7, 0, 6, 5)
        };
        commands.Children.Add(sizeLabel);
        var sizeSelect = new ComboBox
        {
            Width = 98, Height = 31, Margin = new Thickness(0, 0, 8, 5),
            ItemsSource = new[] { "Small", "Medium", "Large" }, SelectedIndex = 1
        };
        sizeSelect.SelectionChanged += (_, _) =>
        {
            cardWidth = sizeSelect.SelectedIndex switch { 0 => 64, 2 => 128, _ => 96 };
            foreach (var list in lists.Values) list.ItemTemplate = CardTileTemplate();
            if (landList is not null) landList.ItemTemplate = CardTileTemplate();
            Refresh("Card size updated");
        };
        commands.Children.Add(sizeSelect);
        var tokenGrouping = new CheckBox
        {
            Content = "Group identical tokens", IsChecked = true,
            VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White,
            Margin = new Thickness(0, 0, 10, 5)
        };
        tokenGrouping.Checked += (_, _) => { groupTokens = true; Refresh("Tokens grouped"); };
        tokenGrouping.Unchecked += (_, _) => { groupTokens = false; Refresh("Tokens expanded"); };
        commands.Children.Add(tokenGrouping);
        AddButton(commands, "Undo", () =>
        {
            if (session.Undo())
            {
                selectedId = null; selectedZone = null;
                Refresh("Last action undone");
            }
            else Refresh("Nothing to undo");
        });

        var lifeControls = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
        header.Children.Add(lifeControls);
        AddButton(lifeControls, "Life -5", () => ChangeLife(-5));
        AddButton(lifeControls, "Life -1", () => ChangeLife(-1));
        AddButton(lifeControls, "Life +1", () => ChangeLife(1));
        AddButton(lifeControls, "Life +5", () => ChangeLife(5));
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
        moves.Children.Add(tokenName);
        tokenCount.ItemsSource = Enumerable.Range(1, 10).ToArray();
        tokenCount.SelectedItem = 1;
        moves.Children.Add(tokenCount);
        AddButton(moves, "Create token", () => Execute(() =>
            session.CreateTokens(tokenName.Text, (int)(tokenCount.SelectedItem ?? 1)),
            "Token created"));
        AddButton(moves, "+1/+1", () => ChangeSelectedCounters(1));
        AddButton(moves, "-1/-1", () => ChangeSelectedCounters(-1));
        AddButton(moves, "Move left", () => ReorderSelected(-1));
        AddButton(moves, "Move right", () => ReorderSelected(1));
        AddButton(moves, "Inspect card", InspectSelected);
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

        // Give the two battlefield lanes most of the available tabletop width.
        var zonesGrid = new Grid();
        for (int col = 0; col < 3; col++)
            zonesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        zonesGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) });
        zonesGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
        zonesGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(82) });
        root.Children.Add(zonesGrid);
        AddZone(zonesGrid, NativeDeckPlaytest.Zone.Hand, 0, 0);
        AddZone(zonesGrid, NativeDeckPlaytest.Zone.Battlefield, 0, 1, 2);
        AddZone(zonesGrid, NativeDeckPlaytest.Zone.Command, 1, 0);
        AddZone(zonesGrid, NativeDeckPlaytest.Zone.Graveyard, 1, 1);
        AddZone(zonesGrid, NativeDeckPlaytest.Zone.Exile, 1, 2);
        var info = new Border
        {
            AllowDrop = true,
            Margin = new Thickness(4), Padding = new Thickness(16),
            Background = PanelBrush, CornerRadius = new CornerRadius(8)
        };
        Grid.SetRow(info, 2); Grid.SetColumn(info, 0);
        Grid.SetColumnSpan(info, 3);
        zonesGrid.Children.Add(info);
        info.Child = new TextBlock
        {
            Text = "Library · Drag cards here to put them on top. Use Draw, Next turn, or Shuffle.",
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
        if (card.IsToken) return;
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
                    bitmap.DecodePixelWidth = 180;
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

    private sealed class TappedTiltConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            new RotateTransform(value is true ? 13 : 0);
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    private sealed class TappedOpacityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is true ? 0.64 : 1.0;
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    private DataTemplate CardTileTemplate()
    {
        var row = new FrameworkElementFactory(typeof(StackPanel));
        row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        var image = new FrameworkElementFactory(typeof(Image));
        image.SetValue(FrameworkElement.WidthProperty, cardWidth);
        image.SetValue(FrameworkElement.HeightProperty, cardWidth * 1.375);
        image.SetValue(FrameworkElement.RenderTransformOriginProperty, new Point(0.5, 0.5));
        image.SetBinding(UIElement.RenderTransformProperty,
            new Binding(nameof(NativeDeckPlaytest.Card.Tapped))
            { Converter = new TappedTiltConverter() });
        image.SetBinding(UIElement.OpacityProperty,
            new Binding(nameof(NativeDeckPlaytest.Card.Tapped))
            { Converter = new TappedOpacityConverter() });
        image.SetValue(Image.StretchProperty, Stretch.Uniform);
        image.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
        image.AddHandler(FrameworkElement.LoadedEvent,
            new RoutedEventHandler(LoadCardArtwork));
        row.AppendChild(image);
        // Keep large names constrained so crowded boards remain readable.
        row.SetValue(FrameworkElement.MaxWidthProperty, cardWidth + 112);
        var name = new FrameworkElementFactory(typeof(TextBlock));
        name.SetBinding(TextBlock.TextProperty, new Binding(nameof(NativeDeckPlaytest.Card.Display)));
        name.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        name.SetValue(FrameworkElement.MaxWidthProperty, 106.0);
        name.SetValue(TextBlock.ForegroundProperty, Brushes.White);
        name.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        row.AppendChild(name);
        return new DataTemplate { VisualTree = row };
    }

    private bool IsLand(NativeDeckPlaytest.Card card)
    {
        if (card.IsToken) return false;
        var name = ArenaDeckCardName.Identity(card.Name);
        if (landTypes.TryGetValue(name, out bool land)) return land;
        land = new[] { "Plains", "Island", "Swamp", "Mountain", "Forest",
            "Wastes", "Snow-Covered Plains", "Snow-Covered Island",
            "Snow-Covered Swamp", "Snow-Covered Mountain", "Snow-Covered Forest" }
            .Contains(name, StringComparer.OrdinalIgnoreCase);
        if (!land && !string.IsNullOrWhiteSpace(catalogPath))
        {
            try
            {
                land = CollectionCatalogReview.ReadDetails(catalogPath, name)?
                    .TypeLine.Contains("Land", StringComparison.OrdinalIgnoreCase) == true;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or
                Microsoft.Data.Sqlite.SqliteException or ArgumentException) { }
        }
        landTypes[name] = land;
        return land;
    }

    private void AddZone(Grid layout, NativeDeckPlaytest.Zone zone, int row, int col, int columns = 1)
    {
        var panel = new DockPanel { Margin = new Thickness(4), AllowDrop = true };
        var border = new Border
        {
            Background = PanelBrush, CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10), Child = panel, AllowDrop = true
        };
        Grid.SetRow(border, row);
        Grid.SetColumn(border, col);
        Grid.SetColumnSpan(border, columns);
        layout.Children.Add(border);
        var heading = new TextBlock
        {
            FontWeight = FontWeights.Bold, Foreground = AccentBrush,
            Margin = new Thickness(0, 0, 0, 8), FontSize = 15
        };
        headings[zone] = heading;
        DockPanel.SetDock(heading, Dock.Top);
        panel.Children.Add(heading);
        border.DragOver += AcceptCardDrag;
        border.Drop += (_, e) => DropCard(e, zone);
        panel.DragOver += AcceptCardDrag;
        panel.Drop += (_, e) => DropCard(e, zone);

        ListBox MakeList()
        {
            var list = new ListBox
            {
                Background = BackgroundBrush, Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                SelectionMode = SelectionMode.Single,
                ItemTemplate = CardTileTemplate(),
                AllowDrop = true,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            if (zone == NativeDeckPlaytest.Zone.Battlefield)
            {
                var wrap = new FrameworkElementFactory(typeof(WrapPanel));
                wrap.SetValue(WrapPanel.OrientationProperty, Orientation.Horizontal);
                list.ItemsPanel = new ItemsPanelTemplate(wrap);
            }
                        list.DragOver += AcceptCardDrag;
            list.Drop += (_, e) => DropCard(e, zone);
            list.ContextMenu = new ContextMenu();
            void ContextAction(string caption, Action<NativeDeckPlaytest.Card> action)
            {
                var menu = new MenuItem { Header = caption };
                menu.Click += (_, _) =>
                {
                    if (list.SelectedItem is NativeDeckPlaytest.Card card)
                        Execute(() => action(card), caption);
                };
                list.ContextMenu.Items.Add(menu);
            }
            if (zone == NativeDeckPlaytest.Zone.Battlefield)
            {
                ContextAction("Tap / untap", c => session.ToggleTap(c.Id));
                ContextAction("Add +1/+1 counter", c => session.ChangeCounters(c.Id, 1));
                ContextAction("Remove +1/+1 counter", c => session.ChangeCounters(c.Id, -1));
                ContextAction("Move left", c => session.ReorderBattlefield(c.Id, -1));
                ContextAction("Move right", c => session.ReorderBattlefield(c.Id, 1));
            }
            ContextAction("Inspect card", InspectCard);
            ContextAction("Move to hand", c => session.Move(c.Id, zone, NativeDeckPlaytest.Zone.Hand));
            ContextAction("Move to battlefield", c => session.Move(c.Id, zone, NativeDeckPlaytest.Zone.Battlefield));
            ContextAction("Move to graveyard", c => session.Move(c.Id, zone, NativeDeckPlaytest.Zone.Graveyard));
            ContextAction("Move to exile", c => session.Move(c.Id, zone, NativeDeckPlaytest.Zone.Exile));
            ContextAction("Put on library", c => session.Move(c.Id, zone, NativeDeckPlaytest.Zone.Library));
            list.PreviewMouseRightButtonDown += (_, e) =>
            {
                if (ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject)
                    is ListBoxItem item)
                    list.SelectedItem = item.DataContext;
            };
            list.PreviewMouseLeftButtonDown += (_, e) => dragStart = e.GetPosition(list);
            list.PreviewMouseMove += (_, e) => StartCardDrag(list, e, zone);
            list.MouseDoubleClick += (_, _) =>
            {
                if (zone == NativeDeckPlaytest.Zone.Battlefield &&
                    list.SelectedItem is NativeDeckPlaytest.Card c)
                    Execute(() => session.ToggleTap(c.Id), "Tapped state updated");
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
                    foreach (var other in lists.Values)
                        if (!ReferenceEquals(other, list)) other.SelectedItem = null;
                    if (landList is not null && !ReferenceEquals(landList, list))
                        landList.SelectedItem = null;
                }
                finally { refreshing = false; }
            };
            return list;
        }
        var main = MakeList();
        lists[zone] = main;
        if (zone == NativeDeckPlaytest.Zone.Battlefield)
        {
            var lanes = new Grid();
            lanes.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
            lanes.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
            panel.Children.Add(lanes);
            var spells = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            Grid.SetRow(spells, 0);
            lanes.Children.Add(spells);
            var spellsLabel = new TextBlock { Text = "Permanents & tokens · grouped tiles act on one token", Foreground = Brushes.LightGray };
            DockPanel.SetDock(spellsLabel, Dock.Top);
            spells.Children.Add(spellsLabel);
            spells.Children.Add(main);
            var lands = new DockPanel();
            Grid.SetRow(lands, 1);
            lanes.Children.Add(lands);
            var landLabel = new TextBlock { Text = "Lands", Foreground = Brushes.LightGray };
            DockPanel.SetDock(landLabel, Dock.Top);
            lands.Children.Add(landLabel);
            landList = MakeList();
            lands.Children.Add(landList);
        }
        else panel.Children.Add(main);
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

    private void OpenAnalytics()
    {
        if (analyticsWindow is { IsVisible: true })
        {
            analyticsWindow.Activate();
            return;
        }
        bool IsLandByName(string name) => IsLand(new NativeDeckPlaytest.Card(0, name));
        var window = new NativeDeckPlaytestAnalyticsWindow(
            () => session.Analyze(IsLandByName),
            () => session.AnalyticsCsv(IsLandByName),
            () => session.CaptureConsistency(deckLabel, deckFormat, IsLandByName))
        {
            Owner = this
        };
        analyticsWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(analyticsWindow, window)) analyticsWindow = null; };
        window.Show();
    }

    private void InspectSelected()
    {
        var card = selectedZone is null ? null : session.Cards(selectedZone.Value)
            .FirstOrDefault(c => c.Id == selectedId);
        if (card is null) { Refresh("Select a card to inspect."); return; }
        InspectCard(card);
    }

    private void InspectCard(NativeDeckPlaytest.Card card)
    {
        new NativeDeckPlaytestInspectorWindow(card, catalogPath, arenaArtwork)
        {
            Owner = this
        }.Show();
    }

    private void ChangeLife(int delta) =>
        Execute(() => session.ChangeLife(delta), "Life updated");

    private void ChangeSelectedCounters(int delta) =>
        Execute(() =>
        {
            if (selectedZone != NativeDeckPlaytest.Zone.Battlefield || selectedId is null)
                throw new InvalidOperationException("Select a battlefield card.");
            session.ChangeCounters(selectedId.Value, delta);
        }, "Counters updated");

    private void ReorderSelected(int direction) =>
        Execute(() =>
        {
            if (selectedZone != NativeDeckPlaytest.Zone.Battlefield || selectedId is null)
                throw new InvalidOperationException("Select a battlefield card.");
            session.ReorderBattlefield(selectedId.Value, direction);
        }, "Battlefield order updated");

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
                pair.Value.ItemsSource = pair.Key == NativeDeckPlaytest.Zone.Battlefield
                    ? session.VisibleBattlefield(groupTokens).Where(c => !IsLand(c)).ToArray()
                    : session.Cards(pair.Key).ToArray();
                pair.Value.SelectedItem = session.Cards(pair.Key)
                    .FirstOrDefault(c => c.Id == selectedId && pair.Key == selectedZone);
                headings[pair.Key].Text = pair.Key + " (" + session.Count(pair.Key) + ")";
            }
            if (landList is not null)
            {
                landList.ItemsSource = null;
                landList.ItemsSource = session.VisibleBattlefield(groupTokens)
                    .Where(IsLand).ToArray();
                landList.SelectedItem = session.Cards(NativeDeckPlaytest.Zone.Battlefield)
                    .FirstOrDefault(c => c.Id == selectedId && selectedZone ==
                        NativeDeckPlaytest.Zone.Battlefield && IsLand(c));
            }
        }
        finally { refreshing = false; }
        summary.Text = $"Life {session.Life}   ·   Turn {session.Turn}   ·   Library {session.Count(NativeDeckPlaytest.Zone.Library)}" +
            $"   ·   Hand {session.Count(NativeDeckPlaytest.Zone.Hand)}" +
            $"   ·   Mulligans {session.Mulligans}" +
            (session.BottomRemaining > 0 ? $"   ·   Bottom {session.BottomRemaining} more" : "");
        if (libraryText is not null)
            libraryText.Text = "Library (" + session.Count(NativeDeckPlaytest.Zone.Library) +
                ") · Drop cards to put them on top · Draw / Shuffle";
        message.Text = status;
        analyticsWindow?.RefreshReport();
    }
}
