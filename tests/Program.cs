using ListAgent;
using System.IO;
using System.Text;
using System.Text.Json;
if(args.Contains("--modes")){await SessionModeChecks.Run();return;}
if(args.Contains("--commands")){await CommandChecks.Run();return;}
if(args.Contains("--chats")){ChatChecks.Run();return;}
if(args.Contains("--presentations")){await PresentationChecks.Run();return;}
if(args.Contains("--universal-files")){await UniversalFileChecks.Run(args.Contains("--live"));return;}
if(args.Contains("--local-provider")){int live=Array.IndexOf(args,"--local-model");await LocalProviderChecks.Run(live>=0?args[live+1]:null);return;}
if(args.Contains("--applications")){int fixture=Array.IndexOf(args,"--native-fixture");await ApplicationChecks.Run(args.Contains("--inventory"),fixture>=0?args[fixture+1]:null);return;}
if(args.Contains("--outcomes")){await OutcomeChecks.Run(args.Contains("--live"));return;}
if(args.Contains("--balance")){
    using var api=new GigaClient(new Store(Store.DefaultFolder));
    var balance=await api.GetBalance(default);
    if(!balance.Available)throw new Exception(balance.Note);
    Console.WriteLine("OK real Sber balance returned "+balance.Balances.Length+" model rows");return;
}
if(args.Contains("--report")){ReportChecks.Run();return;}
if(args.Contains("--preferences-usage")){await PreferencesUsageChecks.Run(args.Contains("--live"));return;}
if(args.Contains("--dialogue")){await DialogueChecks.Run(args.Contains("--live"));return;}
if(args.Contains("--artifacts")){await ArtifactChecks.Run(args.Contains("--live"));return;}
if(args.Contains("--safety")){await SafetyChecks.Run();return;}
if(args.Contains("--web")){
    var page=await WebReader.Read(WebReader.ValidateUrl("https://example.com/"),default);
    if(!JsonSerializer.Serialize(page).Contains("Example Domain"))throw new Exception("Page text missing");
    Console.WriteLine("OK real public HTTPS page fetched and extracted");
    var webStore=new Store(Path.GetFullPath("work/web-agent-"+Guid.NewGuid().ToString("N")));
    webStore.SetKey(Convert.ToBase64String("fixture:fixture"u8));
    var webEvents=new Queue<object>([new {function_call=new{name="read_url",arguments=new{url="https://example.com/"}}},new{content="Страница прочитана"}]);
    using var webApi=(GigaClient)System.Activator.CreateInstance(typeof(GigaClient),System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic,null,[webStore,new ScenarioTransport(webEvents)],null)!;
    int webApprovals=0;
    var webTurn=await new ProjectAgent(webApi,null,(proposal,_)=>{if(proposal.Tool=="read_url"&&proposal.Path=="https://example.com/")webApprovals++;return Task.FromResult(true);},(_,_)=>{},options:new AgentOptions(Web:true)).Run(new(),"Прочитай https://example.com/","fixture",default);
    if(webApprovals!=1||webTurn.Steps?.Single().Success!=true||webTurn.Outcome!="completed")throw new Exception("Web agent workflow failed");
    Console.WriteLine("OK web tool approval and actual retrieval without project workspace");return;
}

