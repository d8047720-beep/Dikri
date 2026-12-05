using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using Microsoft.VisualBasic.FileIO;

namespace ListAgent;

public sealed record FileView(string Path, string Text, string Hash, string Encoding, string Eol, bool Truncated);
public sealed record Entry(string Path, string Name, bool Directory);
public sealed record Delta(string Path, byte[]? Before, byte[]? After);
public sealed record Revision(Guid Id, Delta[] Files, string[]? Directories = null);
public sealed class FileService
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct FindData
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created,Accessed,Written;
        public uint SizeHigh,SizeLow,Tag,Reserved;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=14)] public string ShortName;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr FindFirstFileW(string path,out FindData data);
    [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr handle);
    public static bool IsRedirect(string path)
    {
        if(!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))return false;
        if(!OperatingSystem.IsWindows())return true;
        var handle=FindFirstFileW(Path.TrimEndingDirectorySeparator(path),out var data);
        if(handle==new IntPtr(-1))return true;
        try { return (data.Tag & 0xFFFF0FFFu)!=0x9000001Au; }
        finally { FindClose(handle); }
    }
    const int Limit = 1024 * 1024;
    public string Root { get; }
    readonly string state;
    static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
        { "List.GigaAgent",".git",".ssh",".aws",".codex",".gnupg",".azure",".kube","node_modules","dist","build","bin","obj",".venv","__pycache__" };
    public FileService(string root, string storage)
    {
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (Root.StartsWith(@"\\") || !Directory.Exists(Root)) throw new IOException("Нужна локальная папка проекта.");
        for (var dir = new DirectoryInfo(Root); dir != null; dir = dir.Parent)
            if (Protected(dir.Name) || IsRedirect(dir.FullName)) throw new IOException("Защищённая папка или ссылка.");
        state = Path.Combine(storage,"projects",Hash(Encoding.UTF8.GetBytes(Root.ToUpperInvariant())));
    }
    internal static bool Protected(string n) => Excluded.Contains(n) || Regex.IsMatch(n,
        @"^(\.env($|\.)|id_(rsa|ed25519|ecdsa)|credentials($|\.)|secrets?($|\.)|\.npmrc$|\.netrc$|\.git-credentials$|\.pypirc$)|\.(key|pem|pfx|p12|dpapi|kdbx)$", RegexOptions.IgnoreCase);
    public string Resolve(string relative)
    {
        if (relative == "." || relative == "") relative = "";
        if (Path.IsPathRooted(relative))
        {
            string absolute=Path.GetFullPath(relative);
            if(!absolute.Equals(Root,StringComparison.OrdinalIgnoreCase) &&
                !absolute.StartsWith(Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new IOException("Путь находится вне рабочей папки.");
            relative=Path.GetRelativePath(Root,absolute);
            if(relative==".")relative="";
        }
        if(relative.Contains(':'))throw new IOException("Недопустимый путь.");
        var path = Root;
        foreach (var n in relative.Replace('\\','/').Split('/',StringSplitOptions.RemoveEmptyEntries))
        {
            if (n is "." or ".." || n.EndsWith('.') || n.EndsWith(' ') || n.Contains('~') || Protected(n) ||
                n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                Regex.IsMatch(n,@"^(con|prn|aux|nul|com[1-9¹²³]|lpt[1-9¹²³])(\.|$)",RegexOptions.IgnoreCase))
                throw new IOException("Путь недоступен: " + n);
            path = Path.Combine(path,n);
            try { if (IsRedirect(path)) throw new IOException("Переход по ссылке запрещён."); }
            catch (FileNotFoundException) { } catch (DirectoryNotFoundException) { }
        }
        if (IsRedirect(Root)) throw new IOException("Корень изменился.");
        return path;
    }
    public string Relative(string path) => Path.GetRelativePath(Root,path).Replace('\\','/');
    public Entry[] List(string relative)
    {
        var path = Resolve(relative);
        return new DirectoryInfo(path).EnumerateFileSystemInfos().Where(f => !Protected(f.Name) && !IsRedirect(f.FullName))
            .Take(3000).Select(f=>new Entry(Relative(f.FullName),f.Name,f is DirectoryInfo)).OrderByDescending(f=>f.Directory)
            .ThenBy(f=>f.Name,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    static (Encoding encoding, int skip) Codec(byte[] b)
    {
        Encoding[] known = [new UTF8Encoding(true,true),new UnicodeEncoding(false,true,true),new UnicodeEncoding(true,true,true)];
        foreach (var enc in known) if (b.AsSpan().StartsWith(enc.GetPreamble())) return (enc,enc.GetPreamble().Length);
        return (new UTF8Encoding(false,true),0);
    }
    byte[]? Bytes(string path,int limit=Limit)
    {
        var file = Resolve(path);
        if (!File.Exists(file)) return null;
        using var s = File.OpenRead(file);
        if (s.Length > limit) throw new IOException("Файл больше допустимого размера.");
        var bytes = new byte[s.Length]; s.ReadExactly(bytes); return bytes;
    }
    public byte[] ReadBytes(string path)=>Bytes(path)??throw new IOException("Файл не найден.");
    public byte[] ReadArtifactBytes(string path)=>Bytes(path,8*1024*1024)??throw new IOException("Файл не найден.");
    public Delta PrepareNewBinary(string path,byte[] content){
        if(File.Exists(Resolve(path)))throw new IOException("Файл уже существует. Выбери новое имя; существующий файл сохранён.");
        if(content.Length is 0 or >8*1024*1024)throw new IOException("Размер вложения должен быть от 1 байта до 8 МиБ.");
        return new(path,null,content);
    }
    public FileView Read(string path)
    {
        using var s = File.OpenRead(Resolve(path));
        bool large = s.Length > Limit;
        var b = new byte[Math.Min(s.Length,Limit)]; s.ReadExactly(b);
        var (enc,skip) = Codec(b);
        var decoder = enc.GetDecoder();
        var chars = new char[enc.GetMaxCharCount(b.Length)];
        var count = decoder.GetChars(b,skip,b.Length-skip,chars,0,!large);
        var text = new string(chars,0,count);
        if (text.Contains('\0')) throw new IOException("Двоичный файл.");
        return new(path,text,large ? "" : Hash(b),enc.WebName,text.Contains("\r\n")?"CRLF":"LF",large);
    }
    public Delta Prepare(string path,string content,string? expected)
    {
        var before = Bytes(path);
        if ((before == null ? null : Hash(before)) != expected) throw new IOException("Файл изменился. Прочитай свежую версию.");
        var (enc,skip) = Codec(before ?? []);
        if (before != null)
        {
            string original = enc.GetString(before,skip,before.Length-skip);
            if (original.Contains('\0')) throw new IOException("Двоичный файл.");
            if (original.Contains('\n')) content = content.ReplaceLineEndings(original.Contains("\r\n")?"\r\n":"\n");
        }
        byte[] after = [..enc.GetPreamble(), ..enc.GetBytes(content)];
        if (after.Length > Limit) throw new IOException("Слишком большой файл.");
        return new(path,before,after);
    }
    static void Atomic(string path,byte[] content)
    {
        var tmp = Path.Combine(Path.GetDirectoryName(path)!, ".list-"+Guid.NewGuid().ToString("N")+".tmp");
        try { File.WriteAllBytes(tmp,content); File.Move(tmp,path,true); } finally { if(File.Exists(tmp))File.Delete(tmp); }
    }
    void Put(string p,byte[]? b)
    {
        var path = Resolve(p);
        if (b == null) FileSystem.DeleteFile(path,UIOption.OnlyErrorDialogs,RecycleOption.SendToRecycleBin);
        else Atomic(path,b);
    }
    static bool Same(byte[]? a,byte[]? b) => a==null ? b==null : b!=null && a.AsSpan().SequenceEqual(b);
    string Journal(Guid turn) => Path.Combine(state,turn.ToString("N")+".json");
    List<Revision> History(Guid turn) => File.Exists(Journal(turn)) ? JsonSerializer.Deserialize<List<Revision>>(File.ReadAllBytes(Journal(turn)))! : [];
    public Delta[] Changes(IEnumerable<Guid> turns)
    {
        var changes=new Dictionary<string,Delta>(StringComparer.OrdinalIgnoreCase);
        foreach(var turn in turns)
            foreach(var delta in History(turn).SelectMany(revision=>revision.Files))
            {
                Resolve(delta.Path);
                changes[delta.Path]=changes.TryGetValue(delta.Path,out var previous)
                    ? previous with { After=delta.After } : delta;
            }
        return changes.Values.Where(delta=>!Same(delta.Before,delta.After)).ToArray();
    }
    public static string DisplayText(byte[]? bytes)
    {
        if(bytes==null)return "";
        if(bytes.AsSpan().StartsWith(new byte[]{0xFF,0xFE}))return Encoding.Unicode.GetString(bytes,2,bytes.Length-2);
        if(bytes.AsSpan().StartsWith(new byte[]{0xFE,0xFF}))return Encoding.BigEndianUnicode.GetString(bytes,2,bytes.Length-2);
        string text;try{text=new UTF8Encoding(false,true).GetString(bytes);}catch(DecoderFallbackException){return "[Двоичный файл: "+bytes.Length+" байт]";}
        if(text.Contains('\0'))return "[Двоичный файл: "+bytes.Length+" байт]";
        return text.TrimStart('\uFEFF');
    }
    void Save(Guid turn,List<Revision> log) { Directory.CreateDirectory(state); Atomic(Journal(turn),JsonSerializer.SerializeToUtf8Bytes(log)); }
    public void Apply(Guid turn, params Delta[] files)
    {
        foreach(var f in files) if (!Same(Bytes(f.Path,8*1024*1024),f.Before)) throw new IOException("Конфликт версий: "+f.Path);
        var log=History(turn); log.Add(new(Guid.NewGuid(),files)); Save(turn,log);
        var done=new List<Delta>();
        try { foreach(var f in files) { Put(f.Path,f.After); done.Add(f); } }
        catch { foreach(var f in done.AsEnumerable().Reverse()) Put(f.Path,f.Before); log.RemoveAt(log.Count-1); Save(turn,log); throw; }
    }
    public Delta Remove(string p) => new(p,Bytes(p)??throw new IOException("Файл не найден."),null);
    public string[] CreateDirectory(Guid turn,string relative)
    {
        var target=Resolve(relative);
        if(target==Root)throw new IOException("Укажи имя новой папки.");
        var missing=new List<string>();
        for(var dir=target;!Directory.Exists(dir);dir=Path.GetDirectoryName(dir)!)
        {
            if(File.Exists(dir))throw new IOException("На этом пути уже есть файл.");
            missing.Add(Relative(dir));
        }
        missing.Reverse();
        if(missing.Count==0)return [];
        var log=History(turn);log.Add(new(Guid.NewGuid(),[],missing.ToArray()));Save(turn,log);
        var done=new List<string>();
        try{foreach(var p in missing){Directory.CreateDirectory(Resolve(p));done.Add(p);}}
        catch{foreach(var p in done.AsEnumerable().Reverse())if(!Directory.EnumerateFileSystemEntries(Resolve(p)).Any())Directory.Delete(Resolve(p));
            log.RemoveAt(log.Count-1);Save(turn,log);throw;}
        return missing.ToArray();
    }
    public void Undo(Guid turn,bool one=false)
    {
        var log=History(turn); if(log.Count==0) throw new IOException("Нет правок для отката.");
        var pending=log.AsEnumerable().Reverse().Take(one?1:log.Count).ToList();
        var simulated=new Dictionary<string,byte[]?>(StringComparer.OrdinalIgnoreCase);
        foreach(var step in pending) foreach(var f in step.Files.Reverse())
        {
            if(!simulated.TryGetValue(f.Path,out var current)) current=Bytes(f.Path,8*1024*1024);
            if(!Same(current,f.After)) throw new IOException("После правки файл изменился: "+f.Path);
            simulated[f.Path]=f.Before;
        }
        var directories=pending.SelectMany(s=>s.Directories??[]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var d in directories)
            if(Directory.Exists(Resolve(d)))foreach(var entry in Directory.EnumerateFileSystemEntries(Resolve(d))){
                var p=Relative(entry);Resolve(p);
                bool removable=Directory.Exists(entry)?directories.Contains(p):simulated.TryGetValue(p,out var after)&&after==null;
                if(!removable)throw new IOException("В папке появились новые данные: "+d);
            }
        foreach(var step in pending) {
            foreach(var f in step.Files.Reverse()) Put(f.Path,f.Before);
            foreach(var d in (step.Directories??[]).Reverse())if(Directory.Exists(Resolve(d)))Directory.Delete(Resolve(d));
            log.RemoveAt(log.Count-1); Save(turn,log);
        }
    }
    public string StatePath { get { Directory.CreateDirectory(state); return Path.Combine(state,"ide.json"); } }
    public object[] Search(string query,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(query)) return [];
        var hits=new List<object>(); int scanned=0;
        var todo=new Stack<(string dir,List<(Regex rx,bool ignore)> rules)>(); todo.Push(("",[]));
        while(todo.Count>0 && scanned<6000 && hits.Count<80)
        {
            ct.ThrowIfCancellationRequested();
            var (dir,inherited)=todo.Pop(); var rules=new List<(Regex rx,bool ignore)>(inherited);
            try {
                var ignorePath=Resolve(Path.Combine(dir,".gitignore"));
                if(File.Exists(ignorePath) && new FileInfo(ignorePath).Length<100000)
                    foreach(var raw in File.ReadLines(ignorePath).Take(1000)) {
                        var pat=raw.Trim(); if(pat.Length==0 || pat.StartsWith('#'))continue;
                        bool skip=!pat.StartsWith('!'); if(!skip)pat=pat[1..];
                        string prefix=Regex.Escape(dir.Length==0?"":dir+"/");
                        bool anchored=pat.TrimEnd('/').Contains('/');
                        var glob=Regex.Escape(pat.Trim('/')).Replace(@"\*\*/","(?:.*/)?").Replace(@"\*\*",".*").Replace(@"\*","[^/]*").Replace(@"\?","[^/]");
                        rules.Add((new Regex("^"+prefix+(anchored?"":"(?:.*/)?")+glob+"(?:/.*)?$",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(50)),skip));
                    }
                foreach(var e in List(dir)){
                    ct.ThrowIfCancellationRequested();
                    if(rules.LastOrDefault(r=>r.rx.IsMatch(e.Path)).ignore)continue;
                    if(e.Directory){todo.Push((e.Path,rules));continue;}
                    if(++scanned>6000 || hits.Count>=80)break;
                    if(e.Path.Contains(query,StringComparison.OrdinalIgnoreCase))hits.Add(new {path=e.Path,line=1,text=e.Name});
                    try {
                        if(new FileInfo(Resolve(e.Path)).Length>Limit)continue;
                        var lines=Read(e.Path).Text.Split('\n');
                        for(int i=0;i<lines.Length && hits.Count<80;i++)if(lines[i].Contains(query,StringComparison.OrdinalIgnoreCase))
                            hits.Add(new {path=e.Path,line=i+1,text=lines[i][..Math.Min(260,lines[i].Length)]});
                    } catch(Exception ex) when(ex is IOException or DecoderFallbackException or UnauthorizedAccessException){}
                }
            } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        }
        return hits.ToArray();
    }
}

