using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ListAgent;

public sealed class LocalInferenceClient : IDisposable
{
    public const string Prefix="local::";
    readonly Store store;
    readonly UsageTracker usage;
    readonly HttpClient http;
    readonly SemaphoreSlim startup=new(1,1);
    public LocalProviderSettings Settings {get;private set;}
    public LocalModelInfo[] Models {get;private set;}=[];
    public string? Notice {get;private set;}
    public Action<string>? Status {get;set;}
    public static bool IsLocal(string model)=>model.StartsWith(Prefix,StringComparison.Ordinal);
    static string Key(string model)=>IsLocal(model)&&model.Length>Prefix.Length?model[Prefix.Length..]:throw new IOException("Неизвестная локальная модель.");
    public LocalInferenceClient(Store store,UsageTracker usage,HttpMessageHandler? transport=null)
    {
        this.store=store;this.usage=usage;Settings=LocalProviderSettings.Read(store);
        http=new(transport??new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){Timeout=Timeout.InfiniteTimeSpan,MaxResponseContentBufferSize=4*1024*1024};
        try{
            var path=Path.Combine(store.Folder,"local-models.json");
            if(File.Exists(path)&&new FileInfo(path).Length<256000){
                var models=JsonSerializer.Deserialize<LocalModelInfo[]>(File.ReadAllBytes(path))??[];
                Models=models.Where(Valid).Take(200).Select(m=>m with{Loaded=false}).ToArray();
            }
        }catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException){}
    }
    static bool Valid(LocalModelInfo model)=>model!=null&&!string.IsNullOrWhiteSpace(model.Key)&&model.Key.Length<=240&&!model.Key.Any(char.IsControl)&&model.Name is {Length:>0 and <=240}&&model.SizeBytes>=0;
    static JsonNode? First(JsonNode? node)=>node is JsonArray {Count:>0} array?array[0]:null;
    public void Configure(LocalProviderSettings settings){settings.Save(store);Settings=settings;Models=[];Notice=null;}
    HttpRequestMessage Request(string path,object? body=null)=>new(body==null?HttpMethod.Get:HttpMethod.Post,new Uri(Settings.BaseUri(),path)){Content=body==null?null:JsonContent.Create(body)};
    static void Check(HttpResponseMessage response){
        if(response.IsSuccessStatusCode)return;
        throw new IOException((int)response.StatusCode switch{
            401 or 403=>"Локальный сервер требует авторизацию. Проверь настройки API Bionic.",
            400 or 413 or 422=>"Локальная модель не приняла запрос. Возможно, переполнен контекст: попробуй новый чат или увеличь контекст модели в Bionic.",
            404=>"Локальная модель или API не найдены. Обнови список моделей и проверь адрес сервера.",
            _=>"Ошибка локального движка (HTTP "+(int)response.StatusCode+"). Проверь свободную память и состояние Bionic."
        });
    }
    async Task<JsonObject> Json(string path,object? body,CancellationToken ct){
        using var request=Request(path,body);using var response=await http.SendAsync(request,ct);Check(response);
        return await response.Content.ReadFromJsonAsync<JsonObject>(ct)??throw new IOException("Локальный сервер вернул пустой ответ.");
    }
    public async Task<LocalModelInfo[]> Discover(CancellationToken ct,bool start=false)
    {
        if(!Settings.Enabled)return [];
        try{
            if(start)await EnsureReady(ct);
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(4));
            using var request=Request("api/v1/models");using var response=await http.SendAsync(request,timeout.Token);
            var data=response.StatusCode==HttpStatusCode.NotFound?await Json("v1/models",null,timeout.Token):await Read(response,timeout.Token);
            var models=new List<LocalModelInfo>();
            if(data["models"] is JsonArray native){
                foreach(var node in native.OfType<JsonObject>().Where(n=>(string?)n["type"]=="llm")){
                    string key=(string?)node["key"]??"";
                    var instances=node["loaded_instances"] as JsonArray;
                    var instance=instances?.FirstOrDefault();
                    int context=(int?)(instance?["config"]?["context_length"]??instance?["load_config"]?["context_length"]??instance?["context_length"])??0;
                    models.Add(new(key,(string?)node["display_name"]??key,instances?.Count>0,(bool?)node["capabilities"]?["trained_for_tool_use"]??false,(bool?)node["capabilities"]?["vision"]??false,(long?)node["size_bytes"]??0,context));
                }
            }else if(data["data"] is JsonArray compatible){
                foreach(var node in compatible.OfType<JsonObject>()){
                    string key=(string?)node["id"]??"";
                    if(key.Contains("embed",StringComparison.OrdinalIgnoreCase)||(string?)node["type"]=="embedding")continue;
                    models.Add(new(key,key));
                }
            }
            Models=models.Where(Valid).DistinctBy(m=>m.Key).Take(200).ToArray();Notice=null;
            store.SaveLocalFile("local-models.json",JsonSerializer.SerializeToUtf8Bytes(Models));return Models;
        }catch(Exception ex) when(!ct.IsCancellationRequested&&ex is HttpRequestException or IOException or OperationCanceledException or JsonException){
            Models=Models.Select(m=>m with{Loaded=false}).ToArray();Notice="Bionic недоступен. Сохранённые модели можно выбрать; при запросе Dikri попробует запустить локальный сервер.";
            if(start)throw new IOException("Не удалось подключиться к локальному API Bionic. Проверь адрес и запуск сервера.",ex);
            return Models;
        }
    }
    static async Task<JsonObject> Read(HttpResponseMessage response,CancellationToken ct){Check(response);return await response.Content.ReadFromJsonAsync<JsonObject>(ct)??throw new IOException("Пустой каталог моделей.");}
    async Task<bool> Online(CancellationToken ct){
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try{await Json("v1/models",null,timeout.Token);return true;}catch(Exception ex) when(!ct.IsCancellationRequested&&ex is HttpRequestException or IOException or OperationCanceledException){return false;}
    }
    public async Task EnsureReady(CancellationToken ct)
    {
        if(!Settings.Enabled)throw new IOException("Локальные модели отключены в настройках подключения.");
        if(await Online(ct))return;
        if(!Settings.AutoStart)throw new IOException("Запусти локальный сервер Bionic в настройках подключения.");
        await startup.WaitAsync(ct);
        try{
            if(await Online(ct))return;
            string cli=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".lmstudio","bin","lms.exe");
            if(!File.Exists(cli))throw new IOException("CLI Bionic не найден. Запусти Bionic и его локальный API вручную.");
            Status?.Invoke("Запускаю локальный сервер Bionic…");
            var info=new ProcessStartInfo(cli){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,RedirectStandardOutput=true,RedirectStandardError=true};
            foreach(var value in new[]{"server","start","--port",Settings.BaseUri().Port.ToString(),"--bind",Settings.BaseUri().Host})info.ArgumentList.Add(value);
            using var process=Process.Start(info)??throw new IOException("Не удалось запустить локальный движок.");
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(100));
            using var kill=timeout.Token.Register(()=>{try{process.Kill();}catch(InvalidOperationException){}});
            await Task.WhenAll(process.StandardOutput.ReadToEndAsync(timeout.Token),process.StandardError.ReadToEndAsync(timeout.Token),process.WaitForExitAsync(timeout.Token));
            if(process.ExitCode==0)for(int attempt=0;attempt<5;attempt++){if(await Online(ct))return;await Task.Delay(250,ct);}
            throw new IOException("Не удалось запустить API Bionic. Открой Bionic и включи локальный сервер.");
        }finally{startup.Release();}
    }
    public static JsonArray ConvertMessages(IEnumerable<JsonObject> messages)
    {
        var result=new JsonArray();string? pending=null;int index=0;
        foreach(var original in messages){
            string role=(string?)original["role"]??"user";
            var message=new JsonObject{["role"]=role,["content"]=original["content"]?.DeepClone()??JsonValue.Create("")};
            if(original["function_call"] is JsonObject call){
                pending="dikri_call_"+index;
                message["content"]=null;message["tool_calls"]=new JsonArray(new JsonObject{["id"]=pending,["type"]="function",["function"]=new JsonObject{["name"]=(string?)call["name"]??"",["arguments"]=call["arguments"] is JsonValue value&&value.TryGetValue<string>(out var text)?text:call["arguments"]?.ToJsonString()??"{}"}});
            }else if(role=="function"){
                if(pending==null)throw new IOException("Нарушена последовательность результатов инструментов.");
                message["role"]="tool";message["tool_call_id"]=pending;pending=null;
            }
            result.Add(message);index++;
        }
        return result;
    }
    static object[] ConvertTools(object[] tools)=>tools.Select(tool=>(object)new{type="function",function=tool}).ToArray();
    public static List<JsonObject> BoundContext(List<JsonObject> messages,int historyLimit,int resultLimit)
    {
        var copy=messages.Select(message=>message.DeepClone().AsObject()).ToList();
        int current=copy.FindLastIndex(message=>(string?)message["role"]=="user"&&!((string?)message["content"]??"").StartsWith("Результат инструмента:",StringComparison.Ordinal));
        if(current<0)return copy;
        int first=copy.FindIndex(message=>(string?)message["role"]!="system");
        while(first>=0&&first<current&&copy.Skip(first).Take(current-first).Sum(message=>message.ToJsonString().Length)>historyLimit){
            int next=copy.FindIndex(first+1,message=>(string?)message["role"]=="user");if(next<0||next>current)break;
            copy.RemoveRange(first,next-first);current-=next-first;
        }
        foreach(var message in copy.Where(message=>(string?)message["role"]=="function")){
            string content=(string?)message["content"]??"";if(content.Length<=resultLimit)continue;
            JsonObject? data=null;try{data=JsonNode.Parse(content) as JsonObject;}catch(JsonException){}
            const string note="\n[Результат сокращён под контекст локальной модели. Для полного текста перечитай меньший диапазон.]";
            if(data!=null&&data["text"] is JsonValue text&&text.TryGetValue<string>(out var value)){
                data["text"]=value[..Math.Min(resultLimit,value.Length)]+note;data["truncated"]=true;data["local_context_truncated"]=true;message["content"]=data.ToJsonString();
            }else message["content"]=JsonSerializer.Serialize(new{local_context_truncated=true,preview=content[..(resultLimit/2)]+note+content[^(resultLimit/2)..]});
        }
        return copy;
    }
    JsonArray Messages(List<JsonObject> messages,string model){
        var info=Models.FirstOrDefault(item=>item.Key==Key(model));bool smaller=info?.Context is >0 and <=8192||info?.SizeBytes>6000000000;
        return ConvertMessages(BoundContext(messages,smaller?2000:8000,smaller?2500:7000));
    }
    public async Task<JsonObject> Complete(List<JsonObject> messages,object[] tools,string model,int maxTokens,CancellationToken ct)
    {
        await EnsureReady(ct);using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromMinutes(10));
        Status?.Invoke("Локальная модель обрабатывает запрос…");
        var body=new{model=Key(model),messages=Messages(messages,model),tools=ConvertTools(tools),tool_choice=tools.Length==0?"none":"auto",parallel_tool_calls=false,max_tokens=maxTokens,temperature=0.2,chat_template_kwargs=new{enable_thinking=false},reasoning_effort="none",ttl=300};
        var reply=await Json("v1/chat/completions",body,timeout.Token);usage.Record(model,reply["usage"] as JsonObject);
        var message=First(reply["choices"])?["message"] as JsonObject??throw new IOException("Локальная модель не вернула сообщение.");
        return Normalize(message);
    }
    public static JsonObject Normalize(JsonObject message)
    {
        var result=new JsonObject{["role"]="assistant",["content"]=LocalReasoningFilter.Clean((string?)message["content"]??"")};
        var call=First(message["tool_calls"])?["function"] as JsonObject??message["function_call"] as JsonObject;
        if(call!=null){
            var arguments=call["arguments"] is JsonValue value&&value.TryGetValue<string>(out var text)?JsonNode.Parse(text):call["arguments"]?.DeepClone();
            if(arguments is not JsonObject)throw new IOException("Локальная модель вернула некорректные аргументы инструмента.");
            result["function_call"]=new JsonObject{["name"]=(string?)call["name"]??"",["arguments"]=arguments};
        }
        return result;
    }
    public async Task<JsonObject> Stream(List<JsonObject> messages,object[] tools,string model,Action<string> onText,CancellationToken ct,int maxTokens=2048)
    {
        await EnsureReady(ct);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromMinutes(10));
        var body=new{model=Key(model),messages=Messages(messages,model),tools=ConvertTools(tools),tool_choice=tools.Length==0?"none":"auto",parallel_tool_calls=false,max_tokens=maxTokens,temperature=0.2,stream=true,stream_options=new{include_usage=true},chat_template_kwargs=new{enable_thinking=false},reasoning_effort="none",ttl=300};
        using var request=Request("v1/chat/completions",body);
        Status?.Invoke("Локальная модель обрабатывает запрос…");
        using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);Check(response);
        using var reader=new StreamReader(await response.Content.ReadAsStreamAsync(timeout.Token));
        var content=new StringBuilder();var name=new StringBuilder();var arguments=new StringBuilder();var filter=new LocalReasoningFilter(onText);JsonObject? reported=null;bool finished=false;
        try{
            while(await reader.ReadLineAsync(timeout.Token) is string line){
                if(!line.StartsWith("data:"))continue;
                string data=line[5..].Trim();if(data=="[DONE]"){finished=true;break;}
                var chunk=JsonNode.Parse(data);if(chunk?["usage"] is JsonObject counts)reported=counts;
                var choice=First(chunk?["choices"]);if(choice?["finish_reason"]!=null)finished=true;
                var delta=choice?["delta"];if(delta==null)continue;
                if((string?)delta["content"] is string part){content.Append(part);filter.Append(part);}
                if(delta["tool_calls"] is JsonArray calls)foreach(var call in calls){
                    if(((int?)call?["index"]??0)!=0)continue;
                    if((string?)call?["function"]?["name"] is string fragment)name.Append(fragment);
                    if((string?)call?["function"]?["arguments"] is string args)arguments.Append(args);
                }
                if(content.Length>2000000||arguments.Length>1000000||name.Length>200)throw new IOException("Локальный ответ превысил допустимый размер.");
            }
            if(!finished)throw new IOException("Поток локальной модели прервался.");
            filter.Finish();
            var result=new JsonObject{["role"]="assistant",["content"]=LocalReasoningFilter.Clean(content.ToString())};
            if(name.Length>0){
                JsonNode? args=JsonNode.Parse(arguments.Length==0?"{}":arguments.ToString());
                if(args is not JsonObject)throw new IOException("Локальная модель вернула некорректные аргументы инструмента.");
                result["function_call"]=new JsonObject{["name"]=name.ToString(),["arguments"]=args};
            }
            return result;
        }finally{usage.Record(model,reported);}
    }
    public void Dispose(){http.Dispose();startup.Dispose();}
}

public sealed class LocalReasoningFilter(Action<string> emit)
{
    string pending="";bool hidden;
    public void Append(string text){
        pending+=text;
        while(pending.Length>0){
            string tag=hidden?"</think>":"<think>";int position=pending.IndexOf(tag,StringComparison.OrdinalIgnoreCase);
            if(position>=0){if(!hidden&&position>0)emit(pending[..position]);pending=pending[(position+tag.Length)..];hidden=!hidden;continue;}
            int keep=0;for(int n=1;n<Math.Min(tag.Length,pending.Length+1);n++)if(tag.StartsWith(pending[^n..],StringComparison.OrdinalIgnoreCase))keep=n;
            if(!hidden&&pending.Length>keep)emit(pending[..(pending.Length-keep)]);
            pending=keep>0?pending[^keep..]:"";break;
        }
    }
    public void Finish(){if(!hidden&&pending.Length>0)emit(pending);pending="";}
    public static string Clean(string text){var result=new StringBuilder();var filter=new LocalReasoningFilter(part=>result.Append(part));filter.Append(text);filter.Finish();return result.ToString();}
}
