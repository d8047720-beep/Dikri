using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using ListAgent;

sealed class ScenarioTransport(Queue<object> events) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(req.RequestUri!.AbsolutePath.EndsWith("oauth"))
            return new HttpResponseMessage(HttpStatusCode.OK){Content=JsonContent.Create(new{access_token="fixture",expires_at=DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeMilliseconds()})};
        var requestBody=await req.Content!.ReadFromJsonAsync<System.Text.Json.Nodes.JsonObject>(ct);
        if(requestBody?["stream"]==null)
            return new(HttpStatusCode.OK){Content=JsonContent.Create(new{choices=new[]{new{message=new{role="assistant",content="ACTION"}}}})};
        var chunk=JsonSerializer.Serialize(new{choices=new[]{new{delta=events.Dequeue(),finish_reason="stop"}}});
        return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("data: "+chunk+"\n\ndata: [DONE]\n\n")};
    }
}
static class Scenarios
{
    public static async Task Check(FileService files,string storage)
    {
        var store=new Store(storage);store.SetKey(Convert.ToBase64String("fixture:fixture"u8));
        object Call(string name,object arguments)=>new {function_call=new{name,arguments}};
        var create=Call("create_file",new{path="check.py",content="print('LIST_TEST_OK')"});
        var queue=new Queue<object>(new object[]{create,new{content="Отклонено"},create,Call("run_command",new{command="python check.py"}),new{content="Проверено"},Call("create_file",new{path="stop.txt",content="test"})});
        using var api=(GigaClient)Activator.CreateInstance(typeof(GigaClient),BindingFlags.Instance|BindingFlags.NonPublic,null,[store,new ScenarioTransport(queue)],null)!;
        using var stop=new CancellationTokenSource();
        bool accept=false,cancel=false;var output=new StringBuilder();
        var agent=new ProjectAgent(api,files,(p,ct)=>{if(cancel)stop.Cancel();return Task.FromResult(accept);},(e,v)=>{if(e=="output")output.Append(v);});
        var chat=new Conversation();await agent.Run(chat,"Decline","fixture",default);
        if(File.Exists(files.Resolve("check.py")))throw new Exception("Rejected write");
        accept=true;var turn=await agent.Run(chat,"Create and run","fixture",default);
        if(!output.ToString().Contains("LIST_TEST_OK") || !turn.Checkpoint.HasValue)throw new Exception("Command: "+output);
        files.Undo(turn.Checkpoint.Value);cancel=true;
        await agent.Run(chat,"Stop","fixture",stop.Token);
        if(File.Exists(files.Resolve("stop.txt")))throw new Exception("Cancelled write");
        Console.WriteLine("OK decline, create, execute, undo, cancel before write");
    }
}
