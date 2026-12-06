using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;

namespace ListAgent;

// Text-only conversation has one streaming request and cannot invoke the agent.
public sealed class ChatSession(GigaClient api,AppPreferences preferences,Action<string,object> emit)
{
    public async Task<Turn> Run(Conversation chat,string question,string model,CancellationToken ct)
    {
        var clock=Stopwatch.StartNew();
        Turn End(string text,string outcome="completed")=>new(question,text,[],model){Seconds=clock.Elapsed.TotalSeconds,Outcome=outcome};
        var messages=new List<JsonObject>{new(){["role"]="system",["content"]=AgentInstructions.Build(false,[],false)+preferences.Instructions()+
            "\nТы в режиме Dikri: обычный диалог о вопросах, текстах, учёбе и идеях. Отвечай по смыслу, учитывай контекст. Не классифицируй реплику вслух. Файлы, команды, проекты и запуск программ выполняются в соседнем режиме Dikri Code. В этом режиме инструментов нет: не утверждай, что выполнил действие на компьютере или прикрепил файл. Если нужны такие действия, коротко предложи переключить режим. Простые вопросы объясняй кратко; подробность увеличивай по просьбе пользователя."}};
        messages.AddRange(ConversationContext.Build(chat,6,12000));
        messages.Add(new(){["role"]="user",["content"]=question});
        try {
            var reply=await api.Stream(messages,[],model,text=>emit("token",text),ct,1536);
            if(reply["function_call"]!=null)return End("Для действий с файлами и компьютером переключись в Dikri Code.");
            var answer=(string?)reply["content"]??"";
            return End(string.IsNullOrWhiteSpace(answer)?"Модель вернула пустой ответ. Попробуй ещё раз.":answer,string.IsNullOrWhiteSpace(answer)?"failed":"completed");
        }catch(OperationCanceledException){return End(ct.IsCancellationRequested?"Ответ остановлен.":"Модель не ответила вовремя. Повтори сообщение.",ct.IsCancellationRequested?"canceled":"failed");}
        catch(IOException ex){return End(Errors.Describe(ex),"failed");}
    }
}
