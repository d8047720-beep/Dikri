using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ListAgent;

sealed class DialogueTransport(string route, string answer) : HttpMessageHandler
{
    public List<JsonObject> Requests { get; } = [];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.RequestUri!.AbsolutePath.EndsWith("oauth"))
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new {
                access_token = "fixture", expires_at = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeMilliseconds() }) };
        var body = (await request.Content!.ReadFromJsonAsync<JsonObject>(ct))!;
        Requests.Add(body);
        if (body["stream"] == null)
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new {
                choices = new[] { new { message = new { role = "assistant", content = route } } } }) };
        var chunk = JsonSerializer.Serialize(new { choices = new[] { new {
            delta = new { content = answer }, finish_reason = "stop" } } });
        return new(HttpStatusCode.OK) { Content = new StringContent("data: " + chunk + "\n\ndata: [DONE]\n\n") };
    }
}

static class DialogueChecks
{
    static void Check(bool value, string description)
    {
        if (!value) throw new Exception(description);
        Console.WriteLine("OK " + description);
    }

    public static async Task Run(bool live)
    {
        var root = Path.GetFullPath("work/dialogue-check-" + Guid.NewGuid().ToString("N"));
        var store = new Store(Path.Combine(root, "profile"));
        store.SetKey(Convert.ToBase64String("fixture:fixture"u8));
        var prior = new Conversation { Turns = [new("тт", "Похоже, ты торопишься или задумался.", [])] };
        Check(ConversationContext.PriorAnswers(prior, "почему ты решил что я тороплюсь?").Contains(prior.Turns[0].Answer),
            "self-reference question receives actual prior answer as evidence");
        Check(ConversationContext.PriorAnswers(prior, "привет") == "",
            "normal conversation does not receive repeated old task context");
        var longPrior = new Conversation { Turns = Enumerable.Range(0, 20)
            .Select(_ => new Turn(new string('Q', 10000), new string('A', 10000), [])).ToList() };
        Check(ConversationContext.PriorAnswers(longPrior, "почему ты так ответил?").Length < 6500,
            "quoted previous answers stay bounded");
        int workspaces = 0, approvals = 0;
        var emitted = new List<string>();
        foreach (var route in new[] { "CLARIFY", "CHAT" })
        {
            var answer = route == "CLARIFY" ? "Что означает «тт»?" : "Привет!";
            var transport = new DialogueTransport(route, answer);
            using var api = (GigaClient)Activator.CreateInstance(typeof(GigaClient), BindingFlags.Instance | BindingFlags.NonPublic,
                null, [store, transport], null)!;
            var agent = new ProjectAgent(api, null, (_, _) => { approvals++; return Task.FromResult(false); },
                (name, value) => { if (name == "token") emitted.Add((string)value); },
                ensureWorkspace: () => { workspaces++; return new FileService(root, store.Folder); });
            var chat = new Conversation { Turns = [new("Объясни термин", "Какой термин?", [])] };
            var turn = await agent.Run(chat, route == "CLARIFY" ? "тт" : "привет", "fixture", default);
            Check(turn.Steps?.Count is null or 0 && workspaces == 0 && approvals == 0,
                route + " never opens workspace or executes tools");
            if (route == "CLARIFY")
            {
                Check(turn.Answer == "Что ты имеешь в виду под «тт»?" && emitted.Single() == turn.Answer,
                    "ambiguous short fragment gets neutral clarification without invented meaning");
                Check(transport.Requests.Count == 1, "ambiguous short fragment does not need speculative model generation");
                var fullQuestion = "почему ты решил что я тороплюсь?";
                var response = await agent.Run(chat, fullQuestion, "fixture", default);
                Check(response.Answer == answer && transport.Requests.Count == 3,
                    "full conversational question is generated even if routing says CLARIFY");
            }
            {
                var request = transport.Requests.Last();
                Check(request["functions"]!.AsArray().Count == 0 && request["function_call"]!.ToString() == "none",
                    "normal chat has no executable tools");
                var system = request["messages"]![0]!["content"]!.ToString();
                Check(!system.Contains("get_project_info") && !system.Contains("attach_archive") &&
                    !system.Contains("{\"tool\""), "normal chat omits workspace and tool invocation instructions");
                Check(request["messages"]![1]!["content"]!.ToString() == "Объясни термин" &&
                    request["messages"]![2]!["content"]!.ToString() == "Какой термин?",
                    "normal chat keeps previous exchange for short contextual replies");
            }
            emitted.Clear();
        }
        if (!live) return;
        using var realApi = new GigaClient(new Store(Store.DefaultFolder));
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var models = await realApi.GetChatModels(timeout.Token);
        var model = models.Contains(GigaClient.DefaultModel) ? GigaClient.DefaultModel : models.First();
        Console.WriteLine("Live conversational model: " + model);
        foreach (var input in new[] { "льь", "тт", "ролдж", "привет", "йоу", "спс", "првиет" })
        {
            var intent = await realApi.ClassifyRequest(new(), input, model, timeout.Token);
            var expected = new[] { "льь", "тт", "ролдж" }.Contains(input) ? RequestIntent.Clarification : RequestIntent.Conversation;
            Check(intent == expected, "live routing: " + input + " -> " + intent);
        }
        var context = new Conversation { Turns = [new("Как называют знак @?", "Его называют «собака». Рассказать, почему?", [])] };
        Check(await realApi.ClassifyRequest(context, "да", model, timeout.Token) == RequestIntent.Conversation,
            "live short yes follows conversational context");
        Check(await realApi.ClassifyRequest(new(), "почему ты решил что я тороплюсь?", model, timeout.Token) == RequestIntent.Conversation,
            "live criticism is a normal conversational question");
        context = new() { Turns = [new("Найди папку долги", "Где она находится?", [])] };
        Check(await realApi.ClassifyRequest(context, "на рабочем столе", model, timeout.Token) == RequestIntent.Action,
            "live short location retains file action intent");
        var realAgent = new ProjectAgent(realApi, null, (_, _) => Task.FromResult(false), (_, _) => { });
        var dialogue = new Conversation { Turns = [new("тт", "Похоже, ты торопишься или задумался.", [])] };
        foreach (var input in new[] { "привет", "спс", "почему ты решил что я тороплюсь?", "тт" })
        {
            var turn = await realAgent.Run(dialogue, input, model, timeout.Token);
            Console.WriteLine(input + " => " + turn.Answer);
            Check(turn.Outcome == "completed" && turn.Steps?.Count is null or 0, "live conversation does not execute tools");
            if (input is "привет" or "спс")
                Check(turn.Answer.Length < 240 && !Regex.IsMatch(turn.Answer, "тороп|задум|конкретный вопрос|лиценз", RegexOptions.IgnoreCase),
                    "live brief reply stays on topic without guessing user's state");
            if (input == "тт") Check(turn.Answer.Length < 160 && turn.Answer.Contains('?') &&
                !Regex.IsMatch(turn.Answer, "тороп|задум|настроени|конкретный вопрос|означает|сокращение", RegexOptions.IgnoreCase),
                "live unknown abbreviation gets brief neutral clarification");
            if (input.StartsWith("почему")) Check(!turn.Answer.Contains("Что ты имеешь в виду под") &&
                !Regex.IsMatch(turn.Answer,"не делал|не говорил|мог подразумевать|теперь ясно",RegexOptions.IgnoreCase) &&
                Regex.IsMatch(turn.Answer, "ошиб|неправ|нет основан|не было основан|без основан|необоснован|не стоило|поспеш|некоррект|не должен|не следует|не следовало", RegexOptions.IgnoreCase),
                "live criticism gets correction rather than repeating an unfounded claim");
            dialogue.Turns.Add(turn);
        }
    }
}
