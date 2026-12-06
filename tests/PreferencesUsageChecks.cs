using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json.Nodes;
using ListAgent;

sealed class UsageTransport : HttpMessageHandler
{
    public HttpStatusCode BalanceStatus=HttpStatusCode.OK;
    public JsonObject? LastStream;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
    {
        if(request.RequestUri!.AbsolutePath.EndsWith("oauth"))return new(HttpStatusCode.OK) {
            Content=JsonContent.Create(new {access_token="fixture",expires_at=DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeMilliseconds()})};
        if(request.RequestUri.AbsolutePath.EndsWith("balance"))return new(BalanceStatus) {
            Content=JsonContent.Create(new {balance=new[]{new {usage="GigaChat-2",value=12345}}})};
        var body=(await request.Content!.ReadFromJsonAsync<JsonObject>(ct))!;
        if(body["stream"]==null)return new(HttpStatusCode.OK) {Content=JsonContent.Create(new {
            choices=new[]{new{message=new{content="CHAT"}}},usage=new{prompt_tokens=10,completion_tokens=1,total_tokens=11,precached_prompt_tokens=3}})};
        LastStream=body;
        const string chunks="""
            data: {"choices":[{"delta":{"content":"Привет!"}}]}

            data: {"choices":[{"delta":{},"finish_reason":"stop"}],"usage":{"prompt_tokens":20,"completion_tokens":5,"total_tokens":25,"precached_prompt_tokens":7}}

            data: {"usage":{"prompt_tokens":20,"completion_tokens":5,"total_tokens":25,"precached_prompt_tokens":7}}

            data: [DONE]

            """;
        return new(HttpStatusCode.OK){Content=new StringContent(chunks)};
    }
}

