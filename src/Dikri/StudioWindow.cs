using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shell;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;

namespace ListAgent;
public sealed class StudioWindow : Window
{
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr handle,int attribute,ref int value,int size);
    const string Origin="https://list.local/";
    readonly WebView2 web=new();
    readonly Store store;
    readonly GigaClient client;
    readonly List<Conversation> chats;
    Conversation chat;
    FileService? project;
    FileSystemWatcher? watcher;
    CancellationTokenSource? active;
    readonly CancellationTokenSource lifetime=new();
    readonly Dictionary<string,LocalTerminal> terminals=[];
    readonly WindowsApplications applications=new();
    TaskCompletionSource<bool>? pending;
    string approvalId="";
    readonly Dictionary<string,TaskCompletionSource<string>> terminalRequests=[];
    readonly HashSet<string> allowed=[];
    string model;
    string[] models=[];
    bool closing;
    bool editorDirty;
    AgentOptions options;
    AppPreferences preferences;
    SessionModes modes;
    readonly Dictionary<string,Conversation> modeChats=[];
    SberUsageReport? sberReport;
    ReportSheet[] reportDraft=[];
    string reportDraftId="",reportFileName="";
    WindowFrame? frame;
    static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    public StudioWindow() : this(new Store(Store.DefaultFolder)) { }
    public StudioWindow(Store store){
        this.store=store;
        Title="Dikri";Width=1330;Height=840;MinWidth=650;MinHeight=450;
        Icon=System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Dikri;component/leaf.ico"));
        WindowStyle=WindowStyle.None;
        WindowChrome.SetWindowChrome(this,new WindowChrome { CaptionHeight=0,ResizeBorderThickness=new Thickness(6),CornerRadius=new CornerRadius(10),GlassFrameThickness=new Thickness(0) });
        WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=new SolidColorBrush(Color.FromRgb(20,21,25));
        SourceInitialized+=(_,_)=>{var dark=1;DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(this).Handle,20,ref dark,sizeof(int));frame=new WindowFrame(this);};
        Closed+=(_,_)=>frame?.Dispose();
        StateChanged+=(_,_)=>Emit("windowState",WindowInfo());
        Content=web;client=new(store);model=store.ReadModel();chats=store.LoadChats();options=store.ReadOptions();preferences=store.ReadPreferences();modes=store.ReadModes();chat=RestoreModeChat(modes.Active);modeChats[chat.Experience]=chat;RefreshModel();
        modes=modes.WithChat(chat.Experience,chat.Id);
        if(store.CanRememberModes)try{store.SaveModes(modes);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){store.Warnings.Add("Не удалось сохранить режим и идентификатор черновика.");}
        client.Local.Status=label=>Emit("localStatus",label);
        Attach(chat.Project);
        sberReport=store.ReadSberReport();
        Loaded+=async (_,_)=>{try{
            var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(store.Folder,"webview"));
            await web.EnsureCoreWebView2Async(env);
            var core=web.CoreWebView2;core.Settings.AreHostObjectsAllowed=false;core.Settings.AreDevToolsEnabled=false;
            core.Settings.IsNonClientRegionSupportEnabled=true;
            core.Settings.IsStatusBarEnabled=false;core.Settings.AreDefaultContextMenusEnabled=false;
            core.SetVirtualHostNameToFolderMapping("list.local",Path.Combine(AppContext.BaseDirectory,"ui"),CoreWebView2HostResourceAccessKind.DenyCors);
            core.NavigationStarting+=(_,e)=>{if(e.Uri!=Origin+"index.html")e.Cancel=true;};
            core.NewWindowRequested+=(_,e)=>e.Handled=true;
            core.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
            // Apply the persisted palette before the first frame; no profile data is embedded in UI files.
            await core.AddScriptToExecuteOnDocumentCreatedAsync("(()=>{const apply=()=>document.documentElement.dataset.theme="+JsonSerializer.Serialize(preferences.Theme)+";if(document.documentElement)apply();else{const observer=new MutationObserver(()=>{if(document.documentElement){apply();observer.disconnect();}});observer.observe(document,{childList:true});}})();");
            core.WebMessageReceived+=Message;core.Navigate(Origin+"index.html");
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"Запуск Dikri");Close();}};
        Closing+=(_,e)=>{
            if((editorDirty || active!=null) && MessageBox.Show(this,
                editorDirty ? "Есть несохранённые изменения в редакторе. Закрыть приложение и отбросить их?" : "Dikri выполняет задачу. Остановить её и закрыть приложение?",
                "Закрыть Dikri",MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK){e.Cancel=true;return;}
            closing=true;active?.Cancel();lifetime.Cancel();pending?.TrySetResult(false);watcher?.Dispose();foreach(var t in terminals.Values)t.Dispose();client.Dispose();
        };
    }
    void Attach(string? root){
        if(project!=null && root!=null && project.Root.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)),StringComparison.OrdinalIgnoreCase)){
            allowed.Clear();return;
        }
        watcher?.Dispose();watcher=null;project=null;allowed.Clear();
        foreach(var t in terminals.Values)t.Dispose();terminals.Clear();
        if(root==null || !Directory.Exists(root))return;
        try{project=new(root,store.Folder);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException){
            const string warning="Папка одного из чатов недоступна. Выбери рабочую папку заново; история чата сохранена.";
            if(!store.Warnings.Contains(warning))store.Warnings.Add(warning);return;
        }
        watcher=new(project.Root){IncludeSubdirectories=true,NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.DirectoryName};
        FileService captured=project;
        void Changed(object? _,FileSystemEventArgs e){try{var p=captured.Relative(e.FullPath);captured.Resolve(p);if(!p.Contains(".list-"))Emit("watch",p);}catch(IOException){}}
        watcher.Changed+=Changed;watcher.Created+=Changed;watcher.Deleted+=Changed;watcher.Renamed+=Changed;watcher.EnableRaisingEvents=true;
    }
    Conversation RestoreModeChat(string experience) {
        if(modeChats.TryGetValue(experience,out var cached)&&!cached.Archived)return cached;
        if(modes.IdFor(experience) is Guid id) {
            var saved=chats.FirstOrDefault(c=>c.Id==id);
            if(saved==null)return new(){Id=id,Experience=experience};
            if(!saved.Archived&&saved.Experience==experience)return saved;
        }
        return chats.FirstOrDefault(c=>!c.Archived&&c.Experience==experience)??new(){Experience=experience};
    }
    void RefreshModel()=>model=modes.ModelFor(chat.Experience) is {Length:>0} saved?saved:SessionModes.Recommend(models,chat.Experience,store.ReadModel());
    void Activate(Conversation next,bool durable=true) {
        var choices=(modes with{Active=next.Experience}).WithChat(next.Experience,next.Id);
        if(durable)store.SaveModes(choices);
        else try{store.SaveModes(choices);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){store.Warnings.Add("Удаление выполнено, но не удалось запомнить активный режим.");}
        chat=next;modeChats[chat.Experience]=chat;modes=choices;
        RefreshModel();if(chat.Experience=="code")Attach(chat.Project);
    }
    object WindowInfo()=>new {maximized=WindowState==WindowState.Maximized};
    object State()=>new {experience=chat.Experience,id=chat.Id,title=chat.Title,project=chat.Experience=="code"?project?.Root:null,turns=chat.Turns,models,model,key=store.HasKey,options,preferences,localProvider=client.Local.Settings,localModels=client.Local.Models,warnings=store.Warnings,window=WindowInfo(),
        chats=chats.Select(c=>new {id=c.Id,experience=c.Experience,title=c.Title,project=c.Project,pinned=c.Pinned,archived=c.Archived}),ide=chat.Experience=="code" && project!=null && File.Exists(project.StatePath)?JsonNode.Parse(File.ReadAllText(project.StatePath)):null};
    void Send(object message){if(!closing)web.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(message,Json));}
    void Emit(string name,object value){if(!Dispatcher.CheckAccess()){Dispatcher.BeginInvoke(()=>Emit(name,value));return;}Send(new {evt=name,value});}
    async void Message(object? sender,CoreWebView2WebMessageReceivedEventArgs e){
        if(e.Source!=Origin+"index.html")return;int id=0;
        try{var msg=JsonNode.Parse(e.WebMessageAsJson)!.AsObject();id=(int)msg["id"]!;
            var result=await Dispatch((string)msg["method"]!,msg["args"] as JsonObject??new());
            Send(new{id,result});}catch(Exception ex){Send(new{id,error=Errors.Describe(ex)});}
    }
    async Task<bool> Approve(Proposal p,CancellationToken ct){
        string scope=p.Tool+"|"+p.Path;bool repeatable=p.Tool is "edit_file" or "write_file" or "create_file";
        // Always ask the renderer about dirty buffers, including when a previous grant exists.
        var wait=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);pending=wait;approvalId=Guid.NewGuid().ToString();
        using var reg=ct.Register(()=>wait.TrySetCanceled(ct));
        try{Emit("approval",new{id=approvalId,proposal=p,root=project?.Root,repeatable,granted=repeatable&&(allowed.Contains(scope)||options.Mode=="autoedit"),scope});return await wait.Task;}
        finally{pending=null;approvalId="";Emit("approved",true);}
    }
    async Task OpenFile(FileAttachment file,CancellationToken ct)
    {
        var preview=new FilePreview{Owner=this};
        await preview.Display(file,store.Folder,ct);
    }
    async Task<string> ShowTerminal(string shell,CancellationToken ct)
    {
        string ticket=Guid.NewGuid().ToString("N");
        var ready=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        terminalRequests[ticket]=ready;
        try {
            Emit("showTerminal",new{ticket,shell});
            string id=await ready.Task.WaitAsync(TimeSpan.FromSeconds(15),ct);
            if(!terminals.TryGetValue(id,out var terminal)||!terminal.IsRunning)throw new IOException("Терминал не запущен.");
            return (shell=="cmd"?"CMD":"PowerShell")+" открыт в правой панели Dikri, вкладка «Терминал». Это встроенный терминал, а не отдельное окно Windows.";
        }finally{terminalRequests.Remove(ticket);}
    }
    Task OpenDirectory(string path,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var start=new System.Diagnostics.ProcessStartInfo("explorer.exe"){UseShellExecute=false};
        start.ArgumentList.Add(path);
        System.Diagnostics.Process.Start(start);
        return Task.CompletedTask;
    }
    FileService EnsureWorkspace()
    {
        if(project!=null)return project;
        if(chat.Project!=null)throw new IOException("Папка проекта недоступна. Открой её заново.");
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Dikri","Чаты",chat.Id.ToString("N"));
        Directory.CreateDirectory(root);
        chat.Project=root;Attach(root);store.Save(chat);Emit("workspace",root);
        return project!;
    }
    async Task<object?> Dispatch(string method,JsonObject a){
        string S(string k)=>a[k]?.ToString()??"";
        int I(string k,int d=0)=>int.TryParse(S(k),out var n)?n:d;
        var ct=lifetime.Token;
        if(active!=null && method is "experience" or "openProject" or "newChat" or "detachProject" or "selectChat" or "deleteChat" or "model" or "key" or "send" or "undo" or "options" or "preferences" or "localSettings" or "localConnect")
            throw new IOException("Сначала останови текущую задачу.");
        FileService F()=>project??throw new IOException("Открой папку проекта.");
        if(chat.Experience=="chat" && method is "openProject" or "detachProject" or "list" or "openDirectory" or "read" or "search" or "save" or "mkdir" or "rename" or "delete" or "stat" or "reveal" or "undo" or "changes" or "termOpen" or "termInput" or "termSize" or "git")
            throw new IOException("Работа с проектом и компьютером доступна в Dikri Code.");
        switch(method){
        case "terminalVisible":{
            if(terminalRequests.TryGetValue(S("ticket"),out var ready)) {
                if(a["visible"]?.GetValue<bool>()==true&&terminals.ContainsKey(S("id")))ready.TrySetResult(S("id"));
                else ready.TrySetException(new IOException("Интерфейс не подтвердил видимость терминала."));
            }
            return true;
        }
        case "state":return State();
        case "experience":{
            var experience=S("experience");if(!SessionModes.IsValid(experience))throw new IOException("Неизвестный режим.");
            if(editorDirty)throw new IOException("Сначала сохрани изменения в редакторе.");
            if(chat.Experience==experience)return State();modeChats[chat.Experience]=chat;
            Activate(RestoreModeChat(experience));
            return State();
        }
        case "preferences":{
            var next=a.Deserialize<AppPreferences>(Json)??throw new IOException("Не удалось прочитать настройки.");
            next=next with {DisplayName=next.DisplayName?.Trim()!,About=next.About?.Trim()!};
            next.Validate();store.SavePreferences(next);preferences=next;return preferences;
        }
        case "usage":return new {local=client.Usage.Snapshot(),sber=sberReport,today=DateTime.Now.ToString("yyyy-MM-dd")};
        case "importSberReport":{
            var dialog=new OpenFileDialog{Title="Отчёт потребления из Сбера",Filter="Отчёт Excel|*.xlsx",Multiselect=false};
            if(dialog.ShowDialog(this)!=true)return null;
            var sheets=await Task.Run(()=>SberReport.Read(dialog.FileName),ct);
            reportDraft=sheets;reportFileName=Path.GetFileName(dialog.FileName);reportDraftId=Guid.NewGuid().ToString("N");
            return new {id=reportDraftId,name=reportFileName,sheets=sheets.Select(s=>new {s.Name,s.Headers,count=s.Rows.Length,
                tokens=SberReport.GuessTokens(s),model=SberReport.GuessModel(s),unit=SberReport.GuessUnit(s)})};
        }
        case "commitSberReport":{
            int sheet=I("sheet",-1);if(S("id")!=reportDraftId||sheet<0||sheet>=reportDraft.Length)throw new IOException("Выбери отчёт заново.");
            var report=SberReport.Summarize(reportFileName,reportDraft[sheet],I("tokens",-1),I("model",-1),I("unit",-1));
            store.SaveSberReport(report);sberReport=report;reportDraft=[];reportDraftId="";return report;
        }
        case "balance":return await client.GetBalance(ct);
        case "options":{
            var next=new AgentOptions(S("mode"),a["commands"]?.GetValue<bool>()??options.Commands,a["images"]?.GetValue<bool>()??options.Images,a["web"]?.GetValue<bool>()??options.Web);
            next.Validate();store.SaveOptions(next);options=next;allowed.Clear();return options;
        }
        case "editorDirty":editorDirty=a["dirty"]?.GetValue<bool>()??false;return true;
        case "models": models=await client.GetChatModels(ct);RefreshModel();return models;
        case "modelCatalog":models=await client.GetChatModels(ct);RefreshModel();return new{models,model,localModels=client.Local.Models,notice=client.ModelNotice};
        case "localSettings":{
            var next=new LocalProviderSettings(a["enabled"]?.GetValue<bool>()??false,S("endpoint"),a["autoStart"]?.GetValue<bool>()??true);
            client.Local.Configure(next);models=[];return next;
        }
        case "localConnect":return await client.Local.Discover(ct,true);
        case "checkConnection":await client.CheckConnection(ct);return true;
        case "model":if(models.Length>0&&!models.Contains(S("model")))throw new IOException("Модель недоступна.");var choices=modes.WithModel(chat.Experience,S("model"));store.SaveModes(choices);modes=choices;model=S("model");return model;
        case "key":store.SetKey(S("key"));client.ResetToken();models=[];return true;
        case "importContext":{
            var dialog=new OpenFileDialog{Title="Прикрепить текстовый файл",Multiselect=true,
                Filter="Текст и код|*.txt;*.md;*.html;*.css;*.js;*.ts;*.tsx;*.jsx;*.py;*.cs;*.json;*.csv;*.xml;*.sql;*.ps1;*.yaml;*.yml|Все файлы|*.*"};
            if(dialog.ShowDialog(this)!=true)return Array.Empty<object>();
            var imported=new List<object>();
            foreach(var path in dialog.FileNames.Take(8)){
                var name=Path.GetFileName(path);
                var source=new FileService(Path.GetDirectoryName(path)!,store.Folder).Read(name);
                if(source.Truncated)throw new IOException("Файл "+name+" больше 1 МиБ. Выбери файл меньшего размера.");
                imported.Add(new{path=name,text=source.Text,range="прикреплённый файл"});
            }
            return imported;
        }
        case "external":{
            if(!Uri.TryCreate(S("url"),UriKind.Absolute,out var uri) || uri.Scheme is not ("https" or "http"))
                throw new IOException("Ссылка должна начинаться с https:// или http://.");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});
            return true;
        }
        case "openProject":{
            var dlg=new OpenFolderDialog{Title="Открыть папку проекта"};if(dlg.ShowDialog(this)!=true)return null;
            var target=new FileService(dlg.FolderName,store.Folder);
            chat=chats.FirstOrDefault(c=>c.Experience=="code"&&string.Equals(c.Project,target.Root,StringComparison.OrdinalIgnoreCase))??new(){Project=target.Root};
            Activate(chat);if(!chats.Contains(chat))chats.Insert(0,chat);store.Save(chat);return State();}
        case "newChat":Activate(new(){Experience=chat.Experience});return State();
        case "detachProject":chat.Project=null;Attach(null);store.Save(chat);return State();
        case "selectChat":Activate(chats.FirstOrDefault(c=>c.Id.ToString()==S("id"))??modeChats.Values.FirstOrDefault(c=>c.Id.ToString()==S("id"))??throw new IOException("Чат не найден."));return State();
        case "deleteChat":{
            if(!Guid.TryParse(S("id"),out var id))throw new IOException("Некорректный идентификатор чата.");
            var target=chats.FirstOrDefault(c=>c.Id==id)??throw new IOException("Чат не найден.");
            bool current=chat.Id==id;
            if(current&&editorDirty)throw new IOException("Сначала сохрани изменения в редакторе.");
            store.DeleteChat(id);
            chats.RemoveAll(c=>c.Id==id);
            foreach(var key in modeChats.Where(p=>p.Value.Id==id).Select(p=>p.Key).ToArray())modeChats.Remove(key);
            if(modes.IdFor(target.Experience)==id){modes=modes.WithChat(target.Experience,null);if(!current)try{store.SaveModes(modes);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){store.Warnings.Add("Чат удалён; настройки режима не сохранены.");}}
            if(current)Activate(chats.FirstOrDefault(c=>!c.Archived&&c.Experience==chat.Experience)??new(){Experience=chat.Experience},false);
            return State();
        }
        case "chatMeta":{
            var target=chats.FirstOrDefault(c=>c.Id.ToString()==S("id")) ?? (chat.Id.ToString()==S("id")?chat:throw new IOException("Чат не найден."));
            if(a.ContainsKey("name")){
                var name=S("name").Trim();
                if(name.Length is 0 or >120)throw new IOException("Название должно содержать от 1 до 120 символов.");
                target.Name=name;
            }
            if(a["pinned"] is JsonValue pinned)target.Pinned=pinned.GetValue<bool>();
            if(a["archived"] is JsonValue archived)target.Archived=archived.GetValue<bool>();
            if(!chats.Contains(target))chats.Insert(0,target);
            store.Save(target);return State();
        }
        case "forkChat":{
            var source=chats.FirstOrDefault(c=>c.Id.ToString()==S("id"))??chat;
            var fork=new Conversation {Experience=source.Experience,Project=source.Project,Name=source.Title+" · копия",Turns=source.Turns.Select(t=>t with {Checkpoint=null}).ToList()};
            chats.Insert(0,fork);store.Save(fork);return fork.Id;
        }
        case "historySearch":{
            var query=S("query").Trim();if(query.Length<2)return Array.Empty<object>();
            return chats.Where(c=>c.Experience==chat.Experience).Select(c=>new {chat=c,hit=c.Turns.FirstOrDefault(t=>(t.Question+"\n"+t.Answer).Contains(query,StringComparison.OrdinalIgnoreCase))})
                .Where(x=>x.hit!=null||x.chat.Title.Contains(query,StringComparison.OrdinalIgnoreCase)).Take(60)
                .Select(x=>new{id=x.chat.Id,title=x.chat.Title,archived=x.chat.Archived,snippet=x.hit==null?"":SearchSnippet(x.hit.Question+" "+x.hit.Answer,query)}).ToArray();
        }
        case "stop":active?.Cancel();return true;
        case "approval":if(pending!=null && S("id")==approvalId){if(S("decision")=="always")allowed.Add(S("scope"));pending.TrySetResult(S("decision") is "yes" or "always");}return true;
        case "send":{
            if(!store.HasKey&&!LocalInferenceClient.IsLocal(model))throw new IOException("Выбери локальную модель или добавь ключ GigaChat в настройках подключения.");
            string q=S("text").Trim();if(q.Length is 0 or > 36000)throw new IOException("Сообщение должно содержать до 36000 символов.");
            using var run=CancellationTokenSource.CreateLinkedTokenSource(ct);active=run;
            try{var agent=new ProjectAgent(client,project,Approve,Emit,OpenFile,OpenDirectory,null,EnsureWorkspace,options,preferences,ShowTerminal,applications);
                var turn=chat.Experience=="chat"?await new ChatSession(client,preferences,Emit).Run(chat,q,model,run.Token):await agent.Run(chat,q,model,run.Token);chat.Turns.Add(turn);chats.Remove(chat);chats.Insert(0,chat);store.Save(chat);return State();}
            finally{active=null;}}
        case "list":return F().List(S("path"));
        case "openDirectory":{
            var path=F().Resolve(S("path"));
            if(!Directory.Exists(path))throw new IOException("Папка не найдена.");
            await OpenDirectory(path,ct);return true;}
        case "openAttachment":{
            var file=chat.Turns.SelectMany(t=>t.Attachments??[]).First(f=>f.Id.ToString()==S("id"));
            await OpenFile(file,ct);return true;}
        case "saveAttachment":{
            var file=chat.Turns.SelectMany(t=>t.Attachments??[]).First(f=>f.Id.ToString()==S("id"));
            if(file.IsBinary)ArtifactFiles.Validate(file.Name,file.Bytes());
            var dlg=new SaveFileDialog{FileName=file.Name,Filter="Все файлы|*.*",AddExtension=false,OverwritePrompt=true};
            if(dlg.ShowDialog(this)!=true)return false;
            await File.WriteAllBytesAsync(dlg.FileName,file.Bytes(),ct);return true;}
        case "read":return F().Read(S("path"));
        case "search":{var f=F();return await Task.Run(()=>f.Search(S("query"),ct),ct);}
        case "save":{var f=F();var p=S("path");var delta=f.Prepare(p,S("text"),a["hash"]?.ToString());f.Apply(Guid.NewGuid(),delta);return f.Read(p);}
        case "mkdir":F().CreateDirectory(Guid.NewGuid(),S("path"));return true;
        case "rename":{var f=F();var d=f.Remove(S("path"));f.Apply(Guid.NewGuid(),new Delta(S("to"),null,d.Before),d);return true;}
        case "delete":F().Apply(Guid.NewGuid(),F().Remove(S("path")));return true;
        case "stat":{var f=new FileInfo(F().Resolve(S("path")));return new {exists=f.Exists,size=f.Exists?f.Length:0,modified=f.LastWriteTimeUtc};}
        case "reveal":{var p=F().Resolve(S("path"));var si=new System.Diagnostics.ProcessStartInfo("explorer.exe"){UseShellExecute=false};si.ArgumentList.Add("/select,"+p);System.Diagnostics.Process.Start(si);return true;}
        case "undo":{var t=chat.Turns.First(t=>t.Checkpoint?.ToString()==S("id"));F().Undo(t.Checkpoint!.Value,S("one")=="true");return true;}
        case "changes":return F().Changes(chat.Turns.Where(t=>t.Checkpoint!=null).Select(t=>t.Checkpoint!.Value))
            .Select(delta=>new {path=delta.Path,before=FileService.DisplayText(delta.Before),after=FileService.DisplayText(delta.After),kind=delta.Before==null?"created":delta.After==null?"deleted":"modified"}).ToArray();
        case "ideState":{if(chat.Experience=="code" && project!=null && a["state"] is JsonObject state){var path=project.StatePath;File.WriteAllText(path+".tmp",state.ToJsonString());File.Move(path+".tmp",path,true);}return true;}
        case "termOpen":{var id=Guid.NewGuid().ToString("N");terminals[id]=new LocalTerminal(F().Root,S("shell")=="cmd",data=>Emit("term",new{id,data}));return id;}
        case "termInput":terminals[S("id")].Input(S("text"));return true;
        case "termSize":if(terminals.TryGetValue(S("id"),out var term))term.Resize(I("cols",80),I("rows",24));return true;
        case "termClose":if(terminals.Remove(S("id"),out var old))old.Dispose();return true;
        case "git":{
            var f=F();string p=S("path");if(p!="")f.Resolve(p);
            var repo=await Commands.Run(f.Root,"git.exe",["rev-parse","--show-toplevel"],_=>{},ct);if(repo.code!=0 || !Path.GetFullPath(repo.output.Trim()).Equals(f.Root,StringComparison.OrdinalIgnoreCase))throw new IOException("Открой корень Git-репозитория.");
            string[] args=S("op") switch{
            "status"=>["status","--short","--branch"],"diff"=>["diff","--no-ext-diff","--",p],"cached"=>["diff","--cached","--no-ext-diff","--",p],
            "stage" when p!=""=>["--literal-pathspecs","add","--",p],"unstage" when p!=""=>["--literal-pathspecs","restore","--staged","--",p],
            "commit" when S("message").Trim()!=""=>["commit","-m",S("message")],_=>throw new IOException("Неизвестная операция Git.")};
            var r=await Commands.Run(f.Root,"git.exe",args,_=>{},ct);if(r.code!=0)throw new IOException(r.output);return r.output;}
        case "export":{var dlg=new SaveFileDialog{Filter="Markdown|*.md",FileName="Диалог.md"};if(dlg.ShowDialog(this)==true)File.WriteAllText(dlg.FileName,string.Join("\n\n",chat.Turns.Select(t=>"## "+t.Question+"\n\n"+t.Answer)));return true;}
        case "window":
            switch(S("action")){
                case "min":SystemCommands.MinimizeWindow(this);break;
                case "max":if(WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(this);else SystemCommands.MaximizeWindow(this);break;
                case "close":Close();break;
            }
            return WindowInfo();
        default:throw new IOException("Неизвестный запрос.");
        }
    }
    static string SearchSnippet(string text,string query){
        var index=text.IndexOf(query,StringComparison.OrdinalIgnoreCase);
        var start=Math.Max(0,index-45);var length=Math.Min(180,text.Length-start);
        return (start>0?"…":"")+text.Substring(start,length).Replace('\n',' ')+(start+length<text.Length?"…":"");
    }
}

