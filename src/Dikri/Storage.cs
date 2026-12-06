using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ListAgent;

public sealed record Turn(string Question, string Answer, string[] Actions, string Model = GigaClient.DefaultModel)
{
    public string Outcome { get; init; } = "completed";
    public List<FileAttachment>? Attachments { get; init; }
    public Guid? Checkpoint { get; init; }
    public double Seconds { get; init; }
    public List<AgentStep>? Steps { get; init; }
}
public sealed record FileAttachment(Guid Id,string Name,string Content,string? MediaType=null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsImage => MediaType is "image/png" or "image/jpeg";
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsBinary => !string.IsNullOrEmpty(MediaType);
    public byte[] Bytes() => IsBinary ? Convert.FromBase64String(Content) : Encoding.UTF8.GetBytes(Content);
}
public sealed record Note(string Title, string Body, DateTime Created);
public sealed class Conversation
{
    // Legacy conversations belong to the existing agent workspace.
    public string Experience { get; set; } = "code";
    public Guid Id { get; set; } = Guid.NewGuid();
    public string? Project { get; set; }
    public string? Name { get; set; }
    public bool Pinned { get; set; }
    public bool Archived { get; set; }
    public List<Turn> Turns { get; set; } = [];
    public string Title => Name ?? Turns.FirstOrDefault()?.Question.Split('\n')[0].Trim() ?? "Новый чат";
}

