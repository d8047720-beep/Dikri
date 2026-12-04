using System.IO;
using System.Runtime.InteropServices;

namespace ListAgent;

public sealed class WindowsFolders
{
    readonly string root;
    readonly IReadOnlyDictionary<string,string> known;
    public WindowsFolders(string root,IReadOnlyDictionary<string,string>? folders=null)
    {
        this.root=root;
        known=folders??SystemLocations();
    }

    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr token,out IntPtr path);
    public static IReadOnlyDictionary<string,string> SystemLocations()
    {
        string downloads="";
        var id=new Guid("374DE290-123F-4565-9164-39C4925E467B");
        if(SHGetKnownFolderPath(ref id,0,IntPtr.Zero,out var pointer)==0){
            try{downloads=Marshal.PtrToStringUni(pointer)??"";}
            finally{Marshal.FreeCoTaskMem(pointer);}
        }
        return new Dictionary<string,string>{
            ["desktop"]=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            ["documents"]=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            ["downloads"]=downloads
        };
    }
    public object Locations() => known.Select(pair=>new {location=pair.Key,path=pair.Value}).ToArray();
    static string Alias(string name)=>name.Trim().ToLowerInvariant() switch{
        "рабочий стол" or "на рабочем столе" or "desktop"=>"desktop",
        "документы" or "documents"=>"documents",
        "загрузки" or "downloads"=>"downloads",
        _=>name.Trim().ToLowerInvariant()
    };
    public string Resolve(string path)
    {
        if(string.IsNullOrWhiteSpace(path)||path==".")return root;
        if(Path.IsPathRooted(path))return Path.GetFullPath(path);
        var parts=path.Replace('\\','/').Split('/',2);
        if(known.TryGetValue(Alias(parts[0]),out var directory)){
            if(string.IsNullOrEmpty(directory))throw new IOException("Системная папка недоступна.");
            var service=new FileService(directory,Path.GetTempPath());
            return service.Resolve(parts.Length==1?"":parts[1]);
        }
        return new FileService(root,Path.GetTempPath()).Resolve(path);
    }
    public object[] Find(string name,string location)
    {
        if(string.IsNullOrWhiteSpace(name)||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
            throw new IOException("Укажи название папки без пути.");
        IEnumerable<string> bases=string.IsNullOrWhiteSpace(location)
            ? new[]{root}.Concat(known.Values) : new[]{Resolve(location)};
        var results=new List<object>();
        foreach(var directory in bases.Where(p=>!string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase)){
            if(!Directory.Exists(directory))continue;
            try{
                var service=new FileService(directory,Path.GetTempPath());
                foreach(var entry in service.List("").Where(e=>e.Directory&&e.Name.Equals(name,StringComparison.OrdinalIgnoreCase)))
                    results.Add(new {path=service.Resolve(entry.Path),name=entry.Name,location=directory});
            }catch(UnauthorizedAccessException){}catch(IOException){}
        }
        return results.ToArray();
    }
}

