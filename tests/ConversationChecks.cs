using System.IO;
using ListAgent;

static class ConversationChecks
{
    public static async Task Run()
    {
        var root=Path.GetFullPath("work/conversation-"+Guid.NewGuid().ToString("N")+"/licenses");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root,"@xterm-addon-fit-LICENSE"),"Test fixture");
        var files=new FileService(root,Path.Combine(root,"state"));
        using var api=new GigaClient(new Store(Store.DefaultFolder));
        var agent=new ProjectAgent(api,files,(_,_)=>Task.FromResult(false),(_,_)=>{});
        var chat=new Conversation{Project=root};
        chat.Turns.Add(new Turn("ролдж",
            "В папке licenses 7 файлов: @xterm-addon-fit-LICENSE, @xterm-xterm-LICENSE, diff-LICENSE, dompurify-LICENSE, marked-LICENSE.md, monaco-editor-LICENSE, monaco-editor-ThirdPartyNotices.txt. Что сделать?",
            [],"GigaChat-3-Ultra"){Steps=[new("list_files","","Семь файлов лицензий")]});
        async Task<Turn> Ask(string question)
        {
            var turn=await agent.Run(chat,question,"GigaChat-3-Ultra",default);
            if(turn.Steps?.Count>0)throw new Exception("Unwanted tool call for "+question);
            Console.WriteLine(question+" => "+turn.Answer);
            chat.Turns.Add(turn);return turn;
        }
        await Ask("ничего не надо");
        var capabilities=await Ask("что можешь");
        if(capabilities.Answer.Contains("лиценз",StringComparison.OrdinalIgnoreCase)||capabilities.Answer.Contains("licenses",StringComparison.OrdinalIgnoreCase))
            throw new Exception("Capabilities still tied to licenses");
        await Ask("Объясни простыми словами, почему зимой холоднее, чем летом.");
        var unclear=await Ask("ролдж");
        if(unclear.Answer.Contains("лиценз",StringComparison.OrdinalIgnoreCase)||unclear.Answer.Contains("licenses",StringComparison.OrdinalIgnoreCase))
            throw new Exception("Unclear input resurrected old filesystem context");
        int created=0;
        var lazy=new ProjectAgent(api,null,(_,_)=>Task.FromResult(false),(_,_)=>{},null,null,null,()=>{created++;return files;});
        var ordinary=await lazy.Run(new Conversation(),"Привет! Что можешь?","GigaChat-3-Ultra",default);
        if(created!=0||ordinary.Steps?.Count>0)throw new Exception("Ordinary conversation created workspace");
        var listed=await lazy.Run(new Conversation(),"Покажи содержимое рабочей папки.","GigaChat-3-Ultra",default);
        if(created!=1||listed.Steps?.Any(s=>s.Tool=="list_files")!=true)throw new Exception("File task did not initialize workspace");
        Console.WriteLine("OK general conversation, prior licenses context, unclear input, lazy workspace, file task");
    }
}
