using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ListAgent;

public sealed record InstalledApplication(string Id,string Name,string Target,string Kind,string Source,string Executable="");
public sealed record ApplicationMatches(InstalledApplication[] Matches,bool Truncated,string? PreferredId=null);
public sealed record ApplicationLaunchResult(string Name,bool Requested,bool WindowVerified,string Message);
public interface IApplicationLauncher
{
    Task<ApplicationMatches> Find(string query,CancellationToken ct);
    Task<InstalledApplication> Resolve(string id,CancellationToken ct);
    Task<ApplicationLaunchResult> Launch(InstalledApplication application,CancellationToken ct);
}

public sealed class WindowsApplications : IApplicationLauncher
{
    readonly SemaphoreSlim gate=new(1,1);
    InstalledApplication[] catalog=[];
    readonly Dictionary<string,InstalledApplication> explicitFiles=new(StringComparer.Ordinal);
    DateTime refreshed=DateTime.MinValue;
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr handle,int command);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr handle);

    public async Task<ApplicationMatches> Find(string query,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        query=query.Trim().Trim('"');
        if(query.Length>240||query.Any(char.IsControl))throw new IOException("Укажи название программы или полный путь к её EXE-файлу.");
        if(Path.IsPathFullyQualified(query)){
            if(!LocalExecutable(query))throw new IOException("Нужен существующий локальный EXE-файл, без аргументов команды.");
            var app=Entry(Path.GetFileNameWithoutExtension(query),Path.GetFullPath(query),"exe","Указанный файл",Path.GetFullPath(query));
            lock(explicitFiles)explicitFiles[app.Id]=app;
            return new([app],false);
        }
        return Match(await Catalog(ct),query);
    }
    public async Task<InstalledApplication> Resolve(string id,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock(explicitFiles)if(explicitFiles.TryGetValue(id,out var app))return app;
        return (await Catalog(ct)).FirstOrDefault(app=>app.Id==id)??throw new IOException("Программа не найдена в каталоге. Сначала выполни find_applications.");
    }
    public async Task<ApplicationLaunchResult> Launch(InstalledApplication application,CancellationToken ct)
    {
        var known=await Resolve(application.Id,ct);
        if(known!=application)throw new IOException("Запись программы изменилась. Выполни поиск ещё раз.");
        ct.ThrowIfCancellationRequested();
        ProcessStartInfo start;
        if(known.Kind=="shell"){
            start=new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){UseShellExecute=true};
            start.ArgumentList.Add("shell:AppsFolder\\"+known.Target);
        }else{
            if(!File.Exists(known.Target)||!Path.IsPathFullyQualified(known.Target))throw new IOException("Файл программы больше не существует. Обнови поиск.");
            start=new(known.Target){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(known.Executable.Length>0?known.Executable:known.Target)!};
        }
        using var process=Process.Start(start);
        // A successful ShellExecute is only a launch request. Confirm an actual
        // visible window separately; never use Explorer's window as evidence.
        for(int i=0;i<12&&!ct.IsCancellationRequested;i++){
            if(known.Kind!="shell"&&Visible(process))return Receipt(known,true);
            if(known.Executable.Length>0){
                try{
                foreach(var existing in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(known.Executable)))
                    using(existing)try{
                        if(string.Equals(existing.MainModule?.FileName,known.Executable,StringComparison.OrdinalIgnoreCase)&&Visible(existing))return Receipt(known,true);
                    }catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException){}
                }catch(System.ComponentModel.Win32Exception){}
            }
            await Task.Delay(150);
        }
        return Receipt(known,false);
    }
    static ApplicationLaunchResult Receipt(InstalledApplication app,bool visible)=>new(app.Name,true,visible,
        visible?"Открыто окно «"+app.Name+"».":"Windows приняла запрос запуска «"+app.Name+"». Появление окна пока не подтверждено.");
    static bool Visible(Process? process)
    {
        if(process==null)return false;
        try{
            process.Refresh();var window=process.MainWindowHandle;
            if(window==IntPtr.Zero||!IsWindowVisible(window))return false;
            ShowWindow(window,9);SetForegroundWindow(window);return true;
        }catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException){return false;}
    }
    async Task<InstalledApplication[]> Catalog(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try{
            if(DateTime.UtcNow-refreshed<TimeSpan.FromMinutes(1))return catalog;
            var completion=new TaskCompletionSource<InstalledApplication[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread=new Thread(()=>{
                try{completion.TrySetResult(Discover(ct));}catch(Exception ex){completion.TrySetException(ex);}
            }){IsBackground=true,Name="Dikri application catalog"};
            thread.SetApartmentState(ApartmentState.STA);thread.Start();
            catalog=await completion.Task.WaitAsync(ct);refreshed=DateTime.UtcNow;return catalog;
        }finally{gate.Release();}
    }
    static InstalledApplication[] Discover(CancellationToken ct)
    {
        var apps=new List<InstalledApplication>();var identities=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(InstalledApplication app,string identity){if(apps.Count<3000&&app.Name.Length is >0 and <=200&&!app.Name.Any(char.IsControl)&&identities.Add(identity))apps.Add(app);}
        dynamic? shell=null,links=null,folder=null,items=null;
        try{
            links=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            var roots=new[]{Environment.SpecialFolder.StartMenu,Environment.SpecialFolder.CommonStartMenu,Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.CommonDesktopDirectory};
            foreach(var special in roots){
                string root=Environment.GetFolderPath(special);if(!Directory.Exists(root))continue;
                string source=special switch{Environment.SpecialFolder.StartMenu=>"Меню «Пуск»",Environment.SpecialFolder.CommonStartMenu=>"Общее меню «Пуск»",Environment.SpecialFolder.DesktopDirectory=>"Рабочий стол",_=>"Общий рабочий стол"};
                var pending=new Queue<(string Path,int Depth)>();pending.Enqueue((root,0));int scanned=0;
                while(pending.TryDequeue(out var directory)&&scanned<8000){
                    ct.ThrowIfCancellationRequested();
                    try{
                        if(FileService.IsRedirect(directory.Path))continue;
                        foreach(var entry in new DirectoryInfo(directory.Path).EnumerateFileSystemInfos("*",new EnumerationOptions{IgnoreInaccessible=true,AttributesToSkip=0})){
                            ct.ThrowIfCancellationRequested();if(++scanned>8000)break;
                            if(FileService.IsRedirect(entry.FullName))continue;
                            if(entry is DirectoryInfo){if(directory.Depth<12)pending.Enqueue((entry.FullName,directory.Depth+1));continue;}
                            if(!entry.Extension.Equals(".lnk",StringComparison.OrdinalIgnoreCase)||Maintenance(entry.Name))continue;
                            dynamic? shortcut=null;
                            try{
                                shortcut=links!.CreateShortcut(entry.FullName);
                                string exe=Environment.ExpandEnvironmentVariables((string)shortcut.TargetPath),arguments=(string)shortcut.Arguments;
                                if(!LocalExecutable(exe)||Maintenance(Path.GetFileName(exe)))continue;
                                Add(Entry(Path.GetFileNameWithoutExtension(entry.Name),entry.FullName,"shortcut",source,exe),exe+"|"+arguments.Trim());
                            }catch(Exception ex) when(ex is COMException or IOException or UnauthorizedAccessException){}
                            finally{Release(shortcut);}
                        }
                    }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
                }
            }
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!);
            folder=shell!.NameSpace("shell:AppsFolder");
            if(folder!=null){
                items=folder.Items();int count=Math.Min((int)items.Count,3000);
                var shortcutNames=apps.Select(a=>Normalize(a.Name)).ToHashSet(StringComparer.Ordinal);
                for(int i=0;i<count;i++){
                    ct.ThrowIfCancellationRequested();dynamic? item=null;
                    try{
                        item=items.Item(i);string name=(string)item.Name;
                        string id=Convert.ToString(item.ExtendedProperty("System.AppUserModel.ID"))??"";
                        if(id.Length==0||id.Length>512||id.Any(char.IsControl)||Maintenance(name)||shortcutNames.Contains(Normalize(name)))continue;
                        Add(Entry(name,id,"shell","Каталог приложений Windows"),"shell|"+id);
                    }catch(COMException){}finally{Release(item);}
                }
            }
        }catch(COMException){}finally{Release(items);Release(folder);Release(shell);Release(links);}
        foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32}){
            ct.ThrowIfCancellationRequested();
            try{
                using var registry=RegistryKey.OpenBaseKey(hive,view);
                using var paths=registry.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths");
                if(paths==null)continue;
                foreach(var name in paths.GetSubKeyNames().Take(3000)){
                    ct.ThrowIfCancellationRequested();using var key=paths.OpenSubKey(name);
                    var target=Environment.ExpandEnvironmentVariables((key?.GetValue("") as string??"").Trim().Trim('"'));
                    if(!LocalExecutable(target)||Maintenance(name))continue;
                    Add(Entry(Path.GetFileNameWithoutExtension(name),target,"exe","Реестр приложений Windows",target),target+"|");
                }
            }catch(Exception ex) when(ex is UnauthorizedAccessException or System.Security.SecurityException or IOException){}
        }
        return apps.OrderBy(a=>a.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    static void Release(object? value){if(value!=null&&Marshal.IsComObject(value))Marshal.FinalReleaseComObject(value);}
    static bool Maintenance(string name)=>Regex.IsMatch(name,@"(?:unins(?:tall)?|uninstall|удалени[ея]|деинсталл|setup|installer)",RegexOptions.IgnoreCase);
    static bool LocalExecutable(string path)=>Path.IsPathFullyQualified(path)&&!path.StartsWith(@"\\")&&path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&File.Exists(path);
    static InstalledApplication Entry(string name,string target,string kind,string source,string exe="")=>new(
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(kind+"|"+target.ToUpperInvariant())))[..24],name,target,kind,source,exe);

    public static ApplicationMatches Match(IEnumerable<InstalledApplication> applications,string query)
    {
        var q=Normalize(query);if(q.Length>240)throw new IOException("Слишком длинное название программы.");
        var aliases=new Dictionary<string,string>(StringComparer.Ordinal){["тг"]="telegram",["tg"]="telegram",["телега"]="telegram",["телеграм"]="telegram",["обс"]="obs",["хром"]="chrome",["дискорд"]="discord",["вс код"]="visual studio code",["проводник"]="explorer",["блокнот"]="notepad"};
        bool aliased=aliases.TryGetValue(query.Trim().ToLowerInvariant(),out var alias);
        string expanded=aliased?Normalize(alias!):q;
        int Rank(InstalledApplication app){
            string name=Normalize(app.Name);int primary=Score(name,expanded),original=Score(name,q);
            if(aliased&&original>1)original=-1;
            return new[]{primary,original}.Where(score=>score>=0).DefaultIfEmpty(-1).Min();
        }
        var ranked=applications.Select(app=>(App:app,Score:Rank(app))).Where(x=>x.Score>=0).OrderBy(x=>x.Score).ThenBy(x=>x.App.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
        string? preferred=ranked.Length>0&&(ranked.Length==1||ranked[0].Score<ranked[1].Score)?ranked[0].App.Id:null;
        return new(ranked.Take(20).Select(x=>x.App).ToArray(),ranked.Length>20,preferred);
    }
    static int Score(string name,string query)
    {
        if(query.Length==0)return 100;
        if(name==query)return 0;
        var words=name.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(string.Concat(words.Select(w=>w[0]))==query)return 1;
        if(query.Length<2)return -1;
        if(name.StartsWith(query+" ",StringComparison.Ordinal))return 2;
        if(words.Any(w=>w.StartsWith(query,StringComparison.Ordinal)))return 3;
        return name.Contains(query,StringComparison.Ordinal)?4:-1;
    }
    static string Normalize(string value)
    {
        const string cyrillic="абвгдеёжзийклмнопрстуфхцчшщъыьэюя";
        string[] latin=["a","b","v","g","d","e","e","zh","z","i","y","k","l","m","n","o","p","r","s","t","u","f","h","ts","ch","sh","sch","","y","","e","yu","ya"];
        var text=new StringBuilder();
        foreach(char letter in value.ToLowerInvariant()){
            int index=cyrillic.IndexOf(letter);
            text.Append(index>=0?latin[index]:char.IsLetterOrDigit(letter)?letter.ToString():" ");
        }
        return Regex.Replace(text.ToString(),@"\s+"," ").Trim();
    }
}

