using System.Text.RegularExpressions;

namespace ListAgent;

public static class PresentationRequests
{
    // Local models should produce an array directly, not JSON escaped inside
    // another JSON string (which small models frequently quote incorrectly).
    public static object LocalTool()=>new {
        name="create_presentation",
        description="Создаёт настоящий PowerPoint PPTX и прикрепляет файл. Передай имя .pptx, заголовок и массив slides с текстами слайдов.",
        parameters=new {
            type="object",
            properties=new {
                name=new{type="string",description="Имя файла с расширением .pptx без пути"},
                title=new{type="string",description="Название презентации"},
                slides=new{type="array",minItems=1,maxItems=24,items=new {
                    type="object",properties=new {
                        title=new{type="string",description="Заголовок слайда, до 110 символов"},
                        body=new{type="string",description="Содержательный короткий текст слайда, до 1400 символов, пункты разделены переносами строк"}
                    },required=new[]{"title","body"}
                }}
            },required=new[]{"name","title","slides"}
        }
    };

    public static bool IsCreation(string question)
    {
        var text=question.Trim();
        if(Regex.IsMatch(text,@"^(?:(?:(?:подскажи|скажи)[,\s]+)?как\b|объясни\b|расскажи\b)|\bне\s+(?:делай|делать|создавай|создавать|собирай|генерируй|нужна|надо|нужно)\b",RegexOptions.IgnoreCase))return false;
        return Regex.IsMatch(text,@"\b(?:сделай|сделать|создай|создать|подготовь|подготовить|собери|сгенери(?:руй)?|нужна|хочу)\b.{0,100}\b(?:презентаци[\p{L}]*|pptx|powerpoint)\b",RegexOptions.IgnoreCase|RegexOptions.Singleline);
    }

    public static bool NeedsFollowUp(string task)=>Regex.IsMatch(task,@"\b(?:открой|покажи|сохрани|запусти)\b",RegexOptions.IgnoreCase);

    public static bool IsDelivery(string question)=>Regex.IsMatch(question.Trim(),
        @"^(?:(?:пришли|отправь|скинь|дай|прикрепи|сделай|нужен|хочу)\s+)?(?:(?:его|её|ее|это|мне|пожалуйста|сам|саму|готовый|прям|прямо|настоящий|презентацию)\s+)*(?:файлом|файл|(?:в\s+формате\s+)?pptx)(?:\s+(?:мне|пожалуйста|презентации))?[.!?]*$",RegexOptions.IgnoreCase);

    public static string? CreationTask(Conversation chat,string question)
    {
        if(IsCreation(question))return question;
        if(!IsDelivery(question))return null;
        // A short delivery request refers to the current task, never to an
        // unrelated presentation from earlier in the conversation.
        foreach(var turn in chat.Turns.TakeLast(4).Reverse())
        {
            if(IsCreation(turn.Question))return turn.Question;
            if(!IsDelivery(turn.Question))break;
        }
        return null;
    }

    public static string Receipt(FileAttachment file)=>"Готово — «"+file.Name+"», слайдов: "+PresentationFile.Read(file.Bytes()).Length+". Файл прикреплён к сообщению.";
}
