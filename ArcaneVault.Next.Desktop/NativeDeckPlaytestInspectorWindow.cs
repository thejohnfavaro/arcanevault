using ArcaneVault.Next.Collection;
using ArcaneVault.Next.Domain;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ArcaneVault.Next.Desktop;

/// <summary>Independent, read-only full-card inspector for the temporary playtest.</summary>
public sealed class NativeDeckPlaytestInspectorWindow : Window
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly Image art = new()
    {
        Width = 290, Height = 405, Stretch = Stretch.Uniform,
        HorizontalAlignment = HorizontalAlignment.Center
    };
    private readonly TextBlock title = new()
    {
        FontSize = 21, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
        TextWrapping = TextWrapping.Wrap
    };
    private readonly TextBlock meta = new()
    {
        Foreground = new SolidColorBrush(Color.FromRgb(181,155,252)),
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,9,0,5)
    };
    private readonly TextBlock oracle = new()
    {
        Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap,
        FontSize = 14
    };

    public NativeDeckPlaytestInspectorWindow(NativeDeckPlaytest.Card card,
        string? catalogPath, bool arena)
    {
        Title = "Card details — " + card.Name;
        Width = 590;
        Height = 740;
        MinWidth = 430;
        MinHeight = 490;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(18,23,34));
        Closed += (_, _) => lifetime.Cancel();

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        Content = scroll;
        var root = new StackPanel { Margin = new Thickness(18) };
        scroll.Content = root;
        root.Children.Add(title);
        root.Children.Add(meta);
        root.Children.Add(art);
        root.Children.Add(oracle);
        title.Text = card.Name;
        meta.Text = card.IsToken ? "Playtest token" : "Loading local card details…";
        oracle.Text = card.IsToken
            ? "Temporary playtest token. No catalog details."
            : "Card details are optional; the playtest works offline.";

        if (!card.IsToken && !string.IsNullOrWhiteSpace(catalogPath))
            _ = LoadDetailsAsync(card.Name, catalogPath!, arena, lifetime.Token);
    }

    private async Task LoadDetailsAsync(string displayedName, string catalogPath,
        bool arena, CancellationToken token)
    {
        try
        {
            var name = ArenaDeckCardName.Identity(displayedName);
            var result = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                var details = CollectionCatalogReview.ReadDetails(catalogPath, name);
                if (details is null) return (details, Url: "");
                string url = arena
                    ? NativePrintingArtwork.Read(catalogPath, name, limit: 1,
                        cancellation: token, arenaOnly: true)
                        .Printings.FirstOrDefault()?.ImageUrl ?? ""
                    : details.ArtworkUrl;
                return (details, Url: url);
            }, token);
            if (token.IsCancellationRequested) return;
            var details = result.details;
            if (details is null)
            {
                meta.Text = "Card details unavailable";
                return;
            }
            meta.Text = string.Join(" · ", new[]
            {
                details.TypeLine, details.ManaCost, details.SetCode
            }.Where(x => !string.IsNullOrWhiteSpace(x)));
            oracle.Text = details.OracleText;
            if (!NativeCardArtwork.IsTrustedArtworkUrl(result.Url)) return;
            byte[]? bytes = await NativeCardArtwork.LoadAsync(result.Url, token);
            if (bytes is null || token.IsCancellationRequested) return;
            var bitmap = await Task.Run(() =>
            {
                using var stream = new MemoryStream(bytes);
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = 460;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return (BitmapSource)image;
            }, token);
            if (!token.IsCancellationRequested) art.Source = bitmap;
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or
            HttpRequestException or InvalidDataException or ArgumentException or
            Microsoft.Data.Sqlite.SqliteException)
        {
            if (!token.IsCancellationRequested)
                meta.Text = "Card details unavailable";
        }
    }
}
