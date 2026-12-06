using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Security;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ListAgent;

public sealed class GigaClient : IDisposable
{
    const string Auth = "https://ngw.devices.sberbank.ru:9443/api/v2/oauth";
    const string Api = "https://api.giga.chat/v1/";
    public const string DefaultModel = "GigaChat-2";
    static readonly Lazy<X509Certificate2> Root = new(() =>
    {
        using var pem = Assembly.GetExecutingAssembly().GetManifestResourceStream("SberRoot.pem")!;
        using var reader = new StreamReader(pem);
        return X509Certificate2.CreateFromPem(reader.ReadToEnd());
    });
    readonly Store credentials;
    internal string ArtifactProfile=>credentials.Folder;
    readonly HttpClient http;
    public UsageTracker Usage { get; }
    public LocalInferenceClient Local {get;}
    public string? ModelNotice {get;private set;}
    public bool HasCloudCredentials=>credentials.HasKey;
    public GigaClient(Store credentials) : this(credentials, new HttpClientHandler
    {
        AllowAutoRedirect = false,
        ServerCertificateCustomValidationCallback = VerifyServer
    }) { }

    internal GigaClient(Store credentials, HttpMessageHandler transport):this(credentials,transport,null) { }
    internal GigaClient(Store credentials, HttpMessageHandler transport,HttpMessageHandler? localTransport)
    {
        this.credentials = credentials;
        Usage=new(credentials);
        Local=new(credentials,Usage,localTransport);
        http = new HttpClient(transport) { Timeout = TimeSpan.FromSeconds(75) };
    }
    string token = "";
    long expires;

    static bool VerifyServer(HttpRequestMessage request, X509Certificate2? cert, X509Chain? chain, SslPolicyErrors errors)
    {
        if (errors == SslPolicyErrors.None) return true;
        if (errors != SslPolicyErrors.RemoteCertificateChainErrors || cert is null || chain is null ||
            request.RequestUri?.Host is not ("ngw.devices.sberbank.ru" or "api.giga.chat")) return false;
        using var trusted = new X509Chain();
        var policy = trusted.ChainPolicy;
        policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        policy.CustomTrustStore.Add(Root.Value);
        policy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
        policy.RevocationMode = chain.ChainPolicy.RevocationMode;
        policy.VerificationTime = DateTime.Now;
        foreach (var item in chain.ChainElements.Cast<X509ChainElement>().Skip(1))
            policy.ExtraStore.Add(item.Certificate);
        return trusted.Build(cert);
    }

    public void ResetToken() { token = ""; expires = 0; }

