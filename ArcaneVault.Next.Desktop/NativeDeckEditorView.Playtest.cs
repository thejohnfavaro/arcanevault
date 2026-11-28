using System.IO;
using System.Windows;

namespace ArcaneVault.Next.Desktop;

public partial class NativeDeckEditorView
{
    private void OnPlaytestDeckClicked(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        try
        {
            var playtest = new NativeDeckPlaytestWindow(
                DeckNameBox.Text, MainboardBox.Text, CommanderBox.Text, FormatBox.Text, catalogPath)
            {
                Owner = Window.GetWindow(this),
                ShowInTaskbar = true
            };
            playtest.Show();
            StatusText.Text = "Playtest opened with the current draft.";
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or
            InvalidOperationException or OverflowException)
        {
            StatusText.Text = "Cannot start playtest: " + ex.Message;
        }
    }
}
