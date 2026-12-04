using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;
using ListAgent;

static class ArtifactChecks
{
    public static async Task Run(bool live)
    {
        void Check(bool value,string label){if(!value)throw new Exception(label);Console.WriteLine("OK "+label);}
        void Block(Action action,string label){bool blocked=false;try{action();}catch(IOException){blocked=true;}Check(blocked,label);}
        var root=Path.GetFullPath("work/artifacts-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(Path.Combine(root,"pages"));
        var store=new Store(Path.Combine(root,"profile"));var files=new FileService(root,store.Folder);
        var original=Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("Привет\r\nZIP" )).ToArray();
        File.WriteAllBytes(Path.Combine(root,"readme.txt"),original);File.WriteAllText(Path.Combine(root,"pages","index.html"),"<h1>Готово</h1>");File.WriteAllText(Path.Combine(root,".env"),"SECRET_FIXTURE");
        var attached=ProjectArtifacts.AttachFile(files,"readme.txt");Check(attached.Content=="Привет\r\nZIP","existing text file attached without model rewriting");
        var archive=ProjectArtifacts.Archive(files,"project.zip","readme.txt\npages/index.html\nreadme.txt",default);
        using(var input=new MemoryStream(archive.Bytes()))using(var zip=new ZipArchive(input)){
            Check(zip.Entries.Count==2&&zip.GetEntry("pages/index.html")!=null,"ZIP preserves relative paths and deduplicates entries");
            using var entry=zip.GetEntry("readme.txt")!.Open();using var bytes=new MemoryStream();entry.CopyTo(bytes);
            Check(bytes.ToArray().SequenceEqual(original),"ZIP preserves exact source bytes including BOM and CRLF");
        }
        Block(()=>ProjectArtifacts.Archive(files,"../bad.zip","readme.txt",default),"archive filename traversal blocked");
        Block(()=>ProjectArtifacts.Archive(files,"bad.zip","../outside",default),"archive source traversal blocked");
        Block(()=>ProjectArtifacts.Archive(files,"bad.zip",".env",default),"secret file cannot enter archive");
        Block(()=>ProjectArtifacts.Archive(files,"bad.zip",string.Join('\n',Enumerable.Repeat("readme.txt",51)),default),"archive entry count bounded");
        var chat=new Conversation{Name="Artifact",Turns=[new("zip","done",[]){Attachments=[archive]}]};store.Save(chat);
        var loaded=store.LoadChats().Single().Turns.Single().Attachments!.Single();Check(loaded.Bytes().SequenceEqual(archive.Bytes()),"binary archive survives history round trip");
        Check(!string.Join("",ConversationContext.Build(chat)).Contains(archive.Content),"ZIP base64 omitted from model context");
        var git=GitTools.Executable();
        async Task Git(params string[] args){var result=await Commands.Run(root,git,args,_=>{},default);if(result.code!=0)throw new Exception(result.output);}
        await Git("init");await Git("add","--","readme.txt","pages/index.html");
        File.AppendAllText(Path.Combine(root,"readme.txt"),"\r\nCHANGED");
        Check((await GitTools.Read(files,"status","",default)).Contains("readme.txt"),"agent reads real Git status");
        Check((await GitTools.Read(files,"diff","readme.txt",default)).Contains("+CHANGED"),"agent reads real Git diff");
        bool secret=false;try{await GitTools.Read(files,"diff",".env",default);}catch(IOException){secret=true;}Check(secret,"Git diff blocks secret paths");
        bool folder=false;try{await GitTools.Read(files,"diff","pages",default);}catch(IOException){folder=true;}Check(folder,"Git diff requires exact tracked file");
        store.SetKey(Convert.ToBase64String("fixture:fixture"u8));
        object Call(string name,object arguments)=>new {function_call=new{name,arguments}};
        var events=new Queue<object>([Call("git_status",new{}),Call("attach_archive",new{name="result.zip",paths="readme.txt\npages/index.html"}),new{content="Архив готов"}]);
        using var api=(GigaClient)Activator.CreateInstance(typeof(GigaClient),BindingFlags.Instance|BindingFlags.NonPublic,null,[store,new ScenarioTransport(events)],null)!;
        int approvals=0;
        var turn=await new ProjectAgent(api,files,(_,_)=>{approvals++;return Task.FromResult(true);},(_,_)=>{}).Run(new(),"Посмотри Git и собери ZIP","fixture",default);
        Check(turn.Attachments?.Single().MediaType=="application/zip"&&turn.Steps?.All(s=>s.Success)==true&&approvals==0,"agent tool loop reads Git and returns downloadable ZIP");
        var deniedEvents=new Queue<object>([Call("attach_archive",new{name="no.zip",paths="readme.txt"}),new{content="Только чтение"}]);
        using var deniedApi=(GigaClient)Activator.CreateInstance(typeof(GigaClient),BindingFlags.Instance|BindingFlags.NonPublic,null,[store,new ScenarioTransport(deniedEvents)],null)!;
        var denied=await new ProjectAgent(deniedApi,files,(_,_)=>Task.FromResult(true),(_,_)=>{},options:new AgentOptions("readonly")).Run(new(),"ZIP","fixture",default);
        Check(denied.Attachments?.Count==0&&denied.Steps?.Single().Success==false,"read-only mode rejects archive export");
        if(live){
            using var realApi=new GigaClient(new Store(Store.DefaultFolder));
            var actual=await new ProjectAgent(realApi,files,(_,_)=>Task.FromResult(false),(_,_)=>{}).Run(new(),"Прикрепи архив result.zip с файлами readme.txt и pages/index.html. Используй attach_archive. Ничего не меняй в проекте.","GigaChat-3-Ultra",default);
            Check(actual.Attachments?.Any(file=>file.MediaType=="application/zip")==true,"real GigaChat invokes archive tool and attaches ZIP");
        }
    }
}
