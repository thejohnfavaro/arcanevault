using System.IO;
using System.Windows;
using System.Windows.Threading;
using System.Threading.Tasks;
using ArcaneVault.Next.Collection;

namespace ArcaneVault.Next.Desktop;

public partial class MainWindow
{
    private DispatcherTimer? marketTimer;
    private DateTime marketAttempt=DateTime.MinValue;
    private void StartMarketTimer(){
        MarketAutoButton.Content=NativeMarketFeed.Automatic?"Automatic market refresh: On":"Automatic market refresh: Off";
        marketTimer=new DispatcherTimer{Interval=TimeSpan.FromMinutes(15)};
        marketTimer.Tick+=async (_,_)=>await CheckMarketFeedAsync();
        marketTimer.Start();
        _=CheckMarketFeedAsync();
    }
    private void StopMarketTimer(){marketTimer?.Stop();}
    private async Task CheckMarketFeedAsync(){
        if(closing||catalogSyncBusy||!MarketPriceButton.IsEnabled||!NativeMarketFeed.Automatic||!NativeMarketFeed.Due||!File.Exists(NativeWorkspace.CatalogPath)||DateTime.UtcNow-marketAttempt<TimeSpan.FromHours(2))return;
        await RefreshMarketFeedAsync(false);
    }
    private void OnMarketAutoClicked(object sender,RoutedEventArgs e){
        try{NativeMarketFeed.SetAutomatic(!NativeMarketFeed.Automatic);MarketAutoButton.Content=NativeMarketFeed.Automatic?"Automatic market refresh: On":"Automatic market refresh: Off";if(NativeMarketFeed.Automatic)_=CheckMarketFeedAsync();}
        catch(Exception ex){FilterStatus.Text=ex.Message;}
    }
    private void OnMarketHistoryClicked(object sender,RoutedEventArgs e){
        var history=NativeMarketFeed.History(NativeMarketFeed.Folder);
        var dialog=new Window{Owner=this,Title="Marketplace valuation history",Width=660,Height=540,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var list=new System.Windows.Controls.ListBox{Margin=new Thickness(12)};
        list.ItemsSource=history.Count==0?new[]{"No marketplace valuation snapshots yet."}:history.Select(x=>$"{x.Day}  •  {x.Market}  {x.Currency} {x.Total:N2}  •  {x.PricedRows}/{x.TotalRows} rows priced").ToArray();
        dialog.Content=list;dialog.ShowDialog();
    }
    private async Task LoadInspectorMarketPricesAsync(string id,int version){
        var text=await Task.Run(()=>NativeMarketFeed.Detail(id));
        if(!closing&&version==inspectorRequestVersion)InspectorMarketPrices.Text=text;
    }
    private async void OnMarketPriceClicked(object sender,RoutedEventArgs e)=>await RefreshMarketFeedAsync(true);
    private async Task RefreshMarketFeedAsync(bool manual){
        if(closing||!MarketPriceButton.IsEnabled)return;
        marketAttempt=DateTime.UtcNow;MarketPriceButton.IsEnabled=false;
        try{
            FilterStatus.Text="Downloading independent MTGJSON market prices…";
            var result=await NativeMarketFeed.SyncAsync(NativeMarketFeed.Folder,NativeWorkspace.CatalogPath);
            if(!closing){FilterStatus.Text=result;if(manual)MessageBox.Show(this,result+"\n\nExisting Scryfall valuations are unchanged.","MTGJSON market prices");}
        }catch(Exception ex){if(!closing)FilterStatus.Text="Market sync failed; previous quotes retained: "+ex.Message;}
        finally{if(!closing)MarketPriceButton.IsEnabled=true;}
    }
}
