using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace ListAgent;

public static class ArtifactFiles
{
    public const string Docx="application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    public const string Xlsx="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const int Limit=8*1024*1024;
    static readonly Dictionary<string,string> Types=new(StringComparer.OrdinalIgnoreCase){
        [".docx"]=Docx,[".xlsx"]=Xlsx,[".pptx"]=PresentationFile.MediaType,[".pdf"]="application/pdf",
        [".zip"]="application/zip",[".png"]="image/png",[".jpg"]="image/jpeg",[".jpeg"]="image/jpeg",
        [".gif"]="image/gif",[".webp"]="image/webp",[".bmp"]="image/bmp",[".ico"]="image/x-icon",
        [".wav"]="audio/wav",[".mp3"]="audio/mpeg",[".ogg"]="audio/ogg",[".mp4"]="video/mp4",
        [".exe"]="application/octet-stream",[".dll"]="application/octet-stream",[".bin"]="application/octet-stream",
        [".doc"]="application/msword",[".xls"]="application/vnd.ms-excel",[".ppt"]="application/vnd.ms-powerpoint",
        [".7z"]="application/x-7z-compressed",[".gz"]="application/gzip",[".sqlite"]="application/vnd.sqlite3",[".db"]="application/octet-stream"
    };
    public static bool RequiresBinary(string name)=>Types.ContainsKey(Path.GetExtension(name));
    public static void ValidateName(string name){
        if(string.IsNullOrWhiteSpace(name)||name.Length>160||Path.GetFileName(name)!=name||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.EndsWith('.')||name.EndsWith(' ')||FileService.Protected(name)||Regex.IsMatch(name,@"^(con|prn|aux|nul|com[1-9¹²³]|lpt[1-9¹²³])(\.|$)",RegexOptions.IgnoreCase))throw new IOException("Нужно обычное имя файла без пути и защищённых имён.");
    }
    public static FileAttachment Binary(string name,byte[] bytes){
        ValidateName(name);if(bytes.Length==0||bytes.Length>Limit)throw new IOException("Нужен непустой файл размером до 8 МиБ.");
        var type=Types.GetValueOrDefault(Path.GetExtension(name),"application/octet-stream");
        Validate(name,bytes);
        return new(Guid.NewGuid(),name,Convert.ToBase64String(bytes),type);
    }
    public static void Validate(string name,byte[] bytes){
        if(bytes.Length==0||bytes.Length>Limit)throw new IOException("Недопустимый размер файла.");
        var ext=Path.GetExtension(name).ToLowerInvariant();var data=bytes.AsSpan();
        void Need(bool valid){if(!valid)throw new IOException("Содержимое не соответствует формату "+ext+". Создай настоящий файл этого формата, а не переименованный текст.");}
        if(ext==".pptx"){PresentationFile.Read(bytes);return;}
        if(ext is ".docx" or ".xlsx" or ".zip"){
            try{
                using var input=new MemoryStream(bytes);using var zip=new ZipArchive(input);
                if(zip.Entries.Count is 0 or >1000||zip.Entries.Sum(entry=>entry.Length)>64L*1024*1024)throw new IOException("Архив слишком большой.");
                if(ext==".zip")return;
                var part=ext==".docx"?"word/document.xml":"xl/workbook.xml";
                var entry=zip.GetEntry(part);Need(zip.GetEntry("[Content_Types].xml")!=null&&entry!=null);
                if(entry!.Length>1000000)throw new IOException("Слишком большая структура документа.");
                using var stream=entry.Open();using var xml=XmlReader.Create(stream,new(){DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1000000});
                var doc=XDocument.Load(xml);Need(doc.Root?.Name.LocalName==(ext==".docx"?"document":"workbook"));
            }catch(InvalidDataException){throw new IOException("Нужен настоящий пакет "+ext+", а не текст или повреждённый архив.");}
            return;
        }
        switch(ext){
            case ".pdf":Need(data.StartsWith("%PDF-"u8)&&Encoding.ASCII.GetString(bytes[^Math.Min(bytes.Length,1024)..]).Contains("%%EOF"));break;
            case ".png":Need(data.StartsWith(new byte[]{137,80,78,71,13,10,26,10})&&bytes.Length>32);break;
            case ".jpg":case ".jpeg":Need(data.StartsWith(new byte[]{255,216,255})&&bytes.Length>4);break;
            case ".gif":Need(data.StartsWith("GIF87a"u8)||data.StartsWith("GIF89a"u8));break;
            case ".webp":Need(data.StartsWith("RIFF"u8)&&bytes.Length>12&&data[8..].StartsWith("WEBP"u8));break;
            case ".bmp":Need(data.StartsWith("BM"u8)&&bytes.Length>=54);break;
            case ".wav":Need(data.StartsWith("RIFF"u8)&&bytes.Length>=44&&data[8..].StartsWith("WAVE"u8));break;
            case ".exe":case ".dll":Need(data.StartsWith("MZ"u8)&&bytes.Length>=64);break;
            case ".doc":case ".xls":case ".ppt":Need(data.StartsWith(new byte[]{208,207,17,224,161,177,26,225}));break;
            case ".sqlite":Need(data.StartsWith("SQLite format 3\0"u8));break;
        }
    }
    static byte[] Package(Action<ZipArchive> build){
        using var buffer=new MemoryStream();using(var zip=new ZipArchive(buffer,ZipArchiveMode.Create,true))build(zip);
        return buffer.ToArray();
    }
    static void Add(ZipArchive zip,string path,XElement xml){using var writer=new StreamWriter(zip.CreateEntry(path).Open(),new UTF8Encoding(false));writer.Write(xml.ToString());}
    static XElement Relationships(params (string Id,string Type,string Target)[] relationships){
        XNamespace ns="http://schemas.openxmlformats.org/package/2006/relationships";
        return new(ns+"Relationships",relationships.Select(r=>new XElement(ns+"Relationship",new XAttribute("Id",r.Id),new XAttribute("Type","http://schemas.openxmlformats.org/officeDocument/2006/relationships/"+r.Type),new XAttribute("Target",r.Target))));
    }
    static XElement ContentTypes(params (string Path,string Type)[] parts){
        XNamespace ns="http://schemas.openxmlformats.org/package/2006/content-types";
        return new(ns+"Types",new XElement(ns+"Default",new XAttribute("Extension","rels"),new XAttribute("ContentType","application/vnd.openxmlformats-package.relationships+xml")),new XElement(ns+"Default",new XAttribute("Extension","xml"),new XAttribute("ContentType","application/xml")),parts.Select(p=>new XElement(ns+"Override",new XAttribute("PartName","/"+p.Path),new XAttribute("ContentType",p.Type))));
    }
    public static void ValidateDocument(string name,string title,string content){
        ValidateName(name);if(Path.GetExtension(name).ToLowerInvariant() is not (".docx" or ".pdf"))throw new IOException("create_document поддерживает .docx и .pdf. Текстовые форматы создавай через attach_file.");
        if(string.IsNullOrWhiteSpace(content)||content.Length>100000||title.Length>240)throw new IOException("Нужны заголовок до 240 и полный текст до 100 000 символов.");
    }
    public static FileAttachment Document(string name,string title,string content){
        ValidateDocument(name,title,content);if(!name.EndsWith(".docx",StringComparison.OrdinalIgnoreCase))throw new IOException("Для PDF используй локальный PDF-рендерер.");
        XNamespace w="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        XElement Paragraph(string text,bool heading=false)=>new(w+"p",heading?new XElement(w+"pPr",new XElement(w+"pStyle",new XAttribute(w+"val","Title"))):null,new XElement(w+"r",new XElement(w+"t",new XAttribute(XNamespace.Xml+"space","preserve"),text)));
        var body=new XElement(w+"body",string.IsNullOrWhiteSpace(title)?null:Paragraph(title,true),content.ReplaceLineEndings("\n").Split('\n').Select(line=>Paragraph(line)),new XElement(w+"sectPr",new XElement(w+"pgSz",new XAttribute(w+"w",11906),new XAttribute(w+"h",16838)),new XElement(w+"pgMar",new XAttribute(w+"top",1134),new XAttribute(w+"right",1134),new XAttribute(w+"bottom",1134),new XAttribute(w+"left",1134))));
        return Binary(name,Package(zip=>{
            Add(zip,"[Content_Types].xml",ContentTypes(("word/document.xml","application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"),("word/styles.xml","application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml")));
            Add(zip,"_rels/.rels",Relationships(("rId1","officeDocument","word/document.xml")));
            Add(zip,"word/document.xml",new(w+"document",new XAttribute(XNamespace.Xmlns+"w",w),body));
            Add(zip,"word/_rels/document.xml.rels",Relationships(("rId1","styles","styles.xml")));
            Add(zip,"word/styles.xml",new(w+"styles",new XElement(w+"docDefaults",new XElement(w+"rPrDefault",new XElement(w+"rPr",new XElement(w+"rFonts",new XAttribute(w+"ascii","Calibri"),new XAttribute(w+"hAnsi","Calibri")),new XElement(w+"sz",new XAttribute(w+"val",24))))),new XElement(w+"style",new XAttribute(w+"type","paragraph"),new XAttribute(w+"styleId","Title"),new XElement(w+"name",new XAttribute(w+"val","Title")),new XElement(w+"rPr",new XElement(w+"b"),new XElement(w+"sz",new XAttribute(w+"val",44)),new XElement(w+"color",new XAttribute(w+"val","245947"))))));
        }));
    }
    public static FileAttachment Spreadsheet(string name,string sheet,string rowsJson){
        ValidateName(name);if(!name.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase))throw new IOException("Для таблицы нужно имя .xlsx.");
        if(string.IsNullOrWhiteSpace(sheet)||sheet.Length>31||sheet.IndexOfAny("[]:*?/\\".ToCharArray())>=0||sheet.StartsWith('\'')||sheet.EndsWith('\''))throw new IOException("Нужно имя листа Excel до 31 символа без []:*?/\\.");
        if(rowsJson.Length>200000)throw new IOException("Таблица слишком большая.");
        var rows=JsonNode.Parse(rowsJson) as JsonArray??throw new IOException("rows должен быть массивом строк таблицы.");
        if(rows.Count is <1 or >500||rows.Any(row=>row is not JsonArray cells||cells.Count is <1 or >50)||rows.Sum(row=>row!.AsArray().Count)>10000)throw new IOException("Таблица: до 500 строк, 50 столбцов и 10 000 ячеек.");
        XNamespace s="http://schemas.openxmlformats.org/spreadsheetml/2006/main";XNamespace r="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        string Column(int index){string value="";for(int n=index+1;n>0;n=(n-1)/26)value=(char)('A'+(n-1)%26)+value;return value;}
        XElement Cell(JsonNode? value,int row,int col){
            var cell=new XElement(s+"c",new XAttribute("r",Column(col)+(row+1)),new XAttribute("s",row==0?1:0));
            if(value==null)return cell;
            if(value is not JsonValue v)throw new IOException("Ячейки должны содержать текст, число, логическое значение или null.");
            if(v.TryGetValue<string>(out var text)){if(text.Length>32767)throw new IOException("Текст ячейки слишком длинный.");cell.Add(new XAttribute("t","inlineStr"),new XElement(s+"is",new XElement(s+"t",new XAttribute(XNamespace.Xml+"space","preserve"),text)));}
            else if(v.TryGetValue<bool>(out var flag))cell.Add(new XAttribute("t","b"),new XElement(s+"v",flag?1:0));
            else if(v.TryGetValue<double>(out var number)&&double.IsFinite(number))cell.Add(new XElement(s+"v",number.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
            else throw new IOException("Неподдерживаемое значение ячейки.");
            return cell;
        }
        return Binary(name,Package(zip=>{
            Add(zip,"[Content_Types].xml",ContentTypes(("xl/workbook.xml","application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"),("xl/worksheets/sheet1.xml","application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"),("xl/styles.xml","application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml")));
            Add(zip,"_rels/.rels",Relationships(("rId1","officeDocument","xl/workbook.xml")));
            Add(zip,"xl/workbook.xml",new(s+"workbook",new XAttribute(XNamespace.Xmlns+"r",r),new XElement(s+"sheets",new XElement(s+"sheet",new XAttribute("name",sheet),new XAttribute("sheetId",1),new XAttribute(r+"id","rId1")))));
            Add(zip,"xl/_rels/workbook.xml.rels",Relationships(("rId1","worksheet","worksheets/sheet1.xml"),("rId2","styles","styles.xml")));
            XElement Xf(bool header)=>new(s+"xf",new XAttribute("numFmtId",0),new XAttribute("fontId",header?1:0),new XAttribute("fillId",header?2:0),new XAttribute("borderId",0),new XAttribute("xfId",0),new XAttribute("applyAlignment",1),new XElement(s+"alignment",new XAttribute("vertical","top"),new XAttribute("wrapText",1)));
            Add(zip,"xl/styles.xml",new(s+"styleSheet",
                new XElement(s+"fonts",new XAttribute("count",2),new XElement(s+"font",new XElement(s+"sz",new XAttribute("val",11)),new XElement(s+"name",new XAttribute("val","Calibri"))),new XElement(s+"font",new XElement(s+"b"),new XElement(s+"sz",new XAttribute("val",11)),new XElement(s+"color",new XAttribute("rgb","FFFFFFFF")),new XElement(s+"name",new XAttribute("val","Calibri")))),
                new XElement(s+"fills",new XAttribute("count",3),new XElement(s+"fill",new XElement(s+"patternFill",new XAttribute("patternType","none"))),new XElement(s+"fill",new XElement(s+"patternFill",new XAttribute("patternType","gray125"))),new XElement(s+"fill",new XElement(s+"patternFill",new XAttribute("patternType","solid"),new XElement(s+"fgColor",new XAttribute("rgb","FF245947"))))),
                new XElement(s+"borders",new XAttribute("count",1),new XElement(s+"border")),
                new XElement(s+"cellStyleXfs",new XAttribute("count",1),new XElement(s+"xf",new XAttribute("numFmtId",0),new XAttribute("fontId",0),new XAttribute("fillId",0),new XAttribute("borderId",0))),
                new XElement(s+"cellXfs",new XAttribute("count",2),Xf(false),Xf(true)),
                new XElement(s+"cellStyles",new XAttribute("count",1),new XElement(s+"cellStyle",new XAttribute("name","Normal"),new XAttribute("xfId",0),new XAttribute("builtinId",0)))));
            Add(zip,"xl/worksheets/sheet1.xml",new(s+"worksheet",new XElement(s+"sheetViews",new XElement(s+"sheetView",new XAttribute("workbookViewId",0),new XElement(s+"pane",new XAttribute("ySplit",1),new XAttribute("topLeftCell","A2"),new XAttribute("state","frozen")))),new XElement(s+"cols",new XElement(s+"col",new XAttribute("min",1),new XAttribute("max",rows.Max(row=>row!.AsArray().Count)),new XAttribute("width",24),new XAttribute("customWidth",1))),new XElement(s+"sheetData",rows.Select((row,i)=>new XElement(s+"row",new XAttribute("r",i+1),row!.AsArray().Select((value,j)=>Cell(value,i,j)))))));
        }));
    }
}
