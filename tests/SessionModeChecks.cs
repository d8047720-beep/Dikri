using System.IO;
using System.Reflection;
using System.Text.Json;
using ListAgent;

static class SessionModeChecks
{
    static void Check(bool value,string label){if(!value)throw new Exception(label);Console.WriteLine("OK "+label);}
    public static async Task Run()
    {
        var root=Path.GetFullPath("work/session-modes-"+Guid.NewGuid().ToString("N"));var store=new Store(root);
        Check(store.ReadModes()==new SessionModes(),"a fresh profile starts in the ordinary chat");
        var modes=new SessionModes("chat","fixture-fast","fixture-code");store.SaveModes(modes);
        Check(new Store(root).ReadModes()==modes,"separate model choices and active mode survive restart");
        try{store.SaveModes(modes with{Active="unknown"});throw new Exception("Invalid mode accepted");}catch(IOException){}
        Check(store.ReadModes()==modes,"invalid mode cannot overwrite saved choices");
        var identity=Guid.NewGuid();store.SaveModes(modes.WithChat("chat",identity));
        Check(new Store(root).ReadModes().ChatId==identity,"unsent chat identity survives restart so its local draft can be restored");
        File.WriteAllText(Path.Combine(root,"modes.json"),"{broken");var damaged=new Store(root);
        Check(damaged.ReadModes()==new SessionModes()&&!damaged.CanRememberModes&&File.ReadAllText(Path.Combine(root,"modes.json"))=="{broken","damaged mode preferences are preserved and startup cannot overwrite them");
        store.SaveModes(modes.WithChat("chat",identity));
        var legacy=new Conversation{Name="Legacy agent",Turns=[new("old","answer",[])]};store.Save(legacy);
        var path=Path.Combine(root,"chats",legacy.Id+".json");File.WriteAllText(path,File.ReadAllText(path).Replace("\"Experience\":\"code\",",""));
        Check(store.LoadChats().Single().Experience=="code","legacy conversations remain in Code with their contents");
        string[] catalog=["GigaChat-3-Ultra","GigaChat-3-Lightning","local::qwen3-1.7b","local::qwen3-14b"];
        Check(SessionModes.Recommend(catalog,"chat","")=="GigaChat-3-Lightning","chat recommends a fast model from the real catalog");
        Check(SessionModes.Recommend(catalog,"code","")=="GigaChat-3-Ultra","Code recommends the strongest configured cloud tier");
        Check(SessionModes.Recommend(catalog.Skip(2),"chat","")==catalog[2]&&SessionModes.Recommend(catalog.Skip(2),"code","")==catalog[3],"local-only defaults favor small chat and larger Code models");
        store.SetKey(Convert.ToBase64String("fixture:fixture"u8));
        var transport=new DialogueTransport("ACTION","Ответ по теме");
        using var api=(GigaClient)Activator.CreateInstance(typeof(GigaClient),BindingFlags.Instance|BindingFlags.NonPublic,null,[store,transport],null)!;
        var tokens=new List<string>();var chat=new Conversation{Experience="chat",Turns=[new("Как тебя зовут?","Dikri",[])]};
        var turn=await new ChatSession(api,new(),(name,value)=>{Check(name=="token","chat emits text only");tokens.Add((string)value);}).Run(chat,"Привет",catalog[1],default);
        Check(transport.Requests.Count==1&&transport.Requests.Single()["stream"]!.GetValue<bool>(),"ordinary chat makes exactly one streaming request without classification");
        var request=transport.Requests.Single();
        Check(request["functions"]!.AsArray().Count==0&&request["function_call"]!.ToString()=="none","ordinary chat has no executable tools");
        Check(request["model"]!.ToString()==catalog[1]&&request["max_tokens"]!.GetValue<int>()==1536,"chat uses its chosen model and bounded reply budget");
        Check(turn.Answer=="Ответ по теме"&&turn.Actions.Length==0&&(turn.Steps?.Count??0)==0&&tokens.Count==1,"chat returns the model response and never invents agent actions");
        Check(request["messages"]!.AsArray().Any(node=>node?["content"]?.ToString()=="Dikri"),"chat history is retained in the fast path");
        Check(!Directory.Exists(Path.Combine(root,"project")),"chat does not create a workspace");
    }
}
