using System.IO;
using System.Text.RegularExpressions;

namespace ListAgent;

public sealed record ArtifactTask(string Question,string? Extension,bool Delivery);
public static class ArtifactRequests
{
    public static bool IsNonActionQuestion(string question)=>Regex.IsMatch(question.Trim(),@"^(?:(?:а|ну)[,\s]+)*(?:(?:(?:покажи|подскажи|скажи)[,\s]+)?как\b|почему\b|зачем\b|объясни\b|расскажи\b)|\bне\s+(?:делай|делать|создавай|создавать|собирай|генерируй|нужна|нужен|надо|нужно)\b",RegexOptions.IgnoreCase);
    static ArtifactTask? Direct(string question){
        if(IsNonActionQuestion(question)||PresentationRequests.IsCreation(question))return null;
        bool action=Regex.IsMatch(question,@"\b(?:сделай|создай|создать|подготовь|собери|сгенери(?:руй)?|напиши|пришли|скинь|прикрепи|сохрани)\b",RegexOptions.IgnoreCase);
        if(!action||!Regex.IsMatch(question,@"\b(?:файл[\p{L}]*|docx|xlsx|pdf|word|excel)\b|\.[a-z][a-z0-9]{0,9}\b",RegexOptions.IgnoreCase))return null;
        var extension=Regex.Match(question,@"\.(docx|xlsx|pdf|txt|md|html|csv|json|xml|svg|py|js|ts|zip|png|wav|bin)\b|\b(docx|xlsx|pdf|word|excel)\b",RegexOptions.IgnoreCase);
        string? kind=extension.Success?"."+(extension.Groups[1].Success?extension.Groups[1].Value:extension.Groups[2].Value).ToLowerInvariant():null;
        kind=kind switch{".word"=>".docx",".excel"=>".xlsx",_=>kind};
        if(kind==null){var custom=Regex.Match(Regex.Replace(question,@"https?://\S+",""),@"\.([a-z][a-z0-9]{0,9})\b",RegexOptions.IgnoreCase);if(custom.Success)kind="."+custom.Groups[1].Value.ToLowerInvariant();}
        bool delivery=(kind is ".docx" or ".xlsx" or ".pdf")&&!Regex.IsMatch(question,@"\bсохрани\b",RegexOptions.IgnoreCase)||Regex.IsMatch(question,@"\b(?:файлом|пришли|скинь|прикрепи|отправь)\b",RegexOptions.IgnoreCase);
        return new(question,kind,delivery);
    }
    public static ArtifactTask? Resolve(Conversation chat,string question){
        if(PresentationRequests.IsDelivery(question)){
            foreach(var turn in chat.Turns.TakeLast(4).Reverse()){
                if(Direct(turn.Question) is ArtifactTask prior)return prior with{Delivery=true};
                if(!PresentationRequests.IsDelivery(turn.Question))break;
            }
        }
        return Direct(question);
    }
    public static bool Matches(ArtifactTask task,FileAttachment file)=>task.Extension==null||Path.GetExtension(file.Name).Equals(task.Extension,StringComparison.OrdinalIgnoreCase);
    public static string Receipt(IEnumerable<FileAttachment> files)=>"Готово. Файлы прикреплены: "+string.Join(", ",files.Select(file=>"«"+file.Name+"»"))+".";
}