public sealed class Store(string folder)
{
    public List<string> Warnings { get; } = [];
    public bool CanRememberModes { get; private set; } = true;
    public SessionModes ReadModes() {
        CanRememberModes=true;
        var path=Path.Combine(folder,"modes.json");if(!File.Exists(path))return new();
        try {
            if(new FileInfo(path).Length>8000)throw new IOException();
            var value=JsonSerializer.Deserialize<SessionModes>(File.ReadAllBytes(path))??throw new JsonException();value.Validate();return value;
        }catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException) {
            CanRememberModes=false;Warnings.Add("Настройки режимов не прочитаны. Исходный файл сохранён.");return new();
        }
    }
    public void SaveModes(SessionModes value){value.Validate();Write(Path.Combine(folder,"modes.json"),JsonSerializer.SerializeToUtf8Bytes(value));}
    public AppPreferences ReadPreferences()
    {
        var path=Path.Combine(folder,"preferences.json");
        if(!File.Exists(path))return new();
        try {
            if(new FileInfo(path).Length>16000)throw new IOException();
            var value=JsonSerializer.Deserialize<AppPreferences>(File.ReadAllBytes(path))??throw new JsonException();
            value.Validate();return value;
        }catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException) {
            Warnings.Add("Личные настройки не прочитаны. Используются стандартные; исходный файл сохранён.");return new();
        }
    }
    public void SavePreferences(AppPreferences value){value.Validate();Write(Path.Combine(folder,"preferences.json"),JsonSerializer.SerializeToUtf8Bytes(value));}
    internal void SaveUsage(byte[] value)=>Write(Path.Combine(folder,"usage.json"),value);
    internal void SaveLocalFile(string name,byte[] value){
        if(name is not ("local-provider.json" or "local-models.json"))throw new IOException("Неизвестный файл настройки.");
        Write(Path.Combine(folder,name),value);
    }
    public SberUsageReport? ReadSberReport()
    {
        var path=Path.Combine(folder,"sber-report.json");if(!File.Exists(path))return null;
        try {
            if(new FileInfo(path).Length>1024*1024)throw new IOException();
            var report=JsonSerializer.Deserialize<SberUsageReport>(File.ReadAllBytes(path))??throw new JsonException();
            if(report.Models==null||report.Models.Length>200||report.Models.Any(m=>m==null||m.Model==null||m.Model.Length>2000||m.Used<0)||
                report.Used<0||report.Rows<=0||report.FileName==null||report.FileName.Length>260||report.Models.Sum(m=>m.Used)!=report.Used)throw new JsonException();
            return report;
        }catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException or OverflowException) {
            Warnings.Add("Отчёт Сбера не прочитан. Исходный файл сохранён без изменений.");return null;
        }
    }
    public void SaveSberReport(SberUsageReport report)=>Write(Path.Combine(folder,"sber-report.json"),JsonSerializer.SerializeToUtf8Bytes(report));
    public AgentOptions ReadOptions()
    {
        var path=Path.Combine(folder,"options.json");
        if(!File.Exists(path))return new();
        try{var options=JsonSerializer.Deserialize<AgentOptions>(File.ReadAllBytes(path))??throw new JsonException();options.Validate();return options;}
        catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException){Warnings.Add("Настройки не прочитаны. Включён режим только чтения; расширения отключены.");return new("readonly",false,false,false);}
    }
    public void SaveOptions(AgentOptions options){options.Validate();Write(Path.Combine(folder,"options.json"),JsonSerializer.SerializeToUtf8Bytes(options));}
    public string Folder => folder;
    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "List.GigaAgent");
    private string KeyFile => Path.Combine(folder, "auth.dpapi");
    public bool HasKey => File.Exists(KeyFile);

    public string ReadModel()
    {
        var path = Path.Combine(folder, "model.txt");
        var saved = File.Exists(path) ? File.ReadAllText(path).Trim() : "";
        return saved.Length > 0 ? saved : GigaClient.DefaultModel;
    }

    public void SaveModel(string model) => Write(Path.Combine(folder, "model.txt"), Encoding.UTF8.GetBytes(model));

    public string ReadKey()
    {
        if (!HasKey) throw new InvalidOperationException("Открой «Подключение» и добавь ключ авторизации.");
        var plain = ProtectedData.Unprotect(File.ReadAllBytes(KeyFile), null, DataProtectionScope.CurrentUser);
        try { return Encoding.ASCII.GetString(plain); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    public void SetKey(string value)
    {
        value = value.Trim();
        if (value.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase)) value = value[6..].Trim();
        var decoded = Convert.FromBase64String(value);
        try
        {
            if (Array.IndexOf(decoded, (byte)':') < 1)
                throw new FormatException("Нужен Authorization key из проекта GigaChat API.");
        }
        finally { CryptographicOperations.ZeroMemory(decoded); }
        var bytes = Encoding.ASCII.GetBytes(value);
        try { Write(KeyFile, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private static void Write(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public List<Conversation> LoadChats()
    {
        var dir = Path.Combine(folder, "chats");
        if (!Directory.Exists(dir)) return [];
        var result=new List<Conversation>();
        foreach(var path in Directory.EnumerateFiles(dir,"*.json").OrderByDescending(File.GetLastWriteTimeUtc))
        {
            try{
                if(new FileInfo(path).Length>64*1024*1024)throw new IOException("Файл истории слишком большой.");
                var chat=JsonSerializer.Deserialize<Conversation>(File.ReadAllBytes(path))??throw new JsonException();
                if(!SessionModes.IsValid(chat.Experience)||chat.Turns==null||chat.Turns.Any(t=>t==null||t.Question==null||t.Answer==null
                    ||t.Attachments?.Any(f=>f==null||f.Name==null||f.Content==null)==true
                    ||t.Steps?.Any(s=>s==null||s.Tool==null||s.Path==null||s.Detail==null)==true))throw new JsonException();
                if(chat.Turns.Count>0||chat.Project!=null||chat.Name!=null||chat.Pinned)result.Add(chat);
            }catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException){Warnings.Add("Не удалось прочитать чат "+Path.GetFileName(path)+". Файл сохранён без изменений.");}
        }
        return result;
    }

    public void Save(Conversation chat) => Write(Path.Combine(folder, "chats", chat.Id + ".json"),
        JsonSerializer.SerializeToUtf8Bytes(chat));

    public void DeleteChat(Guid id)
    {
        var root=Path.GetFullPath(folder);var directory=Path.Combine(root,"chats");
        var path=Path.GetFullPath(Path.Combine(directory,id.ToString("D")+".json"));
        if(!path.StartsWith(directory+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("Недопустимый путь истории.");
        foreach(var entry in new[]{root,directory,path})
            if((Directory.Exists(entry)||File.Exists(entry))&&FileService.IsRedirect(entry))throw new IOException("Удаление истории через ссылку недоступно.");
        // Only this conversation's JSON is removed. Project directories,
        // account settings, usage and other conversations are independent.
        try{File.Delete(path);}
        catch(IOException ex){throw new IOException("Не удалось удалить чат. Возможно, файл занят; повтори попытку.",ex);}
        catch(UnauthorizedAccessException ex){throw new IOException("Нет доступа для удаления этого чата.",ex);}
    }

    public List<Note> Notes()
    {
        var path = Path.Combine(folder, "notes.json");
        return File.Exists(path) ? JsonSerializer.Deserialize<List<Note>>(File.ReadAllBytes(path)) ?? [] : [];
    }

    public void AddNote(string title, string body)
    {
        var notes = Notes();
        if (notes.Any(n => n.Title == title && n.Body == body)) return;
        notes.Insert(0, new Note(title, body, DateTime.Now));
        Write(Path.Combine(folder, "notes.json"), JsonSerializer.SerializeToUtf8Bytes(notes));
    }
}