if(args.Contains("--conversation")){await ConversationChecks.Run();return;}
if(args.Contains("--issues")){await IssueChecks.Run();return;}
if(args.Contains("--onedrive")){
    var desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    var service=new FileService(desktop,Path.GetFullPath("work/onedrive-check"));
    var found=new WindowsFolders(desktop).Find("долги","desktop");
    if(found.Length==0)throw new Exception("Existing desktop folder not located");
    if(FileService.IsRedirect(Path.Combine(desktop,"долги")))throw new Exception("Cloud folder treated as redirect");
    Console.WriteLine("OK real OneDrive desktop and named directory located using metadata only");return;
}
if(args.Contains("--junction")){
    string testRoot=Path.GetFullPath("work/junction-check");
    var filesystem=new FileService(testRoot,Path.GetFullPath("work/junction-state"));
    bool blocked=false;
    try{filesystem.Resolve("link/file.txt");}catch(IOException){blocked=true;}
    if(!blocked)throw new Exception("Junction redirect was allowed");
    Console.WriteLine("OK junction redirect blocked after OneDrive fix");return;
}
if(args.Contains("--image-project")){
    string imageRoot=Path.GetFullPath("work/image-project-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(imageRoot);
    using var api=new GigaClient(new Store(Store.DefaultFolder));
    var files=new FileService(imageRoot,Path.Combine(imageRoot,"state"));
    var agent=new ProjectAgent(api,files,(_,_)=>Task.FromResult(false),(_,_)=>{});
    var chat=new Conversation{Project=imageRoot};
    chat.Turns.Add(new Turn("сгенери журавля","Создан файл журавль.txt.",[],"GigaChat-3-Lightning"){Steps=[new("create_file","журавль.txt","Изменение принято")]});
    var turn=await agent.Run(chat,"сгенери журавля","GigaChat-3-Lightning",default);
    var image=turn.Attachments?.SingleOrDefault(f=>f.IsImage)??throw new Exception("No image with project tools: "+turn.Answer);
    File.WriteAllText("work/generated-preview.json",JsonSerializer.Serialize(image));
    Console.WriteLine("OK image generation with all project tools and prior incorrect txt answer");return;
}
if(args.Contains("--open")){
    using var client=new GigaClient(new Store(Store.DefaultFolder));
    var file=new FileAttachment(Guid.NewGuid(),"index.html","<!doctype html><html lang=ru><title>Тест</title><h1>Лендинг</h1></html>");
    var chat=new Conversation();
    chat.Turns.Add(new Turn("Сделай лендинг","Файл готов",[], "GigaChat-3-Ultra"){Attachments=[file]});
    FileAttachment? opened=null;
    var agent=new ProjectAgent(client,null,(_,_)=>Task.FromResult(false),(_,_)=>{},(f,ct)=>{opened=f;return Task.CompletedTask;});
    var result=await agent.Run(chat,"Открой этот лендинг, чтобы я его увидел.","GigaChat-3-Ultra",default);
    if(opened?.Id!=file.Id || result.Steps?.Any(s=>s.Tool=="open_file")!=true)throw new Exception("Просмотр не вызван: "+result.Answer);
    Console.WriteLine("OK GigaChat-3-Ultra invokes open_file for the existing attachment.");return;
}

if(args.Contains("--attachment")){
    using var client=new GigaClient(new Store(Store.DefaultFolder));
    var fileAgent=new ProjectAgent(client,null,(_,_)=>Task.FromResult(false),(_,_)=>{});
    var response=await fileAgent.Run(new Conversation(),"Сделай маленький HTML-лендинг про кофе и скинь файл index.html в чат.", "GigaChat-3-Ultra",default);
    if(response.Attachments?.Any(f=>f.Name=="index.html"&&f.Content.Contains("<html",StringComparison.OrdinalIgnoreCase))!=true)
        throw new Exception("Файл не получен: "+response.Answer[..Math.Min(response.Answer.Length,180)]);
    Console.WriteLine("OK GigaChat-3-Ultra, no project, attached index.html");return;
}

string dir=Path.GetFullPath(Path.Combine("work","qa-"+Guid.NewGuid().ToString("N")));
string root=Path.Combine(dir,"Проект"),storage=Path.Combine(dir,"profile");
Directory.CreateDirectory(root);
var fs=new FileService(root,storage);
void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("OK "+name);}
void Block(Action action,string name){try{action();}catch(IOException){Check(true,name);return;}throw new Exception("Allowed "+name);}
foreach(var path in new[]{"../outside","a/../../b","C:/Windows","//server/share",".git/config",".env",".env.local","cert.pem","NUL","f.txt:stream","FOLDER~1/a","auth.dpapi"})Block(()=>fs.Resolve(path),path);
Check(fs.Resolve(root)==root,"absolute root inside workspace");
Check(fs.Resolve(Path.Combine(root,"папка"))==fs.Resolve("папка"),"absolute child inside workspace");
string p="логика.py";File.WriteAllText(Path.Combine(root,p),"def count(x):\r\n    return x + 1\r\n",new UTF8Encoding(true));
var original=fs.Read(p);var id=Guid.NewGuid();
var change=fs.Prepare(p,"def count(x):\n    print(x)\n    return x + 1\n",original.Hash);
fs.Apply(id,change);Check(fs.Read(p).Eol=="CRLF"&&File.ReadAllBytes(fs.Resolve(p))[0]==239,"BOM + CRLF");
var review=fs.Changes([id]);Check(review.Length==1 && FileService.DisplayText(review[0].After).Contains("print(x)") && !FileService.DisplayText(review[0].Before).Contains("print(x)"),"agent change review reads real journal");
Block(()=>fs.Apply(id,change),"stale hash");
fs.Apply(id,fs.Prepare("новый.txt","раз",null));new FileService(root,storage).Undo(id);Check(fs.Read(p).Hash==original.Hash&&!File.Exists(fs.Resolve("новый.txt")),"persistent whole-turn rollback");
File.WriteAllBytes(Path.Combine(root,"big.txt"),new byte[1100000].Select(_=>(byte)'x').ToArray());
Check(fs.Read("big.txt").Truncated,"large read");Block(()=>fs.Prepare("big.txt","bad",""),"large overwrite");
var folderTurn=Guid.NewGuid();
Check(fs.CreateDirectory(folderTurn,"Новая папка/вложенная").Length==2,"nested Cyrillic folders");
Check(fs.CreateDirectory(folderTurn,"Новая папка/вложенная").Length==0,"existing directory retry");
fs.Apply(folderTurn,fs.Prepare("Новая папка/вложенная/проверка.txt","ok",null));
new FileService(root,storage).Undo(folderTurn);
Check(!Directory.Exists(fs.Resolve("Новая папка")),"rollback directory with created file");
var conflictTurn=Guid.NewGuid();fs.CreateDirectory(conflictTurn,"Сохранить");
File.WriteAllText(fs.Resolve("Сохранить/чужой.txt"),"new");
Block(()=>fs.Undo(conflictTurn),"keep externally added data on undo");
File.WriteAllBytes(Path.Combine(root,"binary"),[65,0,66]);Block(()=>fs.Read("binary"),"binary read");
File.WriteAllText(fs.Resolve(".gitignore"),"ignored.txt\n");File.WriteAllText(fs.Resolve("ignored.txt"),"unique_sentinel");Check(fs.Search("unique_sentinel",default).Length==0,"gitignore search");
await Scenarios.Check(fs,storage);
if(args.Contains("--live")){
    var api=new GigaClient(new Store(Store.DefaultFolder));var models=await api.GetChatModels(default);var model=models.Contains("GigaChat-2-Pro")?"GigaChat-2-Pro":models.First();
    var chat=new Conversation{Project=root};using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(3));
    var agent=new ProjectAgent(api,fs,(v,ct)=>Task.FromResult(v.Path==p&&v.Tool=="edit_file"||v.Tool=="run_command"&&v.Command=="python -m py_compile логика.py"),(name,v)=>{if(name=="working" || name=="step")Console.WriteLine(JsonSerializer.Serialize(v));});
    var turn=await agent.Run(chat,"Найди функцию count в файле логика.py и добавь в неё print(x) перед return с помощью edit_file. Для проверки перечитай файл.",model,timeout.Token);
    Check(fs.Read(p).Text.Contains("print(x)")&&turn.Checkpoint.HasValue,"live search/read + proposed edit applied");fs.Undo(turn.Checkpoint!.Value);Check(fs.Read(p).Hash==original.Hash,"live turn rolled back");
}
if(args.Contains("--folder")){
    using var api=new GigaClient(new Store(Store.DefaultFolder));
    var runner=new ProjectAgent(api,fs,(p,ct)=>Task.FromResult(p.Tool=="create_directory"&&p.Path=="Пробная папка"),(_,_)=>{});
    var turn=await runner.Run(new Conversation{Project=root},"Создай папку «Пробная папка».","GigaChat-3-Ultra",default);
    Check(Directory.Exists(fs.Resolve("Пробная папка"))&&turn.Checkpoint.HasValue,"live GigaChat created folder");
    fs.Undo(turn.Checkpoint!.Value);Check(!Directory.Exists(fs.Resolve("Пробная папка")),"live folder undone");
}
if(args.Contains("--browse")){
    string emptyRoot=Path.Combine(dir,"Пустая папка");Directory.CreateDirectory(emptyRoot);
    var emptyFiles=new FileService(emptyRoot,storage);
    using var api=new GigaClient(new Store(Store.DefaultFolder));
    string? opened=null;
    var runner=new ProjectAgent(api,emptyFiles,(_,_)=>Task.FromResult(false),(_,_)=>{},null,(path,ct)=>{opened=path;return Task.CompletedTask;});
    var chat=new Conversation{Project=emptyRoot};
    chat.Turns.Add(new Turn("Открой папку","Не могу открыть папку, инструмент недоступен.",[],"GigaChat-3-Lightning"));
    var turn=await runner.Run(chat,"открой папку","GigaChat-3-Lightning",default);
    Console.WriteLine(JsonSerializer.Serialize(new{turn.Answer,turn.Steps,opened}));
    Check(opened==emptyRoot&&turn.Steps?.Any(s=>s.Tool=="open_directory")==true,"Lightning open_directory despite earlier refusal");
    chat.Turns.Add(turn);
    var listing=await runner.Run(chat,"Покажи содержимое этой папки в ответе.","GigaChat-3-Lightning",default);
    Check(listing.Steps?.Any(s=>s.Tool=="list_files"&&s.Detail.Contains("\"empty\":true"))==true,"Lightning gets explicit empty directory success");
    Check(listing.Answer.Contains("пуст",StringComparison.OrdinalIgnoreCase),"Lightning reports empty folder");
    Console.WriteLine(listing.Answer);
}

