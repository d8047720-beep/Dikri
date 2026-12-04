using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ListAgent;

public sealed record UsageDay(string Day,string Model,long Requests=0,long Reported=0,long InputTokens=0,
    long OutputTokens=0,long CachedTokens=0,long BilledTokens=0);
public sealed record UsageSnapshot(DateTimeOffset? Since,UsageDay[] Days,string? Warning);

public sealed class UsageTracker
{
    readonly Store store;
    readonly object gate=new();
    readonly Dictionary<(string Day,string Model),UsageDay> days=[];
    DateTimeOffset? since;
    string? warning;
    bool unreadable;
    public UsageTracker(Store store)
    {
        this.store=store;
        var path=Path.Combine(store.Folder,"usage.json");
        if(!File.Exists(path))return;
        try {
            if(new FileInfo(path).Length>4*1024*1024)throw new IOException();
            var saved=JsonSerializer.Deserialize<UsageSnapshot>(File.ReadAllBytes(path))??throw new JsonException();
            if(saved.Days==null||saved.Days.Length>6000)throw new JsonException();
            foreach(var day in saved.Days) {
                if(day==null||!DateOnly.TryParseExact(day.Day,"yyyy-MM-dd",out _)||string.IsNullOrWhiteSpace(day.Model)||day.Model.Length>160||
                    day.Requests<0||day.Reported<0||day.Reported>day.Requests||day.InputTokens<0||day.OutputTokens<0||day.CachedTokens<0||day.BilledTokens<0)
                    throw new JsonException();
                days.Add((day.Day,day.Model),day);
            }
            since=saved.Since;
        }catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException or ArgumentException) {
            days.Clear();unreadable=true;warning="Статистика не прочитана. Исходный файл сохранён без изменений.";
        }
    }
    public UsageSnapshot Snapshot(){lock(gate)return new(since,days.Values.OrderBy(x=>x.Day).ThenBy(x=>x.Model).ToArray(),warning);}
    static long? Count(JsonObject? usage,string name)=>usage?[name] is JsonValue value&&value.TryGetValue<long>(out var n)&&n>=0&&n<=1_000_000_000_000?n:null;
    public void Record(string model,JsonObject? usage)
    {
        lock(gate) {
            if(unreadable)return;
            var now=DateTimeOffset.Now;
            var key=(now.ToString("yyyy-MM-dd"),model.Length<=160?model:model[..160]);
            var old=days.GetValueOrDefault(key)??new UsageDay(key.Item1,key.Item2);
            var billed=Count(usage,"total_tokens");
            try {
                checked {
                    days[key]=old with {Requests=old.Requests+1,Reported=old.Reported+(billed.HasValue?1:0),
                        InputTokens=old.InputTokens+(Count(usage,"prompt_tokens")??0),
                        OutputTokens=old.OutputTokens+(Count(usage,"completion_tokens")??0),
                        CachedTokens=old.CachedTokens+(Count(usage,"precached_prompt_tokens")??0),
                        BilledTokens=old.BilledTokens+(billed??0)};
                }
                since??=now;
                // Daily aggregates contain no prompts, replies, credentials or file paths.
                if(days.Count>6000)days.Remove(days.Keys.OrderBy(x=>x.Day).First());
                store.SaveUsage(JsonSerializer.SerializeToUtf8Bytes(Snapshot()));
                warning=null;
            }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or OverflowException) {
                warning="Не удалось сохранить статистику. Данные этого сеанса доступны до закрытия приложения.";
            }
        }
    }
}
