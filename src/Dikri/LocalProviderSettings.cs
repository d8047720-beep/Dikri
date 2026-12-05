using System.IO;
using System.Net;
using System.Text.Json;

namespace ListAgent;

public sealed record LocalProviderSettings(bool Enabled=false,string Endpoint="http://127.0.0.1:1234",bool AutoStart=true)
{
    public Uri BaseUri()
    {
        if(!Uri.TryCreate(Endpoint,UriKind.Absolute,out var uri)||uri.Scheme is not ("http" or "https")||
            uri.UserInfo.Length>0||uri.Query.Length>0||uri.Fragment.Length>0||uri.AbsolutePath.Trim('/') is not ("" or "v1")||
            !(uri.Host.Equals("localhost",StringComparison.OrdinalIgnoreCase)||IPAddress.TryParse(uri.Host.Trim('[',']'),out var address)&&IPAddress.IsLoopback(address)))
            throw new IOException("Для локальных моделей нужен адрес localhost, 127.0.0.1 или ::1, без пароля и параметров URL.");
        return new UriBuilder(uri){Host=uri.Host.Equals("localhost",StringComparison.OrdinalIgnoreCase)?"127.0.0.1":uri.Host,Path="/"}.Uri;
    }
    public static LocalProviderSettings Read(Store store)
    {
        string path=Path.Combine(store.Folder,"local-provider.json");
        if(!File.Exists(path))return new();
        try{
            if(new FileInfo(path).Length>4096)throw new IOException();
            var value=JsonSerializer.Deserialize<LocalProviderSettings>(File.ReadAllBytes(path))??throw new IOException();value.BaseUri();return value;
        }catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException){
            store.Warnings.Add("Подключение локальных моделей не прочитано. Исходный файл сохранён.");return new();
        }
    }
    public void Save(Store store){BaseUri();store.SaveLocalFile("local-provider.json",JsonSerializer.SerializeToUtf8Bytes(this));}
}
public sealed record LocalModelInfo(string Key,string Name,bool Loaded=false,bool Tools=false,bool Vision=false,long SizeBytes=0,int Context=0)
{
    public string Id=>LocalInferenceClient.Prefix+Key;
}
