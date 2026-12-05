using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ListAgent;

sealed class NoCloudTransport : HttpMessageHandler
{
    public int Calls;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){Calls++;throw new Exception("A local task contacted the cloud");}
}
sealed class LocalFixtureTransport(Queue<object> events) : HttpMessageHandler
{
    public int ToolResults;
    public bool CutStream;
    public string Route="ACTION: выполнить задачу";
    public string ExpectedModel="fixture-4b";
    public List<JsonObject> Requests {get;}=[];
    public Func<Exception>? StreamFailure;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(request.RequestUri!.Host!="127.0.0.1"||request.Headers.Authorization!=null)throw new Exception("Local host or credential boundary violated");
        if(request.RequestUri.AbsolutePath=="/v1/models")return new(HttpStatusCode.OK){Content=JsonContent.Create(new{data=new[]{new{id="fixture-4b"}}})};
        if(request.RequestUri.AbsolutePath=="/api/v1/models")return new(HttpStatusCode.OK){Content=JsonContent.Create(new{models=new object[]{new{type="llm",key="fixture-4b",display_name="Fixture 4B",capabilities=new{trained_for_tool_use=true},loaded_instances=Array.Empty<object>()},new{type="embedding",key="embedding",display_name="Embedding"}}})};
        var body=await request.Content!.ReadFromJsonAsync<JsonObject>(ct)??throw new Exception("Missing request");
        Requests.Add(body);
        if(body["model"]!.ToString()!=ExpectedModel||body["functions"]!=null||body["tools"] is not JsonArray)throw new Exception("Wrong local request format");
        var messages=body["messages"]!.AsArray();
        foreach(var message in messages){
            if((string?)message?["role"]=="function")throw new Exception("Legacy function role leaked");
            if((string?)message?["role"]=="tool"){
                ToolResults++;string id=message!["tool_call_id"]!.ToString();
                if(!messages.Any(m=>m?["tool_calls"] is JsonArray calls&&calls.Any(call=>(string?)call?["id"]==id)))throw new Exception("Unpaired tool result");
            }
        }
        if(body["stream"]==null)return new(HttpStatusCode.OK){Content=JsonContent.Create(new{choices=new[]{new{message=new{content=Route,tool_calls=Array.Empty<object>()}}},usage=new{prompt_tokens=12,completion_tokens=1,total_tokens=13}})};
        if(StreamFailure!=null)throw StreamFailure();
        object item=events.Dequeue();var delta=JsonSerializer.SerializeToNode(item)!;
        var chunks=new List<object>();
        if(delta["function_call"] is JsonObject call){
            string name=call["name"]!.ToString(),args=call["arguments"]!.ToJsonString();
            chunks.Add(new{tool_calls=new[]{new{index=0,function=new{name=name[..3],arguments=args[..(args.Length/2)]}}}});
            chunks.Add(new{tool_calls=new[]{new{index=0,function=new{name=name[3..],arguments=args[(args.Length/2)..]}}}});
        }else chunks.Add(item);
        string stream=string.Join("",chunks.Select(part=>"data: "+JsonSerializer.Serialize(new{choices=new[]{new{delta=part}}})+"\n\n"));
        if(!CutStream)stream+="data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"stop\"}]}\n\ndata: {\"choices\":[],\"usage\":{\"prompt_tokens\":100,\"completion_tokens\":20,\"total_tokens\":120}}\n\ndata: [DONE]\n\n";
        return new(HttpStatusCode.OK){Content=new StringContent(stream,Encoding.UTF8,"text/event-stream")};
    }
}
static class LocalProviderChecks
{
    public static GigaClient Client(Store store,NoCloudTransport cloud,HttpMessageHandler local)=>(GigaClient)Activator.CreateInstance(typeof(GigaClient),BindingFlags.Instance|BindingFlags.NonPublic,null,[store,cloud,local],null)!;
    public static async Task Run(string? liveModel=null)
    {
        void Check(bool good,string name){if(!good)throw new Exception(name);Console.WriteLine("OK "+name);}
        Check(AgentInstructions.ParseRoute("ACTION: создать файл")==RequestIntent.Action&&AgentInstructions.ParseRoute("**CLARIFY**: уточнить")==RequestIntent.Clarification&&AgentInstructions.ParseRoute("NOT ACTION")==RequestIntent.Conversation,"routing accepts a leading label with explanation without matching unrelated text");
        foreach(var endpoint in new[]{"https://example.com","http://192.168.1.1:1234","http://user:pass@localhost:1234","http://127.0.0.1:1234/?token=secret","file:///test","http://127.0.0.1:1234/private"}){
            bool rejected=false;try{new LocalProviderSettings(true,endpoint).BaseUri();}catch(IOException){rejected=true;}Check(rejected,"nonlocal or unsafe endpoint blocked");
        }
        Check(new LocalProviderSettings(true,"http://localhost:1234/v1").BaseUri().AbsoluteUri=="http://127.0.0.1:1234/"&&new LocalProviderSettings(true,"http://[::1]:1234").BaseUri().IsLoopback,"loopback addresses normalize without remote DNS");
        var filtered=new StringBuilder();var filter=new LocalReasoningFilter(part=>filtered.Append(part));foreach(var part in new[]{"<thi","nk>private"," reasoning</th","ink>Готово"})filter.Append(part);filter.Finish();
        Check(filtered.ToString()=="Готово","split reasoning tags never reach the chat");
        var longHistory=new List<JsonObject>{new(){["role"]="system",["content"]="rules"},new(){["role"]="user",["content"]=new string('x',10000)},new(){["role"]="assistant",["content"]="old answer"},new(){["role"]="user",["content"]="current task"},new(){["role"]="assistant",["function_call"]=new JsonObject{["name"]="read_file",["arguments"]=new JsonObject{["path"]="file.txt"}}},new(){["role"]="function",["content"]=JsonSerializer.Serialize(new{text=new string('t',10000),lines=1000})}};
        var bounded=LocalInferenceClient.BoundContext(longHistory,2000,2500);
        Check(bounded.Count==4&&bounded[1]["content"]!.ToString()=="current task"&&bounded[2]["function_call"]!.ToJsonString()==longHistory[4]["function_call"]!.ToJsonString()&&bounded[3]["content"]!.ToString().Contains("local_context_truncated"),"local context drops old pairs, preserves current intent and marks truncated results");
        bool bad=false;try{LocalInferenceClient.Normalize(JsonNode.Parse("{\"tool_calls\":[{\"function\":{\"name\":\"run_command\",\"arguments\":\"[]\"}}]}")!.AsObject());}catch(IOException){bad=true;}Check(bad,"malformed tool arguments do not become executable calls");
        var root=Path.GetFullPath("work/local-provider-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var store=new Store(Path.Combine(root,"profile"));new LocalProviderSettings(true).Save(store);
        var cloud=new NoCloudTransport();
        object Call(string name,object arguments)=>new{function_call=new{name,arguments}};
        var transport=new LocalFixtureTransport(new([
            Call("create_file",new{path="agent.txt",content="LOCAL_OK"}),
            Call("attach_project_file",new{path="agent.txt"}),
            Call("run_command",new{command="Write-Output 'LOCAL_AGENT_OK'"}),
            Call("open_application",new{id="editor"}),
            new{content="Готово"}]));
        using(var api=Client(store,cloud,transport)){
            var models=await api.GetChatModels(default);Check(models.SequenceEqual(new[]{"local::fixture-4b"}),"local chat models are selectable without a cloud key; embeddings excluded");
            int approvals=0;var output=new StringBuilder();
            var apps=new FixtureApplications{Entries=[new("editor","Fixture Editor","fixture.exe","exe","Fixture")]};
            Directory.CreateDirectory(Path.Combine(root,"files"));var files=new FileService(Path.Combine(root,"files"),store.Folder);
            var turn=await new ProjectAgent(api,files,(_,_)=>{approvals++;return Task.FromResult(true);},(name,value)=>{if(name=="output")output.Append(value);},applications:apps).Run(new(),"Создай файл и выполни задачу","local::fixture-4b",default);
            Check(turn.Outcome=="completed"&&File.ReadAllText(files.Resolve("agent.txt"))=="LOCAL_OK"&&turn.Attachments?.Single().Name=="agent.txt"&&apps.Launches==1&&output.ToString().Contains("LOCAL_AGENT_OK")&&approvals==3,"local model uses the same real file, attachment, command and app tools");
            Check(cloud.Calls==0&&transport.ToolResults>0&&api.Usage.Snapshot().Days.All(day=>day.Model.StartsWith("local::")),"tool protocol and local usage stay separate from cloud credentials");
        }
        var cut=new LocalFixtureTransport(new([new{content="partial"}])){CutStream=true};
        using(var client=new LocalInferenceClient(store,new UsageTracker(store),cut)){
            bool rejected=false;try{await client.Stream([new(){["role"]="user",["content"]="Hello"}],[],"local::fixture-4b",_=>{},default);}catch(IOException){rejected=true;}Check(rejected,"interrupted local streams are errors, never completed answers");
            using var canceled=new CancellationTokenSource();canceled.Cancel();bool stopped=false;
            try{await client.Stream([],[],"local::fixture-4b",_=>{},canceled.Token);}catch(OperationCanceledException){stopped=true;}Check(stopped,"local inference honors cancellation");
        }
        store.SetKey(Convert.ToBase64String("fixture:fixture"u8));
        var imageCloud=new NoCloudTransport();int imageApprovals=0;
        var imageTransport=new LocalFixtureTransport(new([Call("generate_image",new{prompt="fixture"}),new{content="Картинка готова"}]));
        using(var api=Client(store,imageCloud,imageTransport)){
            var turn=await new ProjectAgent(api,null,(p,_)=>{imageApprovals++;Check(p.Tool=="generate_image"&&p.After.Contains("GigaChat"),"cloud image approval names the actual provider");return Task.FromResult(false);},(_,_)=>{}).Run(new(),"Нарисуй картинку","local::fixture-4b",default);
            Check(imageCloud.Calls==0&&imageApprovals==1&&turn.Outcome=="failed"&&turn.Attachments?.Count==0,"local image requests cannot silently fall back to the cloud");
        }
        if(liveModel!=null){
            var liveStore=new Store(Path.Combine(root,"live-profile"));new LocalProviderSettings(true).Save(liveStore);var noCloud=new NoCloudTransport();
            using var api=Client(liveStore,noCloud,new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false});
            var catalog=await api.GetChatModels(default);Check(catalog.Contains("local::"+liveModel),"real Bionic model appears in Dikri catalog");
            string workspace=Path.Combine(root,"real-project");Directory.CreateDirectory(workspace);var files=new FileService(workspace,liveStore.Folder);
            using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(10));
            var agent=new ProjectAgent(api,files,(p,_)=>Task.FromResult(p.Tool=="create_file"&&p.Path=="agent-check.txt"),(_,_)=>{});
            var watch=System.Diagnostics.Stopwatch.StartNew();
            var turn=await agent.Run(new(){Project=workspace},"Создай файл agent-check.txt с единственной строкой DIKRI_LOCAL_OK. Затем прочитай его и прикрепи готовый файл к ответу через attach_project_file.","local::"+liveModel,timeout.Token);
            File.WriteAllText(Path.Combine(root,"live-result.json"),JsonSerializer.Serialize(turn));
            Check(turn.Outcome=="completed"&&File.Exists(files.Resolve("agent-check.txt"))&&File.ReadAllText(files.Resolve("agent-check.txt")).Contains("DIKRI_LOCAL_OK")&&turn.Attachments?.Any(file=>file.Name=="agent-check.txt")==true,"real local model creates, reads and attaches a file through Dikri");
            Check(noCloud.Calls==0,"real local agent task makes no cloud request");
            Console.WriteLine("LIVE "+liveModel+" seconds="+watch.Elapsed.TotalSeconds.ToString("F1")+" steps="+turn.Steps?.Count+" profile="+root);
        }
    }
}
