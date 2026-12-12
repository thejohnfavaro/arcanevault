using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ArcaneVault.Next.Collection;

/// <summary>Independent market-price snapshot. Never updates the Scryfall catalog or ownership.</summary>
public static class NativeMarketFeed
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };
    private static readonly string[] Markets = ["tcgplayer","cardkingdom","cardmarket"];
    private static readonly string[] Finishes = ["normal","foil","etched"];
    private sealed record Quote(decimal Value,string Date);
    public sealed record HistoryRow(string Day,string Market,string Currency,decimal Total,int PricedRows,int TotalRows);
    private static readonly SemaphoreSlim Gate=new(1,1);
    private static readonly object CacheLock=new();
    private static DateTime CachedWrite;
    private static Dictionary<string,Dictionary<string,Dictionary<string,Quote>>>? CachedQuotes;
    public static string Folder => Path.Combine(NativeWorkspace.RootDirectory,"market-prices");
    public static bool Automatic => !File.Exists(Path.Combine(Folder,"automatic-disabled"));
    public static void SetAutomatic(bool enabled){Directory.CreateDirectory(Folder);string path=Path.Combine(Folder,"automatic-disabled");if(enabled)File.Delete(path);else File.WriteAllText(path,"disabled");}
    public static bool Due => !File.Exists(Path.Combine(Folder,"market-quotes.json")) || DateTime.UtcNow-File.GetLastWriteTimeUtc(Path.Combine(Folder,"market-quotes.json"))>=TimeSpan.FromHours(24);
    public static string Detail(string id){
        if(!Guid.TryParse(id,out _))return "Market prices unavailable for this printing";
        try{lock(CacheLock){string path=Path.Combine(Folder,"market-quotes.json");if(!File.Exists(path))return "Sync MTGJSON market prices to compare quotes";var stamp=File.GetLastWriteTimeUtc(path);
            if(CachedQuotes is null||CachedWrite!=stamp){using var doc=JsonDocument.Parse(File.ReadAllText(path));CachedQuotes=doc.RootElement.GetProperty("quotes").Deserialize<Dictionary<string,Dictionary<string,Dictionary<string,Quote>>>>();CachedWrite=stamp;}
            if(CachedQuotes is null||!CachedQuotes.TryGetValue(id.ToLowerInvariant(),out var printing))return "No cached market prices for this printing";
            return string.Join("\n",printing.SelectMany(m=>m.Value.Select(f=>$"{m.Key} · {f.Key}: {(m.Key=="cardmarket"?"EUR":"USD")} {f.Value.Value:N2} · {f.Value.Date}")));
        }}catch{return "Market quotes unavailable";}
    }
    public static IReadOnlyList<HistoryRow> History(string folder){try{return JsonSerializer.Deserialize<List<HistoryRow>>(File.ReadAllText(Path.Combine(folder,"history.json")))??new();}catch{return Array.Empty<HistoryRow>();}}
    private static void Save(string path,string json){var tmp=path+".tmp";File.WriteAllText(tmp,json);File.Move(tmp,path,true);}
    private static void RecordHistory(string folder,Dictionary<string,Dictionary<string,Dictionary<string,Quote>>> quotes){
        if(!File.Exists(NativeWorkspace.DefaultPath))return;
        using var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=NativeWorkspace.DefaultPath,Mode=SqliteOpenMode.ReadOnly,Pooling=false}.ToString());db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT print_id,finish,qty FROM physical_lines WHERE qty>0";using var reader=cmd.ExecuteReader();
        var totals=Markets.ToDictionary(x=>x,x=>0m);var counts=Markets.ToDictionary(x=>x,x=>0);int rows=0;
        while(reader.Read()){rows++;string id=reader.GetString(0).ToLowerInvariant(),finish=reader.GetString(1).ToLowerInvariant();if(finish=="nonfoil")finish="normal";if(!quotes.TryGetValue(id,out var printing))continue;foreach(var market in Markets)if(printing.TryGetValue(market,out var prices)&&prices.TryGetValue(finish,out var quote)){totals[market]+=quote.Value*reader.GetInt64(2);counts[market]++;}}
        string day=DateTime.UtcNow.ToString("yyyy-MM-dd");var fresh=Markets.Where(x=>counts[x]>0).Select(x=>new HistoryRow(day,x,x=="cardmarket"?"EUR":"USD",totals[x],counts[x],rows));Save(Path.Combine(folder,"history.json"),JsonSerializer.Serialize(fresh.Concat(History(folder).Where(x=>x.Day!=day)).Take(270)));
    }
    public static IReadOnlyDictionary<string,decimal> DeckPriceIndex(string catalogPath,string market)
    {
        if(!Markets.Contains(market))throw new ArgumentException("Unknown marketplace");
        Dictionary<string,Dictionary<string,Dictionary<string,Quote>>>? snapshot;
        lock(CacheLock){
            string path=Path.Combine(Folder,"market-quotes.json");
            if(!File.Exists(path))return new Dictionary<string,decimal>();
            var stamp=File.GetLastWriteTimeUtc(path);
            if(CachedQuotes is null||CachedWrite!=stamp){
                using var doc=JsonDocument.Parse(File.ReadAllText(path));
                CachedQuotes=doc.RootElement.GetProperty("quotes").Deserialize<Dictionary<string,Dictionary<string,Dictionary<string,Quote>>>>();
                CachedWrite=stamp;
            }
            snapshot=CachedQuotes;
        }
        var result=new Dictionary<string,decimal>(StringComparer.OrdinalIgnoreCase);
        if(snapshot is null||!File.Exists(catalogPath))return result;
        using var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=catalogPath,Mode=SqliteOpenMode.ReadOnly,Pooling=false}.ToString());
        db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT print_id,name,games FROM variants WHERE digital=0";
        using var reader=cmd.ExecuteReader();
        while(reader.Read()){
            if(reader.IsDBNull(2)||!reader.GetString(2).Split(',').Contains("paper",StringComparer.OrdinalIgnoreCase))continue;
            string id=reader.GetString(0).ToLowerInvariant(),name=reader.GetString(1);
            if(!snapshot.TryGetValue(id,out var printing)||!printing.TryGetValue(market,out var finishes)||!finishes.TryGetValue("normal",out var quote)||quote.Value<=0)continue;
            if(!result.TryGetValue(name,out var previous)||quote.Value<previous)result[name]=quote.Value;
        }
        return result;
    }
    private static async Task<JsonDocument> Download(string file)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,"https://mtgjson.com/api/v5/"+file+".json.gz");
        request.Headers.UserAgent.ParseAdd("ArcaneVault/0.9 market-feed");
        using var response=await Http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        await using var input=await response.Content.ReadAsStreamAsync();
        await using var gzip=new GZipStream(input,CompressionMode.Decompress);
        return await JsonDocument.ParseAsync(gzip);
    }
    private static bool Get(JsonElement item,string key,out JsonElement value)
    {
        value=default;return item.ValueKind==JsonValueKind.Object&&item.TryGetProperty(key,out value);
    }
    public static async Task<string> SyncAsync(string folder,string catalogPath)
    {
        if(!await Gate.WaitAsync(0))return "Market refresh already running.";
        try{
        Directory.CreateDirectory(folder);
        var watch=System.Diagnostics.Stopwatch.StartNew();
        return await Task.Run(async () =>
        {
            var wanted=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using(var db=new SqliteConnection(new SqliteConnectionStringBuilder {DataSource=catalogPath,Mode=SqliteOpenMode.ReadOnly,Pooling=false}.ToString()))
            {
                db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT print_id FROM variants WHERE digital=0";
                using var reader=cmd.ExecuteReader();while(reader.Read())if(!reader.IsDBNull(0))wanted.Add(reader.GetString(0).ToLowerInvariant());
            }
            if(wanted.Count==0)throw new InvalidDataException("Sync the local card catalog once before market pricing.");
            var mapPath=Path.Combine(folder,"identifiers.json");
            var map=File.Exists(mapPath)?JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(mapPath))??new():new Dictionary<string,string>();
            var missing=wanted.Where(id=>!map.ContainsKey(id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if(missing.Count>0)
            {
                using var ids=await Download("AllIdentifiers");
                foreach(var entry in ids.RootElement.GetProperty("data").EnumerateObject())
                {
                    if(!Get(entry.Value,"identifiers",out var identifiers)||!Get(identifiers,"scryfallId",out var raw)||raw.ValueKind!=JsonValueKind.String)continue;
                    string id=raw.GetString()!.ToLowerInvariant();
                    if(!missing.Contains(id))continue;
                    if(!map.TryAdd(id,entry.Name)&&map[id]!=entry.Name)map[id]="AMBIGUOUS";
                }
            }
            var inverse=map.Where(x=>wanted.Contains(x.Key)&&Guid.TryParse(x.Value,out _)).GroupBy(x=>x.Value).Where(x=>x.Count()==1).ToDictionary(x=>x.Key,x=>x.First().Key);
            var quotes=new Dictionary<string,Dictionary<string,Dictionary<string,Quote>>>();
            var counts=Markets.ToDictionary(x=>x,x=>0);
            using(var prices=await Download("AllPricesToday"))
            foreach(var entry in prices.RootElement.GetProperty("data").EnumerateObject())
            {
                if(!inverse.TryGetValue(entry.Name,out var id)||!Get(entry.Value,"paper",out var paper))continue;
                var printing=new Dictionary<string,Dictionary<string,Quote>>();
                foreach(var market in Markets)
                {
                    if(!Get(paper,market,out var source)||!Get(source,"currency",out var currency)||currency.ValueKind!=JsonValueKind.String||currency.GetString()!=(market=="cardmarket"?"EUR":"USD")||!Get(source,"retail",out var retail))continue;
                    var finishes=new Dictionary<string,Quote>();
                    foreach(var finish in Finishes)
                    {
                        if(!Get(retail,finish,out var days)||days.ValueKind!=JsonValueKind.Object)continue;
                        foreach(var day in days.EnumerateObject().OrderByDescending(x=>x.Name))
                        {
                            if(day.Value.ValueKind==JsonValueKind.Number&&day.Value.TryGetDecimal(out var amount)&&amount>0&&amount<10000000)
                            {finishes[finish]=new Quote(amount,day.Name);break;}
                        }
                    }
                    if(finishes.Count>0){printing[market]=finishes;counts[market]++;}
                }
                if(printing.Count>0)quotes[id]=printing;
            }
            if(quotes.Count==0)throw new InvalidDataException("No matching market quotes; previous snapshot preserved.");
            Save(mapPath,JsonSerializer.Serialize(map));
            Save(Path.Combine(folder,"market-quotes.json"),JsonSerializer.Serialize(new {updatedAt=DateTimeOffset.UtcNow,quotes}));
            string warning="";try{RecordHistory(folder,quotes);}catch(Exception ex){warning=" • Valuation history unavailable: "+ex.Message;}
            return $"Market snapshot saved: {quotes.Count:N0} matched printings in {watch.Elapsed.TotalSeconds:N1}s. "+string.Join(" • ",counts.Select(x=>$"{x.Key}: {x.Value:N0}"))+warning;
        });
        }finally{Gate.Release();}
    }
}