static class PreferencesUsageChecks
{
    static void Check(bool value,string label){if(!value)throw new Exception(label);Console.WriteLine("OK "+label);}
    public static async Task Run(bool live)
    {
        var root=Path.GetFullPath("work/preferences-usage-"+Guid.NewGuid().ToString("N"));
        var store=new Store(root);
        Check(store.ReadPreferences()==new AppPreferences(),"new profile uses neutral defaults");
        var preferences=new AppPreferences("Дима","Учусь на программиста","brief","large",true);
        store.SavePreferences(preferences);
        Check(new Store(root).ReadPreferences()==preferences,"profile and interface preferences survive restart");
        foreach(var theme in new[]{"dark","light","green"}) {
            store.SavePreferences(preferences with{Theme=theme});
            Check(new Store(root).ReadPreferences().Theme==theme,"theme survives restart: "+theme);
        }
        File.WriteAllText(Path.Combine(root,"preferences.json"),"{\"DisplayName\":\"Дима\",\"TextSize\":\"large\"}");
        Check(store.ReadPreferences().Theme=="green"&&store.ReadPreferences().DisplayName=="Дима","older profiles retain identity and receive green theme");
        store.SavePreferences(preferences);
        try{store.SavePreferences(preferences with{Theme="unknown"});throw new Exception("Unknown theme accepted");}catch(IOException){}
        try{store.SavePreferences(preferences with{DisplayName=new string('x',61)});throw new Exception("Long name accepted");}catch(IOException){}
        try{store.SavePreferences(preferences with{DisplayName="name\nline"});throw new Exception("Control character accepted");}catch(IOException){}
        Check(store.ReadPreferences()==preferences,"invalid profile cannot replace saved preferences");
        File.WriteAllText(Path.Combine(root,"preferences.json"),"{broken");
        Check(store.ReadPreferences()==new AppPreferences()&&File.ReadAllText(Path.Combine(root,"preferences.json"))=="{broken",
            "corrupt profile falls back without overwriting original");
        store.SetKey(Convert.ToBase64String("fixture:fixture"u8));
        var transport=new UsageTransport();
        using var api=(GigaClient)Activator.CreateInstance(typeof(GigaClient),BindingFlags.Instance|BindingFlags.NonPublic,null,[store,transport],null)!;
        var reply=await new ProjectAgent(api,null,(_,_)=>Task.FromResult(false),(_,_)=>{},preferences:preferences)
            .Run(new(),"Привет","fixture",default);
        var system=transport.LastStream!["messages"]![0]!["content"]!.ToString();
        Check(reply.Answer=="Привет!"&&system.Contains("Дима")&&system.Contains("Предпочитай краткие")&&system.Contains("не меняют разрешения"),
            "saved name and answer style reach assistant as preferences");
        var snapshot=api.Usage.Snapshot();
        Check(snapshot.Days.Sum(x=>x.Requests)==2&&snapshot.Days.Sum(x=>x.BilledTokens)==36&&snapshot.Days.Sum(x=>x.CachedTokens)==10,
            "routing and streaming counted once each; API billed totals preserved without subtracting cache twice");
        Check(new UsageTracker(store).Snapshot().Days.SequenceEqual(snapshot.Days),"usage aggregates survive restart");
        var balance=await api.GetBalance(default);
        Check(balance.Available&&balance.Balances.Single().Remaining==12345&&api.Usage.Snapshot().Days.Sum(x=>x.Requests)==2,
            "balance uses actual provider value and does not add model calls");
        transport.BalanceStatus=HttpStatusCode.Forbidden;
        balance=await api.GetBalance(default);
        Check(!balance.Available&&balance.Balances.Length==0&&!string.IsNullOrEmpty(balance.Note),
            "unsupported balance is unavailable rather than a fabricated zero");
        api.Usage.Record("fixture",null);
        snapshot=api.Usage.Snapshot();
        Check(snapshot.Days.Sum(x=>x.Requests)==3&&snapshot.Days.Sum(x=>x.Reported)==2&&snapshot.Days.Sum(x=>x.BilledTokens)==36,
            "missing usage is marked unreported and never estimated");
        var raw=File.ReadAllText(Path.Combine(root,"usage.json"));
        Check(!raw.Contains("Привет")&&!raw.Contains("Дима")&&!raw.Contains("access_token")&&!raw.Contains("fixture:fixture"),
            "usage file contains no prompts, personal profile or credentials");
        var corrupt=Path.Combine(root,"corrupt");Directory.CreateDirectory(corrupt);File.WriteAllText(Path.Combine(corrupt,"usage.json"),"{broken");
        var broken=new UsageTracker(new Store(corrupt));broken.Record("fixture",null);
        Check(broken.Snapshot().Warning!=null&&File.ReadAllText(Path.Combine(corrupt,"usage.json"))=="{broken",
            "unreadable usage is preserved and reported");
        var blocked=Path.Combine(root,"blocked");Directory.CreateDirectory(Path.Combine(blocked,"usage.json"));
        var tracking=new UsageTracker(new Store(blocked));tracking.Record("fixture",null);
        Check(tracking.Snapshot().Warning!=null&&tracking.Snapshot().Days.Single().Requests==1,"usage persistence error does not lose current session or fail generation");
        if(!live)return;
        using var real=new GigaClient(new Store(Store.DefaultFolder));
        var actual=await real.GetBalance(default);
        Console.WriteLine("Live balance: "+(actual.Available?actual.Balances.Length+" model rows":actual.Note));
        Check(!actual.Available||actual.Balances.All(x=>x.Remaining>=0),"real balance response parsed");
        var before=real.Usage.Snapshot().Days.Sum(x=>x.Reported);
        var model=(await real.GetChatModels(default)).First(x=>x==GigaClient.DefaultModel);
        await real.Stream([new(){["role"]="user",["content"]="Ответь одним словом: ОК"}],[],model,_=>{},default);
        Check(real.Usage.Snapshot().Days.Sum(x=>x.Reported)==before+1,"real streaming usage reaches persistent counters");
    }
}
