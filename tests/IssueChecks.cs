using System.IO;
using System.Text.Json;
using ListAgent;

static class IssueChecks
{
    public static async Task Run()
    {
        var basePath=Path.GetFullPath(Path.Combine("work","issue-check-"+Guid.NewGuid().ToString("N")));
        var workspace=Path.Combine(basePath,"Рабочая папка");
        var desktop=Path.Combine(basePath,"Тестовый рабочий стол");
        var target=Path.Combine(desktop,"долги");
        Directory.CreateDirectory(workspace);Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target,"контроль.txt"),"Контрольные данные");
        var service=new FileService(workspace,Path.Combine(basePath,"profile"));
        var locations=new WindowsFolders(workspace,new Dictionary<string,string>{["desktop"]=desktop});
        using var api=new GigaClient(new Store(Store.DefaultFolder));
        string? opened=null;bool permitDelete=false;
        var runner=new ProjectAgent(api,service,(p,ct)=>Task.FromResult(
            p.Tool=="open_directory"&&p.Path==target ||
            permitDelete&&p.Tool=="delete_directory"&&p.Path==target),
            (evt,value)=>{if(evt=="working")Console.WriteLine(JsonSerializer.Serialize(value));},
            null,(path,ct)=>{opened=path;return Task.CompletedTask;},locations);
        var chat=new Conversation{Project=workspace};
        chat.Turns.Add(new Turn("открой папку долги","Папка не найдена.",[],"GigaChat-3-Lightning"){
            Steps=[new("list_files","долги","Папка не найдена")]});
        var turn=await runner.Run(chat,"она на рабочем столе","GigaChat-3-Lightning",default);
        if(opened!=target||Directory.Exists(Path.Combine(workspace,"долги")))throw new Exception("Wrong folder: "+turn.Answer);
        chat.Turns.Add(turn);Console.WriteLine("OK existing desktop directory resolved, no replacement created");
        var denied=await runner.Run(chat,"удали ее","GigaChat-3-Lightning",default);
        if(!Directory.Exists(target)||denied.Steps?.Any(s=>s.Tool=="delete_directory")!=true)throw new Exception("Delete rejection failed: "+denied.Answer);
        chat.Turns.Add(denied);Console.WriteLine("OK rejected folder deletion preserves files");
        permitDelete=true;
        var deleted=await runner.Run(chat,"Теперь удали ту папку на рабочем столе, я подтвержу перенос в корзину.","GigaChat-3-Lightning",default);
        if(Directory.Exists(target))throw new Exception("Directory was not recycled: "+deleted.Answer);
        Console.WriteLine("OK confirmed deletion of fixture directory only");

        var imageAgent=new ProjectAgent(api,null,(_,_)=>Task.FromResult(false),(evt,value)=>{
            if(evt=="working")Console.WriteLine(JsonSerializer.Serialize(value));
        });
        var imageTurn=await imageAgent.Run(new Conversation(),"сгенери журавля","GigaChat-3-Lightning",default);
        var image=imageTurn.Attachments?.SingleOrDefault(a=>a.IsImage)??throw new Exception("No image: "+imageTurn.Answer);
        File.WriteAllText("work/generated-preview.json",JsonSerializer.Serialize(image));
        File.WriteAllBytes(Path.Combine(basePath,image.Name),image.Bytes());
        var store=new Store(Path.Combine(basePath,"persist"));
        var saved=new Conversation();saved.Turns.Add(imageTurn);store.Save(saved);
        if(!store.LoadChats().Single().Turns.Single().Attachments!.Single().Bytes().SequenceEqual(image.Bytes()))
            throw new Exception("Binary attachment persistence failed");
        Console.WriteLine("OK real image generated and binary attachment persisted: "+image.Name+" bytes="+image.Bytes().Length);
    }
}

