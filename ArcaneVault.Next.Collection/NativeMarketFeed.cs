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
        Directory.CreateDirectory(folder);
        return await Task.Run(async () =>
        {
            var wanted=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using(var db=new SqliteConnection(new SqliteConnectionStringBuilder {DataSource=catalogPath,Mode=SqliteOpenMode.ReadOnly,Pooling=false}.ToString()))
            {
                db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT print_id FROM variants WHERE digital=0";
                using var reader=cmd.ExecuteReader();while(reader.Read())if(!reader.IsDBNull(0))wanted.Add(reader.GetString(0));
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
                    string id=raw.GetString()!;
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
            static void Save(string path,string json){var tmp=path+".tmp";File.WriteAllText(tmp,json);File.Move(tmp,path,true);}
            Save(mapPath,JsonSerializer.Serialize(map));
            Save(Path.Combine(folder,"market-quotes.json"),JsonSerializer.Serialize(new {updatedAt=DateTimeOffset.UtcNow,quotes}));
            return $"Market snapshot saved: {quotes.Count:N0} matched printings. "+string.Join(" • ",counts.Select(x=>$"{x.Key}: {x.Value:N0}"));
        });
    }
}
