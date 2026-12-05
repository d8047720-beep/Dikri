using System.IO;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ListAgent;

public static class ArtifactNames
{
    public static string Argument(JsonObject arguments,params string[] names)
    {
        foreach(var name in names)
            foreach(var pair in arguments)
                if(pair.Key.Equals(name,StringComparison.OrdinalIgnoreCase)&&pair.Value is JsonValue value&&value.TryGetValue<string>(out var text)&&!string.IsNullOrWhiteSpace(text))return text;
        return "";
    }
    // This produces a label for an in-memory generated attachment, never a
    // filesystem destination. Builders still validate the final basename.
    public static string Generated(string supplied,string title,string extension)
    {
        if(extension is not (".pptx" or ".docx" or ".pdf" or ".xlsx"))throw new ArgumentException("Unsupported generated format.");
        string fallback=extension switch{".pptx"=>"Презентация",".xlsx"=>"Таблица",_=>"Документ"};
        string Clean(string text){
            var leaf=text.Trim().Trim('"','\'','`','«','»').Replace('\\','/').TrimEnd('/').Split('/').LastOrDefault()??"";
            if(Regex.IsMatch(leaf,@"^\.(?:pptx?|docx?|xlsx?|pdf|txt|md|html)$",RegexOptions.IgnoreCase))return "";
            leaf=new string(leaf.Select(c=>char.IsControl(c)||Path.GetInvalidFileNameChars().Contains(c)?' ':c).ToArray());
            leaf=Regex.Replace(leaf,@"\s+"," ").Trim(' ','.');
            while(Regex.IsMatch(leaf,@"\.(?:pptx?|docx?|xlsx?|pdf|txt|md|html)$",RegexOptions.IgnoreCase))leaf=Path.GetFileNameWithoutExtension(leaf).Trim(' ','.');
            return leaf;
        }
        var stem=Clean(supplied);if(stem.Length==0)stem=Clean(title);if(stem.Length==0)stem=fallback;
        if(FileService.Protected(stem)||Regex.IsMatch(stem,@"^(con|prn|aux|nul|com[1-9¹²³]|lpt[1-9¹²³])(\.|$)",RegexOptions.IgnoreCase))stem=fallback+" "+stem;
        int max=120-extension.Length;if(stem.Length>max){stem=stem[..max];if(char.IsHighSurrogate(stem[^1]))stem=stem[..^1];}
        var name=stem.TrimEnd(' ','.')+extension;ArtifactFiles.ValidateName(name);return name;
    }
}
