using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using ListAgent;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

// Isolated native shell checks: no credentials, provider calls or real user profile.
static class Program
{
    [STAThread] static int Main()
    {
        var root=Path.GetFullPath("work/interface-check-"+Guid.NewGuid().ToString("N"));
        var store=new Store(root);store.SavePreferences(new AppPreferences(DisplayName:"Дима"));store.SaveModes(new SessionModes(Active:"code"));
        var first=new Conversation{Name="План на неделю",Turns=[new("Составь план","План готов.",[])]};
        var pptx=PresentationFile.Create("Гражданские БПЛА.pptx","Гражданские БПЛА","[{\"title\":\"Гражданские БПЛА\",\"body\":\"Применение в сельском хозяйстве, строительстве и доставке.\"}]");
        var html=new FileAttachment(Guid.NewGuid(),"Обзор.html","<!doctype html><meta charset=utf-8><h1>Гражданские технологии</h1>");
        var notes=new FileAttachment(Guid.NewGuid(),"Материал для выступления.md","Беспилотные системы помогают собирать данные, обследовать объекты и доставлять грузы.");
        var current=new Conversation{Name="Презентация о БПЛА",Turns=[new("Сделай презентацию про гражданские БПЛА","## Презентация готова\n\nПодготовил презентацию, краткий обзор и материал для выступления. Файлы можно открыть, сохранить или доработать вместе.",[],"local::qwen3-1.7b"){Attachments=[pptx,html,notes]}]};
        foreach(var chat in new[]{first,current})store.Save(chat);
        File.SetLastWriteTimeUtc(Path.Combine(root,"chats",current.Id+".json"),DateTime.UtcNow.AddMinutes(1));
        var app=new Application();var window=new StudioWindow(store){Opacity=0,ShowActivated=false,ShowInTaskbar=false,Width=1360,Height=900};
        var web=(WebView2)window.Content;int result=1;
        window.ContentRendered+=async(_,_)=>{
            try {
                for(int i=0;i<200;i++){if(web.CoreWebView2!=null&&await web.CoreWebView2.ExecuteScriptAsync("typeof S!=='undefined'&&S.turns?.length===1&&typeof applyTheme==='function'")=="true")break;await Task.Delay(60);}
                var core=web.CoreWebView2??throw new Exception("WebView missing");
                Task<string> JS(string script)=>core.ExecuteScriptAsync(script);
                async Task Check(string condition,string label){for(int i=0;i<100;i++){if(await JS(condition)=="true"){Console.WriteLine("OK "+label);return;}await Task.Delay(60);}throw new Exception(label+" "+await JS("document.body.innerText.slice(-400)"));}
                await JS("window.uiErrors=[];addEventListener('error',e=>uiErrors.push(e.message));addEventListener('unhandledrejection',e=>uiErrors.push(String(e.reason)))");
                await Check("document.documentElement.dataset.theme==='green'&&document.querySelectorAll('.result-tile').length===3&&!document.querySelector('#results').hidden","three real attachment cards and green profile load");
                await JS("openSettings('appearance');document.querySelector('.theme-option[data-theme=light]').click()");
                await Check("document.documentElement.dataset.theme==='light'&&S.preferences.theme==='green'","theme can be previewed before saving");
                await JS("closeModal()");await Check("!document.querySelector('#modal').open&&document.documentElement.dataset.theme==='green'","closing without saving restores the selected theme");
                await JS("window.editorReady=false;monacoReady().then(()=>editorReady=true)");await Check("editorReady","editor starts with the shared palette");
                await JS("window.nativeRpc=rpc;window.attachmentCalls=[];rpc=(method,args)=>{if(method==='saveAttachment'||method==='openAttachment'){attachmentCalls.push({method,id:args.id});return Promise.resolve(true);}return nativeRpc(method,args)};document.querySelector('.result-cover').click();[...document.querySelectorAll('.result-bottom button')].find(b=>b.textContent==='Сохранить').click()");
                await Check("attachmentCalls.length===2&&attachmentCalls[0].method==='openAttachment'&&attachmentCalls[1].method==='saveAttachment'&&attachmentCalls[0].id===S.turns[0].attachments[0].id","result actions use the correct attachment ID and creation order");
                await JS("rpc=nativeRpc;document.querySelector('#resultsToggle').click()");await Check("document.querySelector('#resultFiles').hidden&&document.querySelector('#resultsToggle').getAttribute('aria-expanded')==='false'","gallery can collapse without losing files");
                await JS("document.querySelector('#resultsToggle').click()");
                foreach(string theme in new[]{"dark","light","green"}) {
                    await JS("openSettings('appearance');document.querySelector('.theme-option[data-theme="+theme+"]').click();document.querySelector('#settingsSave').click()");
                    await Check("S.preferences.theme==='"+theme+"'&&document.querySelector('.settings-feedback').textContent==='Сохранено'","theme saved: "+theme);
                    if(new Store(root).ReadPreferences().Theme!=theme)throw new Exception("Theme was not persisted");
                    await JS("closeModal()");await Check("!document.querySelector('#modal').open","settings closes");
                    await core.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride",JsonSerializer.Serialize(new{width=1360,height=860,deviceScaleFactor=1,mobile=false}));
                    await JS("document.querySelector('#toast').hidden=true");await Task.Delay(220);
                    await Check("(()=>{const b=document.querySelector('#send').getBoundingClientRect(),r=document.querySelector('#resultFiles').getBoundingClientRect();return b.bottom<=innerHeight&&b.right<=innerWidth&&r.bottom<document.querySelector('#dock').getBoundingClientRect().top&&document.documentElement.scrollWidth===innerWidth})()","gallery and composer fit: "+theme);
                    await Check("terminalTheme().background===editorColors().background&&document.querySelector('#workspace').getBoundingClientRect().left>100","shared editor and terminal theme: "+theme);
                    var shot=await core.CallDevToolsProtocolMethodAsync("Page.captureScreenshot","{\"format\":\"png\"}");
                    Directory.CreateDirectory("outputs/design-15");File.WriteAllBytes("outputs/design-15/"+theme+".png",Convert.FromBase64String(JsonNode.Parse(shot)!["data"]!.GetValue<string>()));
                }
                await JS("document.querySelector('#toast').hidden=true;openSettings('appearance')");await Task.Delay(220);
                var settings=await core.CallDevToolsProtocolMethodAsync("Page.captureScreenshot","{\"format\":\"png\"}");File.WriteAllBytes("outputs/design-15/settings.png",Convert.FromBase64String(JsonNode.Parse(settings)!["data"]!.GetValue<string>()));
                await JS("closeModal()");await Check("!document.querySelector('#modal').open","settings closes before navigation");
                await JS("window.switched=false;switchChat("+JsonSerializer.Serialize(first.Id.ToString())+").then(()=>switched=true)");
                await Check("switched&&document.querySelector('#results').hidden&&document.querySelectorAll('.result-tile').length===0","chat switch clears unrelated file results");
                await JS("window.switched=false;switchChat("+JsonSerializer.Serialize(current.Id.ToString())+").then(()=>switched=true)");
                await Check("switched&&document.querySelectorAll('.result-tile').length===3","returning to a chat restores its files");
                await JS("S.turns[0].attachments.push({...S.turns[0].attachments[1],id:'overflow1',name:'Очень длинное имя файла для проверки переноса строки и карточки.html'},{...S.turns[0].attachments[1],id:'overflow2',name:'<img src=x onerror=alert(1)>.html'});renderResults()");
                foreach(var size in new[]{(1000,700),(800,650),(650,450)}) {
                    await core.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride",JsonSerializer.Serialize(new{width=size.Item1,height=size.Item2,deviceScaleFactor=1,mobile=false}));await Task.Delay(200);
                    await Check("(()=>{const b=document.querySelector('#send').getBoundingClientRect();return b.bottom<=innerHeight&&b.right<=innerWidth&&b.top>0&&document.documentElement.scrollWidth===innerWidth&&document.querySelector('#resultFiles').scrollWidth>document.querySelector('#resultFiles').clientWidth})()","responsive controls and scrollable files: "+size);
                }
                await Check("document.querySelectorAll('.result-name img').length===0&&uiErrors.length===0","file names remain text and no UI errors were raised");
                await JS("actions.sidebar()");await Task.Delay(200);await Check("document.querySelector('#side').getBoundingClientRect().left===0&&document.querySelector('#sideProfile').getBoundingClientRect().bottom<=innerHeight","compact sidebar keeps profile reachable");
                await JS("openSettings('appearance')");await Task.Delay(200);
                await Check("(()=>{const b=document.querySelector('#settingsSave').getBoundingClientRect();return b.bottom<=innerHeight&&b.top>0&&document.querySelector('.settings-pane').scrollHeight>document.querySelector('.settings-pane').clientHeight})()","compact settings scroll while Save stays visible");
                await JS("closeModal()");await Check("!document.querySelector('#modal').open","compact settings close");
                var loaded=new TaskCompletionSource();
                core.NavigationCompleted+=(_,e)=>{if(e.IsSuccess)loaded.TrySetResult();};core.Reload();
                await loaded.Task.WaitAsync(TimeSpan.FromSeconds(15));
                await Check("typeof S!=='undefined'&&S.preferences?.theme==='green'&&document.documentElement.dataset.theme==='green'&&document.querySelectorAll('.result-tile').length===3","saved theme and durable files survive a full UI reload");
                await core.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride",JsonSerializer.Serialize(new{width=1360,height=860,deviceScaleFactor=1,mobile=false}));
                typeof(StudioWindow).GetField("models",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.SetValue(window,new[]{"GigaChat-3-Lightning","GigaChat-3-Ultra","local::qwen3-1.7b","local::qwen3-14b"});
                var fixtureProject=Path.GetFullPath("work/code-project-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(fixtureProject);File.WriteAllText(Path.Combine(fixtureProject,"main.js"),"console.log('kept');");
                var nativeChat=(Conversation)typeof(StudioWindow).GetField("chat",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(window)!;nativeChat.Project=fixtureProject;store.Save(nativeChat);
                typeof(StudioWindow).GetMethod("Attach",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.Invoke(window,[fixtureProject]);
                var keptProject=typeof(StudioWindow).GetField("project",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(window);
                await JS("window.codeReady=false;rpc('state').then(async value=>{await state(value);await openFile('main.js');codeReady=true})");await Check("codeReady&&docs.has('main.js')","Code fixture opens a real project file");
                await JS("catalog=['GigaChat-3-Lightning','GigaChat-3-Ultra','local::qwen3-1.7b','local::qwen3-14b'];fill('CODE_DRAFT');window.modeReady=false;setExperience('chat').then(()=>modeReady=true)");
                await Check("modeReady&&S.experience==='chat'&&document.querySelector('#mode').hidden&&document.querySelector('#results').hidden&&document.querySelectorAll('#history .history-row').length===0","chat mode has its own history and simple controls");
                if(!ReferenceEquals(keptProject,typeof(StudioWindow).GetField("project",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(window)))throw new Exception("Code workspace was discarded");
                await Check("docs.has('main.js')&&S.project===null","ordinary chat preserves the Code editor without exposing its project context");
                await Check("S.model==='GigaChat-3-Lightning'","chat defaults to the fast model in the actual catalog");
                await JS("window.nativeGuard='';rpc('list',{path:''}).then(()=>nativeGuard='allowed',error=>nativeGuard=error.message)");
                await Check("nativeGuard.includes('Dikri Code')","native endpoint blocks project tools in ordinary chat");
                await JS("window.modelSaved=false;rpc('model',{model:'local::qwen3-1.7b'}).then(model=>{S.model=model;modelSaved=true});fill('CHAT_DRAFT')");await Check("modelSaved","chat model selected independently");
                await JS("window.modeReady=false;setExperience('code').then(()=>modeReady=true)");
                await Check("modeReady&&S.experience==='code'&&document.querySelector('#prompt').value==='CODE_DRAFT'&&document.querySelectorAll('.result-tile').length===3&&S.model==='GigaChat-3-Ultra'","Code restores its task, draft, real files and quality model");
                await Check("docs.has('main.js')&&S.project!==null&&editor.getValue().includes('kept')","returning to Code preserves the open editor buffer");
                await JS("window.modelSaved=false;rpc('model',{model:'local::qwen3-14b'}).then(model=>{S.model=model;modelSaved=true})");await Check("modelSaved","Code model selected independently");
                await JS("window.modeReady=false;setExperience('chat').then(()=>modeReady=true)");
                await Check("modeReady&&document.querySelector('#prompt').value==='CHAT_DRAFT'&&S.model==='local::qwen3-1.7b'","switching preserves the ordinary chat draft and model");
                await JS("fill('');document.querySelector('#toast').hidden=true");await Task.Delay(250);
                var chatShot=await core.CallDevToolsProtocolMethodAsync("Page.captureScreenshot","{\"format\":\"png\"}");File.WriteAllBytes("outputs/design-15/dikri-chat.png",Convert.FromBase64String(JsonNode.Parse(chatShot)!["data"]!.GetValue<string>()));
                await JS("busy=true;updateControls()");await Check("[...document.querySelectorAll('[data-experience]')].every(button=>button.disabled)","switch is disabled while a response is active");await JS("busy=false;updateControls()");
                using(var locked=File.Open(Path.Combine(root,"modes.json"),FileMode.Open,FileAccess.Read,FileShare.Read)) {
                    await JS("window.failedSwitch=false;rpc('experience',{experience:'code'}).then(()=>failedSwitch='changed',()=>failedSwitch=true)");
                    await Check("failedSwitch===true","a locked mode file reports the save failure");
                    if(((Conversation)typeof(StudioWindow).GetField("chat",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(window)!).Experience!="chat")throw new Exception("Failed persistence changed the native conversation");
                }
                var choices=new Store(root).ReadModes();if(choices.ChatModel!="local::qwen3-1.7b"||choices.CodeModel!="local::qwen3-14b")throw new Exception("Model choices were mixed");
                result=0;
            }catch(Exception ex){Console.Error.WriteLine(ex);}
            finally{window.Close();app.Shutdown(result);}
        };
        window.Show();app.Run();return result;
    }
}
