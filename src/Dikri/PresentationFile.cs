using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;

namespace ListAgent;

public static class PresentationFile
{
    public const string MediaType="application/vnd.openxmlformats-officedocument.presentationml.presentation";
    public sealed record Slide(string Title,string Body);
    static readonly XNamespace P="http://schemas.openxmlformats.org/presentationml/2006/main";
    static readonly XNamespace A="http://schemas.openxmlformats.org/drawingml/2006/main";
    const string R="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public static void ValidateTextName(string name)
    {
        string extension=Path.GetExtension(name).ToLowerInvariant();
        if(extension is ".pptx" or ".ppt" or ".docx" or ".xlsx" or ".pdf" or ".zip" or ".png" or ".jpg" or ".exe" or ".dll")
            throw new IOException("attach_file принимает текстовые файлы. Для настоящего PPTX используй create_presentation, а не текст с расширением презентации.");
    }
    public static FileAttachment Create(string name,string title,string json)
    {
        if(Path.GetFileName(name)!=name||name.Length>120||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||!name.EndsWith(".pptx",StringComparison.OrdinalIgnoreCase))throw new IOException("Нужно имя презентации с расширением .pptx без пути.");
        var array=JsonNode.Parse(json) as JsonArray??throw new IOException("slides должен быть JSON-массивом с title и body.");
        if(array.Count is <1 or >24)throw new IOException("В презентации нужно от 1 до 24 слайдов.");
        var slides=array.Select(s=>new Slide((string?)s?["title"]??"",(string?)s?["body"]??"")).ToArray();
        if(slides.Any(s=>string.IsNullOrWhiteSpace(s.Title)||s.Title.Length>110||s.Body.Length>1400))throw new IOException("У каждого слайда нужны title до 110 и body до 1400 символов. Раздели длинный материал на слайды.");
        using var buffer=new MemoryStream();
        using(var zip=new ZipArchive(buffer,ZipArchiveMode.Create,true)) {
            void Add(string path,string xml){using var writer=new StreamWriter(zip.CreateEntry(path).Open());writer.Write(xml);}
            string types="<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/ppt/presentation.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\"/>";
            using var resource=typeof(PresentationFile).Assembly.GetManifestResourceStream("Dikri.PresentationLayouts.zip")??throw new IOException("Отсутствует шаблон PPTX.");
            using var layouts=new ZipArchive(resource,ZipArchiveMode.Read);
            string blankLayout="";
            foreach(var entry in layouts.Entries) {
                using(var input=entry.Open())using(var output=zip.CreateEntry(entry.FullName).Open())input.CopyTo(output);
                string? type=entry.FullName.StartsWith("ppt/slideMasters/")&&!entry.FullName.Contains("_rels")?"application/vnd.openxmlformats-officedocument.presentationml.slideMaster+xml":
                    entry.FullName.StartsWith("ppt/slideLayouts/")&&!entry.FullName.Contains("_rels")?"application/vnd.openxmlformats-officedocument.presentationml.slideLayout+xml":
                    entry.FullName.StartsWith("ppt/theme/")?"application/vnd.openxmlformats-officedocument.theme+xml":null;
                if(type!=null)types+=$"<Override PartName=\"/{entry.FullName}\" ContentType=\"{type}\"/>";
                if(entry.FullName.StartsWith("ppt/slideLayouts/")&&!entry.FullName.Contains("_rels")){
                    using var input=entry.Open();if((string?)XDocument.Load(input).Root?.Attribute("type")=="blank")blankLayout=Path.GetFileName(entry.FullName);
                }
            }
            if(blankLayout.Length==0)throw new IOException("В шаблоне нет пустого макета.");
            for(int i=1;i<=slides.Length;i++)types+=$"<Override PartName=\"/ppt/slides/slide{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\"/>";
            Add("[Content_Types].xml",types+"</Types>");
            Add("_rels/.rels",$"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"{R}/officeDocument\" Target=\"ppt/presentation.xml\"/></Relationships>");
            var ids=new XElement(P+"sldIdLst");
            string rels="<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">";
            for(int i=1;i<=slides.Length;i++) {
                ids.Add(new XElement(P+"sldId",new XAttribute("id",255+i),new XAttribute(XName.Get("id",R),"rId"+i)));
                rels+=$"<Relationship Id=\"rId{i}\" Type=\"{R}/slide\" Target=\"slides/slide{i}.xml\"/>";
                var tree=new XElement(P+"spTree",new XElement(P+"nvGrpSpPr",new XElement(P+"cNvPr",new XAttribute("id",1),new XAttribute("name","Slide")),new XElement(P+"cNvGrpSpPr"),new XElement(P+"nvPr")),new XElement(P+"grpSpPr"));
                tree.Add(TextBox(2,"Title",slides[i-1].Title,650000,650000,10900000,1500000,3200,"E8F0E9",true));
                tree.Add(TextBox(3,"Content",slides[i-1].Body,680000,2350000,10800000,3500000,2100,"C5D8CB",false));
                tree.Add(TextBox(4,"Footer",$"Dikri     {i:00} / {slides.Length:00}",680000,6300000,10800000,300000,1000,"91A99B",false));
                var slide=new XElement(P+"sld",new XAttribute(XNamespace.Xmlns+"p",P),new XAttribute(XNamespace.Xmlns+"a",A),
                    new XElement(P+"cSld",new XElement(P+"bg",new XElement(P+"bgPr",new XElement(A+"solidFill",new XElement(A+"srgbClr",new XAttribute("val","09251A"))),new XElement(A+"effectLst"))),tree),
                    new XElement(P+"clrMapOvr",new XElement(A+"masterClrMapping")));
                Add($"ppt/slides/slide{i}.xml",slide.ToString());
                Add($"ppt/slides/_rels/slide{i}.xml.rels",$"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"{R}/slideLayout\" Target=\"../slideLayouts/{blankLayout}\"/></Relationships>");
            }
            Add("ppt/_rels/presentation.xml.rels",rels+$"<Relationship Id=\"rIdMaster\" Type=\"{R}/slideMaster\" Target=\"slideMasters/slideMaster1.xml\"/></Relationships>");
            Add("ppt/presentation.xml",new XElement(P+"presentation",new XAttribute(XNamespace.Xmlns+"p",P),new XAttribute(XNamespace.Xmlns+"a",A),new XAttribute(XNamespace.Xmlns+"r",R),
                new XElement(P+"sldMasterIdLst",new XElement(P+"sldMasterId",new XAttribute("id",2147483648),new XAttribute(XName.Get("id",R),"rIdMaster"))),ids,
                new XElement(P+"sldSz",new XAttribute("cx",12192000),new XAttribute("cy",6858000),new XAttribute("type","screen16x9")),
                new XElement(P+"notesSz",new XAttribute("cx",6858000),new XAttribute("cy",9144000))).ToString());
        }
        var data=buffer.ToArray();Read(data);
        return new(Guid.NewGuid(),name,Convert.ToBase64String(data),MediaType);
    }
    static XElement TextBox(int id,string name,string text,int x,int y,int width,int height,int size,string color,bool bold)
    {
        var paragraphs=text.ReplaceLineEndings("\n").Split('\n').Select(line=>new XElement(A+"p",new XElement(A+"r",
            new XElement(A+"rPr",new XAttribute("lang","ru-RU"),new XAttribute("sz",size),new XAttribute("b",bold?1:0),
                new XElement(A+"solidFill",new XElement(A+"srgbClr",new XAttribute("val",color))),new XElement(A+"latin",new XAttribute("typeface","Segoe UI")),new XElement(A+"ea",new XAttribute("typeface","Segoe UI"))),new XElement(A+"t",line))));
        return new XElement(P+"sp",new XElement(P+"nvSpPr",new XElement(P+"cNvPr",new XAttribute("id",id),new XAttribute("name",name)),new XElement(P+"cNvSpPr",new XAttribute("txBox",1)),new XElement(P+"nvPr")),
            new XElement(P+"spPr",new XElement(A+"xfrm",new XElement(A+"off",new XAttribute("x",x),new XAttribute("y",y)),new XElement(A+"ext",new XAttribute("cx",width),new XAttribute("cy",height))),new XElement(A+"prstGeom",new XAttribute("prst","rect"),new XElement(A+"avLst")),new XElement(A+"noFill")),
            new XElement(P+"txBody",new XElement(A+"bodyPr",new XAttribute("wrap","square")),new XElement(A+"lstStyle"),paragraphs));
    }
    public static Slide[] Read(byte[] data)
    {
        if(data.Length>8*1024*1024)throw new IOException("Презентация слишком большая.");
        try {
            using var zip=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read);
            if(zip.Entries.Count>500||zip.Entries.Any(e=>e.Length>4*1024*1024)||zip.Entries.Sum(e=>e.Length)>24*1024*1024||zip.GetEntry("ppt/presentation.xml")==null||zip.GetEntry("[Content_Types].xml")==null)throw new IOException("Некорректный PPTX.");
            var slides=new List<Slide>();
            foreach(var entry in zip.Entries.Where(e=>System.Text.RegularExpressions.Regex.IsMatch(e.FullName,@"^ppt/slides/slide\d+\.xml$")).OrderBy(e=>int.Parse(System.Text.RegularExpressions.Regex.Match(e.FullName,@"\d+").Value))) {
                using var input=entry.Open();using var reader=XmlReader.Create(input,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4*1024*1024});
                var shapes=XDocument.Load(reader).Descendants(P+"sp").Select(s=>string.Join("\n",s.Descendants(A+"p").Select(p=>string.Concat(p.Descendants(A+"t").Select(t=>t.Value))))).ToArray();
                slides.Add(new(shapes.FirstOrDefault()??"Слайд",string.Join("\n",shapes.Skip(1))));
            }
            if(slides.Count is <1 or >100)throw new IOException("Не найдены слайды PPTX.");return slides.ToArray();
        }catch(InvalidDataException){throw new IOException("Это не настоящий PPTX. Старое вложение содержит обычный текст; создай презентацию заново.");}
    }
    public static string Preview(byte[] data)=>"<!doctype html><meta charset=utf-8><style>body{margin:0;padding:24px;background:#07140e;color:#edf4ee;font:18px/1.5 'Segoe UI',sans-serif}.slide{aspect-ratio:16/9;box-sizing:border-box;padding:5%;margin:0 auto 24px;max-width:1100px;background:#09251a;border:1px solid #264a36;border-radius:12px;overflow:auto}h1{font-size:clamp(22px,3vw,38px);margin:0 0 24px}p{white-space:pre-wrap;margin:0;font-size:clamp(14px,2vw,24px)}</style>"+
        string.Join("",Read(data).Select(s=>"<section class=slide><h1>"+WebUtility.HtmlEncode(s.Title)+"</h1><p>"+WebUtility.HtmlEncode(s.Body)+"</p></section>"));
}
