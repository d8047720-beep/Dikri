using System.IO;
using System.Text.RegularExpressions;

namespace ListAgent;

public sealed record SessionModes(string Active="chat",string ChatModel="",string CodeModel="",Guid? ChatId=null,Guid? CodeId=null)
{
    public static bool IsValid(string value)=>value is "chat" or "code";
    public void Validate() {
        if(!IsValid(Active)||ChatModel==null||CodeModel==null||new[]{ChatModel,CodeModel}.Any(s=>s.Length>500||s.Any(char.IsControl)))
            throw new IOException("Не удалось прочитать режим и выбранные модели.");
    }
    public Guid? IdFor(string mode)=>mode=="code"?CodeId:ChatId;
    public SessionModes WithChat(string mode,Guid? id)=>mode=="code"?this with{CodeId=id}:this with{ChatId=id};
    public string ModelFor(string mode)=>mode=="code"?CodeModel:ChatModel;
    public SessionModes WithModel(string mode,string model)=>mode=="code"?this with{CodeModel=model}:this with{ChatModel=model};
    // Recommendations use only the provider's actual catalog, never invented model IDs.
    public static string Recommend(IEnumerable<string> catalog,string mode,string fallback)
    {
        double Score(string id) {
            var name=id.ToLowerInvariant();
            if(name.StartsWith("local::")) {
                var match=Regex.Match(name,@"(\d+(?:\.\d+)?)b");
                var size=match.Success&&double.TryParse(match.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture,out var parsed)?parsed:7;
                return mode=="chat"?600-Math.Min(100,size)*20:600+Math.Min(40,size)*4;
            }
            var version=Regex.Match(name,@"gigachat-(\d+)");var generation=version.Success?int.Parse(version.Groups[1].Value):0;
            if(mode=="chat")return (name.Contains("lightning")?950:name.Contains("lite")?850:name.Contains("ultra")?300:name.Contains("pro")||name.Contains("max")?400:700)+generation;
            return (name.Contains("ultra")?1000:name.Contains("pro")?900:name.Contains("max")?850:name.Contains("lightning")?400:500)+generation;
        }
        return catalog.OrderByDescending(Score).ThenBy(id=>id,StringComparer.Ordinal).FirstOrDefault()??fallback;
    }
}