    async Task<string> Token(CancellationToken ct)
    {
        if (token.Length > 0 && expires > DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeMilliseconds()) return token;
        using var request = new HttpRequestMessage(HttpMethod.Post, Auth);
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials.ReadKey());
        request.Headers.Add("RqUID", Guid.NewGuid().ToString());
        request.Headers.Accept.ParseAdd("application/json");
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["scope"] = "GIGACHAT_API_PERS" });
        using var response = await http.SendAsync(request, ct);
        CheckStatus(response, true);
        var json = await response.Content.ReadFromJsonAsync<JsonObject>(ct);
        token = (string?)json?["access_token"] ?? throw new InvalidDataException("Сбер не вернул токен доступа.");
        expires = (long?)json?["expires_at"] ?? 0;
        return token;
    }

    async Task<JsonObject> Request(string path, object? body, CancellationToken ct)
    {
        for (int attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, Api + path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await Token(ct));
            request.Headers.Accept.ParseAdd("application/json");
            if (body is not null) request.Content = JsonContent.Create(body);
            using var response = await http.SendAsync(request, ct);
            if (attempt == 0 && response.StatusCode == HttpStatusCode.Unauthorized) { ResetToken(); continue; }
            if(await PauseForRateLimit(response,attempt,ct))continue;
            CheckStatus(response, false);
            var result=await response.Content.ReadFromJsonAsync<JsonObject>(ct)
                ?? throw new InvalidDataException("От GigaChat пришёл пустой ответ.");
            if(path=="chat/completions")Usage.Record((string?)System.Text.Json.JsonSerializer.SerializeToNode(body)?["model"]??
                (string?)result["model"]??DefaultModel,result["usage"] as JsonObject);
            return result;
        }
    }

    static void CheckStatus(HttpResponseMessage response, bool auth)
    {
        if (response.IsSuccessStatusCode) return;
        var message = (int)response.StatusCode switch
        {
            400 or 401 when auth => "Сбер отклонил Authorization key. Проверь ключ в разделе «Подключение».",
            401 or 403 => "Сбер отклонил доступ. Проверь доступ к API в проекте.",
            402 => "Для этой модели исчерпан лимит токенов. Проверь остаток в кабинете GigaChat.",
            413 or 422 => "Сбер не смог обработать запрос. Попробуй более короткое сообщение или новый чат.",
            429 => "Слишком много запросов. Подожди немного и повтори.",
            >= 500 => "Сервис GigaChat временно недоступен. Попробуй ещё раз.",
            _ => auth ? "Не удалось получить токен авторизации." : "GigaChat отклонил запрос."
        };
        // Provider bodies can contain the submitted request. Keep diagnostics free of credentials and chat text.
        throw new GigaApiException(message + " (HTTP " + (int)response.StatusCode + ")",response.StatusCode);
    }
    static async Task<bool> PauseForRateLimit(HttpResponseMessage response,int attempt,CancellationToken ct)
    {
        if(response.StatusCode!=HttpStatusCode.TooManyRequests||attempt>=2)return false;
        var retry=response.Headers.RetryAfter;
        var delay=retry?.Delta??(retry?.Date is DateTimeOffset date?date-DateTimeOffset.UtcNow:TimeSpan.FromSeconds(1.5*(attempt+1)));
        if(delay>TimeSpan.FromSeconds(10))return false;
        response.Dispose();
        await Task.Delay(delay>TimeSpan.Zero?delay:TimeSpan.FromMilliseconds(100),ct);
        return true;
    }

    async Task<string[]> CloudChatModels(CancellationToken ct)
    {
        var reply = await Request("models", null, ct);
        var ids = new List<string>();
        foreach (var item in (reply["data"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var id = ((string?)item["id"])?.Trim();
            if (string.IsNullOrEmpty(id)) continue;
            var type = (string?)item["type"];
            bool isChat = string.IsNullOrWhiteSpace(type)
                ? id.StartsWith("GigaChat", StringComparison.OrdinalIgnoreCase)
                : string.Equals(type, "chat", StringComparison.OrdinalIgnoreCase);
            if (isChat) ids.Add(id);
        }
        return ids.Distinct(StringComparer.Ordinal).ToArray();
    }

    public async Task CheckConnection(CancellationToken ct)
    {
        if ((await CloudChatModels(ct)).Length == 0)
            throw new InvalidDataException("В проекте нет доступных моделей для чата.");
    }
    public async Task<string[]> GetChatModels(CancellationToken ct)
    {
        Exception? cloudError=null;
        async Task<string[]> Cloud(){
            if(!credentials.HasKey)return [];
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(8));
            try{return await CloudChatModels(timeout.Token);}catch(Exception ex) when(!ct.IsCancellationRequested){cloudError=ex;return [];}
        }
        var cloud=Cloud();var local=Local.Discover(ct);await Task.WhenAll(cloud,local);
        var result=cloud.Result.Concat(local.Result.Select(model=>model.Id)).Distinct().ToArray();
        ModelNotice=cloudError!=null?"GigaChat сейчас недоступен. Локальные модели работают независимо от него.":Local.Notice;
        if(result.Length==0&&cloudError!=null)throw cloudError;
        return result;
    }

    public async Task<BalanceResult> GetBalance(CancellationToken ct)
    {
        try {
            var reply=await Request("balance",null,ct);
            if(reply["balance"] is not JsonArray list)throw new InvalidDataException("Сервис вернул остаток в неизвестном формате.");
            var rows=new List<BalanceEntry>();
            foreach(var node in list) {
                if(node is not JsonObject item||item["usage"] is not JsonValue name||!name.TryGetValue<string>(out var label)||string.IsNullOrWhiteSpace(label)||label.Length>160||
                    item["value"] is not JsonValue value||!value.TryGetValue<long>(out var remaining)||remaining<0)
                    throw new InvalidDataException("Сервис вернул некорректный остаток токенов.");
                rows.Add(new(label,remaining));
            }
            return new(true,rows.ToArray(),null,DateTimeOffset.Now);
        }catch(GigaApiException ex) when(ex.StatusCode==HttpStatusCode.Forbidden) {
            return new(false,[],"Сервис не открыл остаток для этого проекта. Он доступен не для всех способов оплаты.",DateTimeOffset.Now);
        }
    }

    public async Task<RequestIntent> ClassifyRequest(Conversation chat,string question,string model,CancellationToken ct)
    {
        var messages=new List<object>{new{role="system",content=AgentInstructions.Routing}};
        foreach(var turn in chat.Turns.TakeLast(3)){
            messages.Add(new{role="user",content=turn.Question});
            var answer=ConversationContext.AnswerForModel(turn);
            messages.Add(new{role="assistant",content=answer[..Math.Min(answer.Length,300)]});
        }
        messages.Add(new{role="user",content=question});
        string route;
        if(LocalInferenceClient.IsLocal(model)){
            var nodes=JsonSerializer.SerializeToNode(messages)!.AsArray().Select(node=>node!.AsObject()).ToList();
            var reply=await Local.Complete(nodes,[],model,16,ct);route=((string?)reply["content"]??"").Trim().Trim('"');
        }else{
            var result=await Request("chat/completions",new{model,messages,function_call="none",max_tokens=12,temperature=0},ct);
            route=((string?)result["choices"]?[0]?["message"]?["content"]??"").Trim().Trim('"');
        }
        return AgentInstructions.ParseRoute(route);
    }

    public async Task<FileAttachment> GenerateImage(string prompt,CancellationToken ct)
    {
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromMinutes(2));ct=limit.Token;
        if(string.IsNullOrWhiteSpace(prompt) || prompt.Length>6000)
            throw new InvalidDataException("Для изображения нужно описание до 6000 символов.");
        var reply=await Request("chat/completions",new {
            model=DefaultModel,
            messages=new[]{new {role="user",content="Нарисуй изображение по описанию: "+prompt}},
            functions=new[]{new {name="text2image"}},function_call="auto",max_tokens=512
        },ct);
        string text=(string?)reply["choices"]?[0]?["message"]?["content"]??"";
        var match=Regex.Match(text,"<img\\b[^>]*\\bsrc=[\"']([a-fA-F0-9-]{36})[\"']",RegexOptions.IgnoreCase);
        if(!match.Success || !Guid.TryParse(match.Groups[1].Value,out var id))
            throw new InvalidDataException("GigaChat не вернул изображение. Генерация могла быть недоступна или отклонена сервисом.");
        for(int attempt=0;;attempt++){
            using var request=new HttpRequestMessage(HttpMethod.Get,Api+"files/"+id+"/content");
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",await Token(ct));
            using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            if(attempt==0 && response.StatusCode==HttpStatusCode.Unauthorized){ResetToken();continue;}
            if(await PauseForRateLimit(response,attempt,limit.Token))continue;
            CheckStatus(response,false);
            if(response.Content.Headers.ContentLength>16*1024*1024)throw new IOException("Изображение слишком большое.");
            await using var input=await response.Content.ReadAsStreamAsync(ct);
            using var buffer=new MemoryStream();var chunk=new byte[16384];int count;
            while((count=await input.ReadAsync(chunk,ct))>0){
                if(buffer.Length+count>16*1024*1024)throw new IOException("Изображение слишком большое.");
                buffer.Write(chunk,0,count);
            }
            byte[] data=buffer.ToArray();
            bool png=data.AsSpan().StartsWith(new byte[]{137,80,78,71,13,10,26,10});
            bool jpg=data.AsSpan().StartsWith(new byte[]{255,216,255});
            if(!png&&!jpg)throw new InvalidDataException("Сервис вернул файл неизвестного формата вместо изображения.");
            return new(Guid.NewGuid(),"image-"+id.ToString("N")[..8]+(png?".png":".jpg"),Convert.ToBase64String(data),png?"image/png":"image/jpeg");
        }
    }

    public async Task<JsonObject> Complete(List<JsonObject> messages, object[] tools, CancellationToken ct,
        string model = DefaultModel)
    {
        if(LocalInferenceClient.IsLocal(model))return await Local.Complete(messages,tools,model,1536,ct);
        var reply = await Request("chat/completions",
            new { model, messages, functions = tools, function_call = "auto", max_tokens = 1536 }, ct);
        return reply["choices"]?[0]?["message"]?.AsObject() ?? throw new InvalidDataException("В ответе GigaChat нет сообщения.");
    }

    public async Task<JsonObject> Stream(List<JsonObject> messages, object[] tools, string model, Action<string> onText, CancellationToken ct,int? maxTokens=null)
    {
        if(LocalInferenceClient.IsLocal(model))return await Local.Stream(messages,tools,model,onText,ct,maxTokens??2048);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromMinutes(3));
        for(int attempt=0;;attempt++)
        {
            using var request=new HttpRequestMessage(HttpMethod.Post,Api+"chat/completions");
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",await Token(limit.Token));
            request.Content=JsonContent.Create(new {model,messages,functions=tools,function_call=tools.Length==0?"none":"auto",max_tokens=maxTokens??4096,stream=true});
            using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,limit.Token);
            if(attempt==0 && response.StatusCode==HttpStatusCode.Unauthorized){ResetToken();continue;}
            if(await PauseForRateLimit(response,attempt,limit.Token))continue;
            CheckStatus(response,false);
            using var reader=new StreamReader(await response.Content.ReadAsStreamAsync(limit.Token));
            var message=new JsonObject {["role"]="assistant"};
            JsonObject? reportedUsage=null;
            try {
            var content=new System.Text.StringBuilder();var args=new System.Text.StringBuilder();
            string name="";JsonObject? arguments=null;bool finished=false;
            while(await reader.ReadLineAsync(limit.Token) is string line)
            {
                if(!line.StartsWith("data:"))continue;
                var data=line[5..].Trim();if(data=="[DONE]"){finished=true;break;}
                var chunk=JsonNode.Parse(data);var choice=chunk?["choices"]?[0];
                if(chunk?["usage"] is JsonObject usage)reportedUsage=usage;
                if(choice?["finish_reason"]!=null)finished=true;
                var delta=choice?["delta"];if(delta==null)continue;
                if((string?)delta["content"] is string part && part.Length>0){content.Append(part);onText(part);}
                if(delta["functions_state_id"] is JsonNode state)message["functions_state_id"]=state.DeepClone();
                if(delta["function_call"] is JsonObject call){
                    if((string?)call["name"] is string func)name=func;
                    if(call["arguments"] is JsonObject obj)arguments=obj.DeepClone().AsObject();
                    else if((string?)call["arguments"] is string fragment)args.Append(fragment);
                }
            }
            if(!finished)throw new IOException("Поток ответа прервался.");
            message["content"]=content.ToString();
            if(name.Length>0)message["function_call"]=new JsonObject{["name"]=name,["arguments"]=arguments??JsonNode.Parse(args.Length==0?"{}":args.ToString())};
            return message;
            }finally { Usage.Record(model,reportedUsage); }
        }
    }

    public void Dispose(){Local.Dispose();http.Dispose();}
}

public sealed class GigaApiException(string message,HttpStatusCode statusCode):InvalidOperationException(message)
{
    public HttpStatusCode StatusCode { get; }=statusCode;
}
public sealed record BalanceEntry(string Model,long Remaining);
public sealed record BalanceResult(bool Available,BalanceEntry[] Balances,string? Note,DateTimeOffset CheckedAt);
