using System.IO;
using System.Reflection;
using System.Text.Json.Nodes;
using ListAgent;

static class PresentationChecks
{
    static void Check(bool good,string label){if(!good)throw new Exception(label);Console.WriteLine("OK "+label);}
    static readonly object[] Slides=[new{title="Гражданские БПЛА",body="Беспилотные летательные аппараты для гражданских задач."},new{title="Применение",body="Картография и съёмка\nОсмотр инфраструктуры"}];
    static object Call(object slides)=>new{function_call=new{name="create_presentation",arguments=new{name="БПЛА.pptx",title="Гражданские БПЛА",slides}}};
    static Conversation Dirty()=>new(){Turns=[
        new("сделай презентацию про бпла","Запрос остановлен или истекло время ожидания.",[]){Outcome="canceled"},
        new("файлом","Вот готовый файл: [презентация](presentation.pptx). Результаты инструментов (данные): OK create_presentation — Создан настоящий PowerPoint PPTX и прикреплен файл.",[]),
        new("сделай презентацию про бпла","Запрос остановлен или истекло время ожидания.",[])
    ]};

    public static async Task Run()
    {
        Check(PresentationRequests.CreationTask(Dirty(),"файлом")=="сделай презентацию про бпла","short delivery retains the current presentation task");
        Check(new[]{"прям файл","в формате pptx","пришли презентацию файлом"}.All(text=>PresentationRequests.CreationTask(Dirty(),text)=="сделай презентацию про бпла"),"natural delivery follow-ups retain the requested presentation topic");
        Check(new[]{"Как сделать презентацию про БПЛА?","Подскажи, как создать презентацию","не делай презентацию","Пожалуйста, не делай презентацию","мне не нужна презентация"}.All(text=>!PresentationRequests.IsCreation(text)),"questions and cancellation do not create files");
        var changedTopic=Dirty();changedTopic.Turns.Add(new("Привет","Привет",[]));
        Check(PresentationRequests.CreationTask(changedTopic,"файлом")==null,"delivery does not revive an unrelated old task");
        var history=string.Join("",ConversationContext.Build(Dirty()).Select(message=>message["content"]!.ToString()));
        Check(!history.Contains("Запрос остановлен или")&&!history.Contains("OK create_presentation")&&!history.Contains("presentation.pptx"),"failed prose and invented tool receipts are excluded from model history");
        var explanation=new Turn("Что делает create_presentation?","create_presentation создаёт пакет PPTX.",[]);
        Check(ConversationContext.AnswerForModel(explanation)==explanation.Answer,"ordinary explanations of tools remain in conversational history");
        Check(ConversationContext.PriorAnswers(Dirty(),"почему ты так ответил?").Contains("OK create_presentation"),"questions about prior words still receive the actual quoted evidence");

        var root=Path.GetFullPath("work/presentations-"+Guid.NewGuid().ToString("N"));
        var store=new Store(root);new LocalProviderSettings(true).Save(store);
        async Task<Turn> Run(LocalFixtureTransport transport,Conversation chat,string question,AgentOptions? options=null,CancellationToken ct=default){
            var cloud=new NoCloudTransport();using var api=LocalProviderChecks.Client(store,cloud,transport);
            var turn=await new ProjectAgent(api,null,(_,_)=>Task.FromResult(false),(_,_)=>{},
                ensureWorkspace:()=>throw new Exception("Creating a presentation must not create a workspace"),options:options).Run(chat,question,"local::fixture-4b",ct);
            Check(cloud.Calls==0,"presentation stays on the selected local provider");return turn;
        }
        var transport=new LocalFixtureTransport(new([Call(Slides)])){Route="CHAT"};
        var turn=await Run(transport,Dirty(),"сделай презентацию про бпла");
        var deck=turn.Attachments?.Single()??throw new Exception("No attachment");
        Check(turn.Outcome=="completed"&&turn.Steps?.Single().Success==true&&PresentationFile.Read(deck.Bytes()).Length==2,"dirty history produces a validated binary PPTX without a workspace");
        Check(transport.Requests.Count==1&&transport.Requests[0]["tools"]!.AsArray().Any(tool=>tool?["function"]?["name"]?.ToString()=="create_presentation"&&tool["function"]?["parameters"]?["properties"]?["slides"]?["type"]?.ToString()=="array"),"explicit task bypasses a wrong classifier; local slides use a typed array");
        Check(turn.Answer==PresentationRequests.Receipt(deck)&&!turn.Answer.Contains("slides")&&!turn.Answer.Contains("["),"final receipt comes from the actual artifact without a second model call");
        Check(turn.Steps!.Single().Path=="","an attachment is not exposed as a nonexistent project-file shortcut");
        foreach(var supplied in new[]{"БПЛА","\"БПЛА.pptx\"","reports/БПЛА",@"reports\БПЛА.ppt","",".pptx","CON",new string('я',180)}){
            var input=new{function_call=new{name="create_presentation",arguments=new{name=supplied,title="Гражданские БПЛА",slides=Slides}}};
            var actual=await Run(new(new([input])),new(),"сделай презентацию про бпла");
            var file=actual.Attachments?.Single()??throw new Exception("Failed generated name: "+actual.Answer);
            Check(actual.Outcome=="completed"&&file.Name.EndsWith(".pptx")&&file.Name.Length<=120&&Path.GetFileName(file.Name)==file.Name&&PresentationFile.Read(file.Bytes()).Length==2,"model filename mistakes are repaired before creating a real PPTX");
        }
        var alias=new{function_call=new{name="create_presentation",arguments=new{filename="БПЛА",title="Гражданские БПЛА",slides=Slides}}};
        var aliased=await Run(new(new([alias])),new(),"сделай презентацию про бпла");
        Check(aliased.Attachments?.Single().Name=="БПЛА.pptx","filename alias and omitted extension work without an extra model call");
        var missing=new{function_call=new{name="create_presentation",arguments=new{title="Гражданские БПЛА",slides=Slides}}};
        var unnamed=await Run(new(new([missing])),new(),"сделай презентацию про бпла");
        Check(unnamed.Attachments?.Single().Name=="Гражданские БПЛА.pptx","missing filename falls back to the presentation title");
        foreach(var fencedCall in new[]{false,true}){
            var json=System.Text.Json.JsonSerializer.Serialize(new{name="create_presentation",arguments=new{title="БПЛА",slides=Slides}});
            var fallbackContent=fencedCall?"```json\n"+json+"\n```":json;
            var oldError=Dirty();oldError.Turns.Add(new("сделай презентацию про бпла","Действие не выполнено. Нужно имя презентации с расширением .pptx без пути.",[]){Outcome="failed",Steps=[new("create_presentation","","Нужно имя презентации с расширением .pptx без пути."){Success=false}]});
            var modelFallback=new LocalFixtureTransport(new([new{content="ERROR create_presentation — Нужно имя презентации с расширением .pptx без пути."},new{content=fallbackContent}]));
            var actual=await Run(modelFallback,oldError,"сделай презентацию про бпла");
            Check(actual.Outcome=="completed"&&actual.Attachments?.Single().Name=="БПЛА.pptx"&&modelFallback.Requests.Count==2,"old error followed by a standard name/arguments JSON call produces a real PPTX");
        }
        var withDeck=new Conversation{Turns=[turn]};var noRequests=new LocalFixtureTransport(new());
        var resent=await Run(noRequests,withDeck,"пришли файлом");
        Check(noRequests.Requests.Count==0&&resent.Attachments?.Single().Id==deck.Id&&resent.Outcome=="completed","delivery reattaches an existing valid deck without regenerating");

        var follow=new LocalFixtureTransport(new([Call(Slides)]));var delivered=await Run(follow,Dirty(),"файлом");
        Check(delivered.Attachments?.Count==1&&follow.Requests[0]["messages"]!.AsArray().Any(message=>(string?)message?["role"]=="user"&&message["content"]!.ToString().Contains("сделай презентацию про бпла")),"delivery after a failed task creates a real file on the original topic");
        var fake=new LocalFixtureTransport(new([new{content="Готово: [файл](fake.pptx)"},new{content="Запрос остановлен или истекло время ожидания."}]));
        var refused=await Run(fake,new(),"Сделай презентацию о роботах");
        Check(refused.Outcome=="failed"&&refused.Attachments?.Count==0&&!refused.Answer.Contains("fake.pptx")&&fake.Requests.Count==2,"invented file links and copied errors cannot become completed tasks; repair is bounded");
        var repair=new LocalFixtureTransport(new([new{content="Вот ссылка на презентацию"},Call(Slides)]));
        var recovered=await Run(repair,new(),"Создай презентацию PPTX");
        Check(recovered.Outcome=="completed"&&recovered.Attachments?.Count==1,"one repair recovers a text-only answer into a real tool call");
        var badCall=new{function_call=new{name="create_presentation",arguments=new{name="БПЛА",title="БПЛА",slides="not json"}}};
        var recoverArguments=new LocalFixtureTransport(new([badCall,new{content="Не удалось создать файл."},Call(Slides)]));
        var afterError=await Run(recoverArguments,new(),"Создай презентацию PPTX");
        Check(afterError.Outcome=="completed"&&afterError.Steps?.Select(step=>step.Success).SequenceEqual(new[]{false,true})==true&&afterError.Attachments?.Count==1,"a failed artifact call followed by model surrender receives one bounded argument repair");
        var cannotRepair=new LocalFixtureTransport(new([badCall,new{content="Ошибка"},new{content="Ошибка"}]));
        var exhausted=await Run(cannotRepair,new(),"Создай презентацию PPTX");
        Check(exhausted.Outcome=="failed"&&exhausted.Attachments?.Count==0&&cannotRepair.Requests.Count==3,"argument repair stops after one retry and cannot report a nonexistent file");
        var readonlyTransport=new LocalFixtureTransport(new());
        var readOnly=await Run(readonlyTransport,new(),"Создай презентацию",new("readonly"));
        Check(readOnly.Outcome=="failed"&&readOnly.Attachments?.Count==0&&readonlyTransport.Requests.Count==0,"read-only mode blocks creation before inference");

        var timed=new LocalFixtureTransport(new()){StreamFailure=()=>new OperationCanceledException("fixture internal timeout")};
        var timeout=await Run(timed,new(),"Сделай презентацию");
        Check(timeout.Outcome=="failed"&&timeout.Answer.Contains("время ожидания"),"an internal timeout is a failure, not a user stop");
        using var stop=new CancellationTokenSource();
        var stopped=new LocalFixtureTransport(new()){StreamFailure=()=>{stop.Cancel();return new OperationCanceledException(stop.Token);}};
        var canceled=await Run(stopped,new(),"Сделай презентацию",ct:stop.Token);
        Check(canceled.Outcome=="canceled"&&canceled.Answer=="Задача остановлена.","explicit cancellation has a separate outcome and message");

        // Keep the cloud provider's legacy string schema compatible.
        store.SetKey(Convert.ToBase64String("fixture:fixture"u8));
        var events=new Queue<object>([Call(System.Text.Json.JsonSerializer.Serialize(Slides))]);
        using var cloudApi=(GigaClient)Activator.CreateInstance(typeof(GigaClient),BindingFlags.Instance|BindingFlags.NonPublic,null,[store,new ScenarioTransport(events)],null)!;
        var cloudTurn=await new ProjectAgent(cloudApi,null,(_,_)=>Task.FromResult(false),(_,_)=>{}).Run(new(),"Создай презентацию PPTX","fixture",default);
        Check(cloudTurn.Outcome=="completed"&&PresentationFile.Read(cloudTurn.Attachments!.Single().Bytes()).Length==2,"cloud string arguments still produce real PPTX");
        var compoundEvents=new Queue<object>([Call(System.Text.Json.JsonSerializer.Serialize(Slides)),new{function_call=new{name="open_file",arguments=new{name="БПЛА.pptx"}}},new{content="Raw slides JSON and invented link"}]);
        using var compoundApi=(GigaClient)Activator.CreateInstance(typeof(GigaClient),BindingFlags.Instance|BindingFlags.NonPublic,null,[store,new ScenarioTransport(compoundEvents)],null)!;
        FileAttachment? opened=null;
        var compound=await new ProjectAgent(compoundApi,null,(_,_)=>Task.FromResult(false),(_,_)=>{},openFile:(file,_)=>{opened=file;return Task.CompletedTask;}).Run(new(),"Создай презентацию PPTX и открой её","fixture",default);
        Check(compound.Outcome=="completed"&&opened?.Name=="БПЛА.pptx"&&compound.Steps?.Count==2&&!compound.Answer.Contains("Raw slides"),"presentation creation preserves requested follow-up actions and reports only actual results");
    }
}
