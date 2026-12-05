using System.IO;
using System.Reflection;
using ListAgent;

sealed class FixtureApplications : IApplicationLauncher
{
    public InstalledApplication[] Entries=[];
    public int Searches,Launches;
    public bool Fail,Visible;
    public Task<ApplicationMatches> Find(string query,CancellationToken ct){ct.ThrowIfCancellationRequested();Searches++;return Task.FromResult(WindowsApplications.Match(Entries,query));}
    public Task<InstalledApplication> Resolve(string id,CancellationToken ct){ct.ThrowIfCancellationRequested();return Task.FromResult(Entries.SingleOrDefault(a=>a.Id==id)??throw new IOException("Unknown application id"));}
    public Task<ApplicationLaunchResult> Launch(InstalledApplication app,CancellationToken ct){ct.ThrowIfCancellationRequested();Launches++;if(Fail)throw new IOException("Запуск не удался");return Task.FromResult(new ApplicationLaunchResult(app.Name,true,Visible,Visible?"Открыто окно «"+app.Name+"».":"Windows приняла запрос запуска «"+app.Name+"». Появление окна пока не подтверждено."));}
}

static class ApplicationChecks
{
    public static async Task Run(bool inventory=false,string? nativeFixture=null)
    {
        void Check(bool condition,string name){if(!condition)throw new Exception(name);Console.WriteLine("OK "+name);}
        InstalledApplication App(string id,string name)=>new(id,name,"fixture.exe","exe","Fixture");
        var catalog=new[]{App("telegram","Telegram Desktop"),App("obs","OBS Studio"),App("editor","Unusual Editor"),App("one","Acme Writer"),App("two","Acme Reader"),App("notepad","Блокнот"),App("chat","ChatGPT")};
        Check(WindowsApplications.Match(catalog,"тг").Matches.Single().Id=="telegram"&&WindowsApplications.Match(catalog,"обс").Matches.Single().Id=="obs","common shorthand resolves through the generic catalog");
        Check(WindowsApplications.Match(catalog,"unusual").Matches.Single().Id=="editor"&&WindowsApplications.Match(catalog,"ue").Matches.Single().Id=="editor","arbitrary installed names and initials work without app-specific launch code");
        Check(WindowsApplications.Match(catalog,"блокнот").Matches.Single().Id=="notepad","localized names remain searchable alongside aliases");
        Check(WindowsApplications.Match(catalog,"acme").Matches.Length==2&&WindowsApplications.Match(catalog,"absent").Matches.Length==0,"ambiguous and missing apps are distinct");
        var many=Enumerable.Range(1,30).Select(i=>App(i.ToString(),"Editor "+i));
        Check(WindowsApplications.Match(many,"editor") is {Truncated:true,Matches.Length:20},"catalog results are bounded and report truncation");
        Check(ApplicationRequests.Query("открой тг")=="тг"&&ApplicationRequests.Query("запусти Unusual Editor")=="Unusual Editor","standalone launch requests resolve before model routing");
        foreach(var request in new[]{"открой папку долги","открой index.html","открой https://example.com","открой powershell","открой ее","открой OBS и создай файл","открой OBS; calc"})
            Check(ApplicationRequests.Query(request)==null,"other actions retain their own route: "+request);
        Check(new AgentOptions("readonly").Permits("find_applications")&&!new AgentOptions("readonly").Permits("open_application")&&!new AgentOptions(Commands:false).Permits("open_application"),"read-only and disabled command permissions block launches");

        var root=Path.GetFullPath("work/application-checks-"+Guid.NewGuid().ToString("N"));
        var store=new Store(root);store.SetKey(Convert.ToBase64String("fixture:fixture"u8));
        async Task<(Turn Turn,FixtureApplications Apps,int Approvals)> Run(string question,bool accept=true,AgentOptions? options=null,InstalledApplication[]? entries=null,bool failure=false,bool visible=false,Queue<object>? events=null,CancellationToken ct=default,Conversation? history=null){
            var apps=new FixtureApplications{Entries=entries??catalog,Fail=failure,Visible=visible};int approvals=0;
            using var api=(GigaClient)Activator.CreateInstance(typeof(GigaClient),BindingFlags.Instance|BindingFlags.NonPublic,null,[store,new ScenarioTransport(events??new())],null)!;
            var agent=new ProjectAgent(api,null,(proposal,token)=>{approvals++;Check(proposal.Tool=="open_application"&&proposal.After.Contains("fixture.exe"),"approval names the real application target");return Task.FromResult(accept);},(_,_)=>{},options:options,applications:apps,
                ensureWorkspace:()=>throw new Exception("App launch must not create a workspace"));
            var turn=await agent.Run(history??new(),question,"fixture",ct);return(turn,apps,approvals);
        }
        var launch=await Run("открой тг");
        Check(launch.Apps.Launches==1&&launch.Approvals==1&&launch.Turn.Steps?.Last().Tool=="open_application"&&launch.Turn.Answer.Contains("не подтверждено"),"launch works without project or model response and never invents a visible window");
        var visible=await Run("запусти Unusual Editor",visible:true);
        Check(visible.Turn.Answer=="Открыто окно «Unusual Editor».","verified receipt is the answer for any installed program");
        var ambiguous=await Run("открой Acme");
        Check(ambiguous.Apps.Launches==0&&ambiguous.Approvals==0&&ambiguous.Turn.Answer.Contains("Acme Reader")&&ambiguous.Turn.Answer.Contains("Acme Writer"),"ambiguous requests ask which app without launching anything");
        var history=new Conversation();history.Turns.Add(ambiguous.Turn);
        var selected=await Run("вторую",history:history,visible:true);
        Check(selected.Apps.Launches==1&&selected.Turn.Answer.Contains("Acme Writer"),"numbered follow-up selects the catalog entry from the preceding turn");
        Check(ApplicationRequests.Selection(history,"30")==null&&ApplicationRequests.Selection(history,"ничего не надо")==null,"out-of-range selections and cancellations cannot launch an app");
        var toolHistory=new Conversation();toolHistory.Turns.Add(new("Найди программы","Какую открыть?",[]){Steps=[new("find_applications","","{\"matches\":[{\"id\":\"editor\"}]}")]});
        Check(ApplicationRequests.Selection(toolHistory,"первую")=="editor","selection also works after a model-driven catalog lookup");
        var missing=await Run("открой absent");
        Check(missing.Apps.Launches==0&&missing.Turn.Outcome=="failed"&&!missing.Turn.Answer.Contains("не установлена"),"missing catalog result does not claim an app is uninstalled");
        var declined=await Run("открой тг",accept:false);
        Check(declined.Apps.Launches==0&&declined.Turn.Outcome=="failed"&&declined.Turn.Answer.Contains("отклонён"),"declined launch never executes");
        var failed=await Run("открой тг",failure:true);
        Check(failed.Turn.Outcome=="failed"&&failed.Turn.Answer.Contains("не удался"),"launch failures never become success claims");
        var disabled=await Run("открой тг",options:new(Commands:false));
        Check(disabled.Apps.Launches==0&&disabled.Approvals==0&&disabled.Turn.Outcome=="failed","disabled app launching stops before approval");
        using var canceled=new CancellationTokenSource();canceled.Cancel();
        var stopped=await Run("открой тг",ct:canceled.Token);
        Check(stopped.Apps.Launches==0&&stopped.Turn.Outcome=="canceled","canceled request cannot launch an app");

        var tools=await Run("Найди программу и запусти её",events:new([
            new{function_call=new{name="find_applications",arguments=new{query="Unusual Editor"}}},
            new{function_call=new{name="open_application",arguments=new{id="editor"}}},
            new{content="Я не могу открывать программы на вашем компьютере"}]));
        Check(tools.Apps.Launches==1&&tools.Turn.Answer.Contains("Windows приняла")&&!tools.Turn.Answer.Contains("не могу"),"model tool calls use real receipts even after a fabricated refusal");
        var forged=await Run("Выполни задачу",events:new([
            new{function_call=new{name="open_application",arguments=new{id="invented"}}},new{content="Готово, открыто"}]));
        Check(forged.Apps.Launches==0&&forged.Approvals==0&&forged.Turn.Outcome=="failed","invented app IDs cannot launch arbitrary commands");

        if(inventory){
            var actual=new WindowsApplications();
            var list=await actual.Find("",default);Check(list.Matches.Length>0,"real Windows application catalog is readable");
            foreach(var name in new[]{"тг","обс","Visual Studio","chrome"}){
                var found=await actual.Find(name,default);
                Console.WriteLine("CATALOG "+name+": "+string.Join(", ",found.Matches.Select(app=>app.Name+" ["+app.Source+"]"+(app.Id==found.PreferredId?" (preferred)":""))));
            }
            bool rejected=false;try{await actual.Resolve("invented",default);}catch(IOException){rejected=true;}Check(rejected,"real catalog rejects unknown IDs");
            if(nativeFixture!=null){
                string marker=Path.Combine(root,"launched.txt");Environment.SetEnvironmentVariable("DIKRI_LAUNCH_MARKER",marker);
                try{
                    var fixture=(await actual.Find(Path.GetFullPath(nativeFixture),default)).Matches.Single();
                    var receipt=await actual.Launch(fixture,default);
                    for(int i=0;i<20&&!File.Exists(marker);i++)await Task.Delay(100);
                    Check(receipt.Requested&&!receipt.WindowVerified&&File.Exists(marker),"real native launch executes a windowless fixture and reports only a launch request");
                }finally{Environment.SetEnvironmentVariable("DIKRI_LAUNCH_MARKER",null);}
            }
        }
    }
}