public static class ApplicationRequests
{
    public static string? Selection(Conversation chat,string question)
    {
        var last=chat.Turns.LastOrDefault();
        if(last?.Steps?.LastOrDefault() is not AgentStep {Tool:"find_applications",Success:true} lookup)return null;
        var match=Regex.Match(question.Trim(),@"^(?:(?:открой|запусти)\s+)?(?:номер\s+|№\s*)?(\d{1,2}|перв(?:ый|ую|ая)|втор(?:ой|ую|ая)|трет(?:ий|ью|ья))\s*[.!]?$",RegexOptions.IgnoreCase);
        if(!match.Success)return null;
        string text=match.Groups[1].Value.ToLowerInvariant();
        int number=int.TryParse(text,out var parsed)?parsed:text.StartsWith("перв")?1:text.StartsWith("втор")?2:3;
        try{
            var data=System.Text.Json.Nodes.JsonNode.Parse(lookup.Detail);
            var matches=data as System.Text.Json.Nodes.JsonArray??(data as System.Text.Json.Nodes.JsonObject)?["matches"] as System.Text.Json.Nodes.JsonArray;
            return matches!=null&&number>0&&number<=matches.Count?(string?)(matches[number-1]?["Id"]??matches[number-1]?["id"]):null;
        }catch(Exception ex) when(ex is System.Text.Json.JsonException or InvalidOperationException){return null;}
    }
    public static string? Query(string question)
    {
        var match=Regex.Match(question.Trim(),@"^(?:пожалуйста[,\s]+)?(?:открой|открыть|запусти|запустить|включи|open|launch|start)\s+(?:(?:мне|программу|приложение)\s+)*(.+?)\s*[.!]?\s*$",RegexOptions.IgnoreCase);
        if(!match.Success)return null;
        string query=match.Groups[1].Value.Trim().Trim('"','«','»');
        if(query.Length is 0 or >160||query.Any(char.IsControl)||query.IndexOfAny([';','|','&','<','>'])>=0)return null;
        if(Regex.IsMatch(query,@"^(?:папк|каталог|директори|файл|презентаци|лендинг|сайт|ссылк|это\b|его\b|е[её]\b|этот\b|эту\b|powershell\b|power shell\b|павершелл|терминал|cmd\b|командн)|https?://|\s(?:и|затем|потом)\s|\.(?:html?|txt|md|pdf|pptx?|docx?|xlsx?|png|jpg|zip)\b",RegexOptions.IgnoreCase))return null;
        return query;
    }
}
