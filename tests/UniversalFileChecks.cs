using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using ListAgent;

static class UniversalFileChecks
{
    static void Check(bool good,string label){if(!good)throw new Exception(label);Console.WriteLine("OK "+label);}
    static void Block(Action action,string label){try{action();}catch(IOException){Check(true,label);return;}throw new Exception(label);}
    static object Call(string name,object arguments)=>new{function_call=new{name,arguments}};
    static readonly object[][] Rows=[["Товар","Количество","Цена"],["Чай",2,150.5],["=NOT_A_FORMULA",true,null!]];
    static string Part(FileAttachment file,string name){using var stream=new MemoryStream(file.Bytes());using var zip=new ZipArchive(stream);using var reader=new StreamReader(zip.GetEntry(name)!.Open());return reader.ReadToEnd();}
    public static async Task Run(bool live)
    {
        string root=Path.GetFullPath("work/universal-files-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var doc=ArtifactFiles.Document("Отчёт.docx","Проверка Dikri","Кириллица: независимые модели.\nВторой абзац <>&.");
        Check(doc.IsBinary&&Part(doc,"word/document.xml").Contains("Кириллица"),"DOCX is a real OpenXML package with Cyrillic paragraphs");
        var table=ArtifactFiles.Spreadsheet("Расходы.xlsx","Расходы",JsonSerializer.Serialize(Rows));
        var worksheet=Part(table,"xl/worksheets/sheet1.xml");var sheet=XDocument.Parse(worksheet);
        Check(worksheet.Contains("150.5")&&worksheet.Contains("inlineStr")&&!sheet.Descendants().Any(node=>node.Name.LocalName=="f"),"XLSX preserves text, numbers and booleans; formula-like user text stays literal");
        Block(()=>ArtifactFiles.Binary("fake.docx","plain text"u8.ToArray()),"renamed text is not accepted as DOCX");
        Block(()=>ArtifactFiles.Binary("fake.pdf","plain text"u8.ToArray()),"renamed text is not accepted as PDF");
        Block(()=>ArtifactFiles.Binary("../bad.bin",[1]),"binary attachment names cannot traverse directories");
        Block(()=>PresentationFile.ValidateTextName("fake.wav"),"text cannot masquerade as an audio file");
        var custom=ArtifactFiles.Binary("custom.xyz",[0,255,1,2]);
        Check(custom.Bytes().SequenceEqual(new byte[]{0,255,1,2})&&custom.IsBinary,"arbitrary binary formats preserve exact bytes without a model-specific allowlist");
        var store=new Store(Path.Combine(root,"profile"));new LocalProviderSettings(true).Save(store);
        Check(ArtifactRequests.Resolve(new(),"Создай и прикрепи файл data.custom")?.Extension==".custom"&&ArtifactRequests.Resolve(new(),"Подскажи, как создать файл doc.pdf")==null,"file routing supports arbitrary extensions and preserves informational questions");
        Check(ArtifactRequests.Resolve(new(){Turns=[new("Создай документ DOCX","Не создан",[]){Outcome="failed"}]},"пришли файл")?.Extension==".docx","short delivery after a failed task retains the original format");
        Check(ArtifactRequests.Resolve(new(),"почему ты не можешь создать файл PDF?")==null&&!PresentationRequests.IsCreation("а почему ты не можешь сделать презентацию?"),"questions about file capabilities do not launch an unrequested creation task");
        var files=new FileService(root,store.Folder);var checkpoint=Guid.NewGuid();var large=new byte[1100000];large[0]=255;
        files.Apply(checkpoint,files.PrepareNewBinary("large.custom",large));
        Check(ProjectArtifacts.AttachFile(files,"large.custom").Bytes().SequenceEqual(large),"binary files larger than the text-edit limit can be attached without corruption");
        files.Undo(checkpoint);Check(!File.Exists(files.Resolve("large.custom")),"binary save supports checkpoint undo");
        File.WriteAllBytes(Path.Combine(root,"not-text.custom"),custom.Bytes());
        Block(()=>files.PrepareNewBinary("not-text.custom",[1]),"saving an attachment never silently overwrites an existing file");
        Check(ProjectArtifacts.AttachFile(files,"not-text.custom").Bytes().SequenceEqual(custom.Bytes()),"existing files with unknown extensions keep their original binary bytes");
        File.WriteAllText(Path.Combine(root,".env"),"PRIVATE_FIXTURE");Block(()=>ProjectArtifacts.AttachFile(files,".env"),"generic binary attachment still blocks secret paths");
        store.Save(new(){Turns=[new("files","done",[]){Attachments=[doc,table,custom]}]});
        Check(store.LoadChats().Single().Turns.Single().Attachments!.Select(file=>FileService.Hash(file.Bytes())).SequenceEqual(new[]{doc,table,custom}.Select(file=>FileService.Hash(file.Bytes()))),"all file types survive chat history round trips");
        Check(!string.Join("",ConversationContext.Build(store.LoadChats().Single())).Contains(doc.Content),"binary file data is not copied into model history");
        foreach(var file in new[]{doc,table,custom})File.WriteAllBytes(Path.Combine(root,file.Name),file.Bytes());
        var pdf=await DocumentPdf.Create("Проверка.pdf","Проверка PDF","Кириллица в настоящем PDF.\nЛокальное создание без GigaChat.",store.Folder,default);
        File.WriteAllBytes(Path.Combine(root,pdf.Name),pdf.Bytes());Check(pdf.Bytes().AsSpan().StartsWith("%PDF-"u8),"local PDF renderer creates a real printable PDF without calling another model");

        string[] localModels=["qwen3-1.7b-abliterated","parable-qwen3-4b-claude-fable-5","qwen3.5-4b-uncensored-hauhaucs-aggressive","mlabonne_qwen3-14b-abliterated"];
        string[] cloudModels=["GigaChat-2","GigaChat-2-Pro","GigaChat-2-Max","GigaChat-3-Lightning","GigaChat-3-Pro","GigaChat-3-Ultra"];
        foreach(var model in localModels.Select(key=>"local::"+key).Concat(cloudModels)){
            bool local=LocalInferenceClient.IsLocal(model);var noOtherProvider=new NoCloudTransport();
            object rows=local?Rows:JsonSerializer.Serialize(Rows);
            var events=new Queue<object>([Call("create_document",new{name="independent.docx",title="Документ",content="Локальные инструменты Dikri."}),Call("create_spreadsheet",new{name="independent.xlsx",sheet="Таблица",rows}),Call("attach_binary_file",new{name="independent.bin",base64="AAECA/8="}),new{content="Invented links and raw tool JSON"}]);
            HttpMessageHandler primary=local?new LocalFixtureTransport(events){Route="CHAT",ExpectedModel=model[7..]}:new ScenarioTransport(events);
            store.SetKey(Convert.ToBase64String("fixture:fixture"u8));
            using var api=(GigaClient)Activator.CreateInstance(typeof(GigaClient),BindingFlags.Instance|BindingFlags.NonPublic,null,[store,local?noOtherProvider:primary,local?primary:noOtherProvider],null)!;
            var turn=await new ProjectAgent(api,null,(_,_)=>Task.FromResult(false),(_,_)=>{},ensureWorkspace:()=>throw new Exception("Export created an unrelated workspace")).Run(new(),"Создай и прикрепи файлы independent.docx, independent.xlsx и independent.bin",model,default);
            Check(turn.Outcome=="completed"&&turn.Attachments?.Count==3&&turn.Steps?.All(step=>step.Success)==true&&noOtherProvider.Calls==0&&!turn.Answer.Contains("Invented"),model+" gets the same real exporters without using the other provider");
        }
        var looseNames=new Queue<object>([Call("create_document",new{filename="reports/Отчёт",title="Отчёт",content="Текст документа"}),Call("create_spreadsheet",new{sheet="Расходы",rows=Rows}),new{content="Готово"}]);
        using(var api=LocalProviderChecks.Client(store,new NoCloudTransport(),new LocalFixtureTransport(looseNames))){
            var result=await new ProjectAgent(api,null,(_,_)=>Task.FromResult(false),(_,_)=>{}).Run(new(),"Создай и прикрепи файлы DOCX и XLSX","local::fixture-4b",default);
            Check(result.Outcome=="completed"&&result.Attachments?.Select(file=>file.Name).SequenceEqual(new[]{"Отчёт.docx","Расходы.xlsx"})==true,"DOCX and XLSX also handle filename aliases, missing extensions and absent names");
        }
        var saveChat=new Conversation{Turns=[new("создай файл DOCX","done",[]){Attachments=[doc]}]};
        using(var api=LocalProviderChecks.Client(store,new NoCloudTransport(),new LocalFixtureTransport(new()))){
            var readOnly=await new ProjectAgent(api,null,(_,_)=>Task.FromResult(true),(_,_)=>{},options:new("readonly")).Run(new(),"Создай файл PDF","local::fixture-4b",default);
            Check(readOnly.Outcome=="failed"&&readOnly.Attachments?.Count==0,"read-only mode also blocks the new binary and document tools");
        }
        using(var api=LocalProviderChecks.Client(store,new NoCloudTransport(),new LocalFixtureTransport(new()))){
            var resent=await new ProjectAgent(api,null,(_,_)=>Task.FromResult(false),(_,_)=>{}).Run(saveChat,"файлом","local::fixture-4b",default);
            Check(resent.Outcome=="completed"&&resent.Attachments?.Single().Id==doc.Id,"short delivery reuses an existing binary document without a model call");
        }
        var saveEvents=new Queue<object>([Call("save_attachment",new{name=doc.Name,path="saved/Отчёт.docx"}),new{content="Готово"}]);
        using(var api=LocalProviderChecks.Client(store,new NoCloudTransport(),new LocalFixtureTransport(saveEvents))){
            var saved=await new ProjectAgent(api,files,(_,_)=>Task.FromResult(true),(_,_)=>{}).Run(saveChat,"Сохрани файл Отчёт.docx в проекте","local::fixture-4b",default);
            Check(saved.Outcome=="completed"&&File.ReadAllBytes(files.Resolve("saved/Отчёт.docx")).SequenceEqual(doc.Bytes())&&saved.Checkpoint.HasValue,"save_attachment writes exact binary bytes after approval");
            files.Undo(saved.Checkpoint!.Value);Check(!Directory.Exists(files.Resolve("saved")),"saved attachment and its new parent directory can be undone together");
        }
        using(var api=LocalProviderChecks.Client(store,new NoCloudTransport(),new LocalFixtureTransport(new([Call("save_attachment",new{name=doc.Name,path="declined.docx"})])))){
            var declined=await new ProjectAgent(api,files,(_,_)=>Task.FromResult(false),(_,_)=>{}).Run(saveChat,"Сохрани файл Отчёт.docx","local::fixture-4b",default);
            Check(declined.Outcome=="failed"&&!File.Exists(files.Resolve("declined.docx")),"declined binary save stops without retrying or claiming success");
        }
        Console.WriteLine("ARTIFACTS "+root);
        if(live){
            var liveStore=new Store(Path.Combine(root,"live-profile"));new LocalProviderSettings(true).Save(liveStore);var noCloud=new NoCloudTransport();
            using var api=LocalProviderChecks.Client(liveStore,noCloud,new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false});
            var catalog=await api.GetChatModels(default);
            foreach(var key in localModels){
                var model="local::"+key;Check(catalog.Contains(model),"installed model "+key);
                using var limit=new CancellationTokenSource(TimeSpan.FromMinutes(8));
                var turn=await new ProjectAgent(api,null,(_,_)=>Task.FromResult(false),(name,value)=>{if(name is "working" or "step")Console.WriteLine(key+" "+name+" "+JsonSerializer.Serialize(value));}).Run(new(),"Создай и прикрепи настоящий файл independent.docx. Заголовок: Проверка Dikri. Текст: Эта модель самостоятельно вызывает общий инструмент создания документа. Не используй другую модель. Используй create_document.",model,limit.Token);
                File.WriteAllText(Path.Combine(root,key+"-live.json"),JsonSerializer.Serialize(turn));
                Check(turn.Outcome=="completed"&&turn.Attachments?.Any(file=>file.Name=="independent.docx"&&file.MediaType==ArtifactFiles.Docx)==true&&noCloud.Calls==0,"LIVE "+key+" creates DOCX independently in "+turn.Seconds.ToString("F1")+" seconds");
            }
        }
    }
}
