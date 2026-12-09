using System.IO;
using System.Windows;
using ArcaneVault.Next.Collection;

namespace ArcaneVault.Next.Desktop;

public partial class MainWindow
{
    private async void OnMarketPriceClicked(object sender, RoutedEventArgs e)
    {
        if (closing || !MarketPriceButton.IsEnabled) return;
        MarketPriceButton.IsEnabled=false;
        try
        {
            var folder=Path.Combine(Path.GetDirectoryName(NativeWorkspace.CatalogPath)!, "market-prices");
            FilterStatus.Text="Downloading independent MTGJSON market prices…";
            var result=await NativeMarketFeed.SyncAsync(folder, NativeWorkspace.CatalogPath);
            if(!closing)
            {
                FilterStatus.Text=result;
                MessageBox.Show(this,result+"\n\nExisting collection valuations are unchanged.","MTGJSON market prices");
            }
        }
        catch(Exception ex)
        {
            if(!closing) FilterStatus.Text="Market sync failed; previous quotes retained: "+ex.Message;
        }
        finally { if(!closing) MarketPriceButton.IsEnabled=true; }
    }
}
