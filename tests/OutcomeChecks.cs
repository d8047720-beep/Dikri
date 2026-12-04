using System.IO;
using System.Reflection;
using ListAgent;

static class OutcomeChecks
{
    public static async Task Run(bool live=false)
    {
        var root=Path.GetFullPath("work/outcomes-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var store=new Store(Path.Combine(root,"profile"));store.SetKey(Convert.ToBase64String("fixture:fixture"u8));
        var files=new FileService(root,store.Folder);
        const string slides="""[{"title":"Гражданские БПЛА","body":"Применение беспилотных аппаратов\nОбзор задач и технологий"},{"title":"Основные типы","body":"Мультироторы — точная работа и зависание\nСамолётные аппараты — маршруты большой протяжённости"},{"title":"Практические задачи","body":"Съёмка и картография\nНаблюдение за сельскохозяйственными участками\nОсмотр объектов инфраструктуры"}]""";
        var deck=PresentationFile.Create("Гражданские БПЛА.pptx","Гражданские БПЛА",slides);
        if(!deck.IsBinary||PresentationFile.Read(deck.Bytes()).Length!=3)throw new Exception("Not a real presentation");
        var history=string.Join("",ConversationContext.Build(new(){Turns=[new("slides","done",[]){Attachments=[deck]}]}).Select(m=>m["content"]!.GetValue<string>()));
        if(!history.Contains("презентация PPTX")||history.Contains(deck.Content))throw new Exception("Wrong presentation context");
        Directory.CreateDirectory("outputs/Examples");File.WriteAllBytes("outputs/Examples/Гражданские БПЛА.pptx",deck.Bytes());
        try{PresentationFile.ValidateTextName("fake.pptx");throw new Exception("Fake PPTX accepted");}catch(IOException){}
        try{PresentationFile.Read("plain text"u8.ToArray());throw new Exception("Fake preview accepted");}catch(IOException){}
        Console.WriteLine("OK real PPTX generated; fake text PPTX rejected");
        async Task<Turn> Run(Queue<object> queue,string question,Func<string,CancellationToken,Task<string>>? terminal=null) {
            using var api=(GigaClient)Activator.CreateInstance(typeof(GigaClient),BindingFlags.Instance|BindingFlags.NonPublic,null,[store,new ScenarioTransport(queue)],null)!;
            return await new ProjectAgent(api,files,(_,_)=>Task.FromResult(false),(_,_)=>{},openTerminal:terminal).Run(new(),question,"fixture",default);
        }
        var failed=await Run(new([new{function_call=new{name="run_command",arguments=new{command="powershell"}}},new{content="PowerShell открыт!"}]),"открой powershell");
        if(failed.Outcome!="failed"||failed.Answer=="PowerShell открыт!")throw new Exception("False success survived");
        var shown=await Run(new([new{function_call=new{name="open_terminal",arguments=new{shell="powershell"}}},new{content="Открыто окно Windows"}]),"открой powershell",(_,_)=>Task.FromResult("PowerShell открыт в правой панели Dikri, вкладка «Терминал»."));
        if(!shown.Answer.Contains("правой панели")||shown.Steps?.Single().Success!=true)throw new Exception("Receipt ignored");
        var generated=await Run(new([new{function_call=new{name="create_presentation",arguments=new{name="deck.pptx",title="Deck",slides}}},new{content="Готово"}]),"Создай презентацию PPTX");
        if(generated.Attachments?.Single().MediaType!=PresentationFile.MediaType)throw new Exception("Presentation tool missing");
        Console.WriteLine("OK unverified terminal success blocked; visible receipt retained; presentation tool returns binary PPTX");
        if(live){
            using var api=new GigaClient(new Store(Store.DefaultFolder));
            using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var actual=await new ProjectAgent(api,null,(_,_)=>Task.FromResult(false),(_,_)=>{}).Run(new(),"Создай настоящий файл PowerPoint PPTX на 3 слайда о гражданских БПЛА и пришли файл.","GigaChat-3-Lightning",timeout.Token);
            var pptx=actual.Attachments?.SingleOrDefault(f=>f.MediaType==PresentationFile.MediaType)??throw new Exception("Model did not use real presentation tool: "+actual.Answer);
            if(PresentationFile.Read(pptx.Bytes()).Length!=3)throw new Exception("Wrong live slide count");
            File.WriteAllBytes("outputs/Examples/GigaChat-live.pptx",pptx.Bytes());
            Console.WriteLine("OK real GigaChat produces binary presentation via create_presentation");
        }
    }
}
