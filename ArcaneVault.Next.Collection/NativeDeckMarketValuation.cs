using ArcaneVault.Next.Domain;
namespace ArcaneVault.Next.Collection;

/// <summary>Paper replacement estimates; never values proxies as owned cards.</summary>
public static class NativeDeckMarketValuation
{
    public static bool IsArena(string? format){
        string f=(format??"").Trim().ToLowerInvariant();
        return f.Contains("arena")||f.Contains("brawl")||f is "historic" or "alchemy" or "explorer" or "timeless";
    }
    public sealed record Result(string Market,int Required,int Priced,long Owned,long PricedOwned,long PricedMissing,decimal Total,decimal OwnedValue,decimal MissingValue,IReadOnlyDictionary<string,decimal> Units){
        private string Money(decimal n)=>(Market=="cardmarket"?"EUR ":"USD ")+n.ToString("N2",System.Globalization.CultureInfo.InvariantCulture);
        public string UnitLabel(string name)=>Units.TryGetValue(ArenaDeckCardName.Identity(name),out var n)?Money(n)+" / card":"Unpriced";
        public string Summary=>Required==0?"No paper cards to value":Priced==0?$"No cached market prices · 0/{Required} copies priced. Refresh MTGJSON in Data & Sync.":$"{(Priced==Required?"Deck replacement value":"Priced deck subtotal")}: {Money(Total)}\nOwned subtotal: {Money(OwnedValue)} · {PricedOwned}/{Owned} priced\nMissing purchase subtotal: {Money(MissingValue)} · {PricedMissing}/{Required-Owned} priced\nCoverage: {Priced}/{Required} copies · lowest cached nonfoil quotes";
    }
    public static Result Calculate(string mainboard,string? commander,string? format,NativeBackupView ownership,string market,IReadOnlyDictionary<string,decimal> prices){
        var required=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        if(!IsArena(format)){
            foreach(var card in NativeDeckEditing.ParseMainboard(mainboard)){
                string key=ArenaDeckCardName.Identity(card.Name);required[key]=checked(required.GetValueOrDefault(key)+card.Quantity);
            }
            if(string.Equals(format?.Trim(),"Commander",StringComparison.OrdinalIgnoreCase)&&!string.IsNullOrWhiteSpace(commander)){
                string key=ArenaDeckCardName.Identity(commander);required[key]=checked(required.GetValueOrDefault(key)+1);
            }
        }
        var units=new Dictionary<string,decimal>(StringComparer.OrdinalIgnoreCase);
        int totalCopies=0,priced=0;long owned=0,pricedOwned=0,pricedMissing=0;decimal total=0,ownedValue=0,missingValue=0;
        foreach(var entry in required){
            int qty=entry.Value;long have=Math.Min(qty,NativeDeckOwnedPicker.CountOwned(ownership,NativeDeckOwnedPicker.Pool.Physical,entry.Key));
            totalCopies+=qty;owned+=have;
            if(!prices.TryGetValue(entry.Key,out var unit)||unit<=0)continue;
            units[entry.Key]=unit;priced+=qty;pricedOwned+=have;pricedMissing+=qty-have;total+=unit*qty;ownedValue+=unit*have;missingValue+=unit*(qty-have);
        }
        return new Result(market,totalCopies,priced,owned,pricedOwned,pricedMissing,total,ownedValue,missingValue,units);
    }
}
