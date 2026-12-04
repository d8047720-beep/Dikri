using ListAgent;
using System.IO;
using System.Net;
using System.Reflection;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

sealed class RateLimitTransport:HttpMessageHandler
{
    public int RoutingCalls,StreamingCalls;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
    {
        if(request.RequestUri!.AbsolutePath.EndsWith("oauth"))return new(HttpStatusCode.OK){Content=JsonContent.Create(new{access_token="fixture",expires_at=DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeMilliseconds()})};
        var body=await request.Content!.ReadFromJsonAsync<JsonObject>(ct);
        bool stream=body?["stream"]!=null;
        int calls=stream?++StreamingCalls:++RoutingCalls;
        if(calls==1){var limited=new HttpResponseMessage(HttpStatusCode.TooManyRequests);limited.Headers.RetryAfter=new(TimeSpan.Zero);return limited;}
        return stream?new(HttpStatusCode.OK){Content=new StringContent("data: {\"choices\":[{\"delta\":{\"content\":\"OK\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n")}
            :new(HttpStatusCode.OK){Content=JsonContent.Create(new{choices=new[]{new{message=new{content="CHAT"}}}})};
    }
}

static class SafetyChecks
{
    public static async Task Run()
    {
        void Check(bool condition,string message){if(!condition)throw new Exception(message);Console.WriteLine("OK "+message);}
        var root=Path.GetFullPath("work/safety-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var store=new Store(Path.Combine(root,"profile"));store.SetKey(Convert.ToBase64String("fixture:fixture"u8));
        var files=new FileService(root,store.Folder);int approvals=0,workspaces=0;
        object Call(string name,object arguments)=>new {function_call=new{name,arguments}};
        async Task<Turn> Run(AgentOptions options,params object[] events){
            using var api=(GigaClient)Activator.CreateInstance(typeof(GigaClient),BindingFlags.Instance|BindingFlags.NonPublic,null,[store,new ScenarioTransport(new(events))],null)!;
            return await new ProjectAgent(api,null,(_,_)=>{approvals++;return Task.FromResult(true);},(_,_)=>{},ensureWorkspace:()=>{workspaces++;return files;},options:options).Run(new(),"Выполни задачу","fixture",default);
        }
        var readOnly=new AgentOptions("readonly");
        var denied=await Run(readOnly,Call("create_file",new{path="blocked.txt",content="no"}),Call("run_command",new{command="Set-Content blocked.txt no"}),Call("attach_file",new{name="blocked.txt",content="no"}),new{content="Режим только чтения"});
        Check(approvals==0&&workspaces==0&&!File.Exists(Path.Combine(root,"blocked.txt"))&&denied.Attachments?.Count==0,"read-only rejects writes, shell and attachments before approval or workspace creation");
        var disabled=await Run(new("approval",false,false,false),Call("generate_image",new{prompt="test"}),Call("read_url",new{url="https://example.com"}),Call("run_command",new{command="echo forbidden"}),new{content="Отключено"});
        Check(disabled.Steps?.All(step=>!step.Success)==true&&approvals==0,"disabled extensions cannot execute even if model fabricates a call");
        var repeated=await Run(new(),Call("unknown",new{}),Call("unknown",new{}),Call("unknown",new{}));
        Check(repeated.Outcome=="limited"&&repeated.Steps?.Count==2&&workspaces==0,"repeated calls stop and unknown tools do not create workspace");
        var failed=await Run(new(),Call("unknown1",new{}),Call("unknown2",new{}),Call("unknown3",new{}),Call("unknown4",new{}));
        Check(failed.Outcome=="failed","four consecutive tool errors pause task");
        store.SaveOptions(readOnly);Check(store.ReadOptions().Mode=="readonly","permissions persist");
        File.WriteAllText(Path.Combine(store.Folder,"options.json"),"broken");Check(store.ReadOptions()==new AgentOptions("readonly",false,false,false),"corrupt settings fail closed");
        store.Save(new Conversation{Name="Working chat"});
        var broken=Path.Combine(store.Folder,"chats","broken.json");File.WriteAllText(broken,"{ broken");
        Check(store.LoadChats().Count==1&&store.Warnings.Count>0&&File.ReadAllText(broken)=="{ broken","corrupt chat does not block other chats or overwrite source");
        foreach(var url in new[]{"http://example.com","https://127.0.0.1","https://169.254.169.254","https://localhost","https://192.168.1.1","https://user:pass@example.com","https://example.com:8443","file:///C:/Windows"}){
            bool blocked=false;try{WebReader.ValidateUrl(url);}catch(IOException){blocked=true;}Check(blocked,"web URL blocked: "+url.Split('@').Last());
        }
        foreach(var ip in new[]{"::1","::ffff:127.0.0.1","fd00::1","fe80::1","100.64.0.1","198.18.0.1","224.0.0.1","2001:db8::1"})Check(!WebReader.IsPublic(IPAddress.Parse(ip)),"web IP blocked: "+ip);
        Check(WebReader.IsPublic(IPAddress.Parse("1.1.1.1"))&&WebReader.ValidateUrl("https://example.com/").Host=="example.com","public destinations accepted");
        var extracted=WebReader.ExtractText("<script>steal()</script><style>hidden</style><p>Hello &amp; world</p>");
        Check(extracted=="Hello & world","page extraction strips executable markup");
        var history=new Conversation();for(int i=0;i<8;i++)history.Turns.Add(new(new string('Q',100000),new string('A',100000),[]));
        var context=ConversationContext.Build(history).ToArray();Check(context.Length%2==0&&context.Sum(node=>node["content"]!.ToString().Length)<=28000,"long history stays within context budget and preserves pairs");
        using var canceled=new CancellationTokenSource();canceled.Cancel();
        using var cancelApi=(GigaClient)Activator.CreateInstance(typeof(GigaClient),BindingFlags.Instance|BindingFlags.NonPublic,null,[store,new ScenarioTransport(new())],null)!;
        var stopped=await new ProjectAgent(cancelApi,null,(_,_)=>Task.FromResult(true),(_,_)=>{}).Run(new(),"stop","fixture",canceled.Token);
        Check(stopped.Outcome=="canceled","cancel during routing is saved as canceled turn");
        var rateTransport=new RateLimitTransport();
        using var rateApi=(GigaClient)Activator.CreateInstance(typeof(GigaClient),BindingFlags.Instance|BindingFlags.NonPublic,null,[store,rateTransport],null)!;
        var routed=await rateApi.ClassifyRequest(new(),"Привет","fixture",default);
        var streamed=await rateApi.Stream([new(){["role"]="user",["content"]="Привет"}],[],"fixture",_=>{},default);
        Check(routed==RequestIntent.Conversation&&streamed["content"]!.ToString()=="OK"&&rateTransport.RoutingCalls==2&&rateTransport.StreamingCalls==2,"HTTP 429 retries routing and streaming with bounded Retry-After");
    }
}
