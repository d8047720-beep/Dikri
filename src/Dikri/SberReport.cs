using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace ListAgent;

public sealed record ReportSheet(string Name,string[] Headers,string[][] Rows);
public sealed record ReportModel(string Model,long Used);
public sealed record SberUsageReport(string FileName,DateTimeOffset ImportedAt,long Used,int Rows,ReportModel[] Models);

public static class SberReport
{
    static readonly XNamespace X="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static readonly XNamespace R="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    static string Key(string value)=>Regex.Replace(value.ToLowerInvariant().Replace('ё','е'),@"[^\p{L}\p{N}]","");
    public static bool TokenHeader(string value)=>Key(value) is "токены" or "токенов" or "количествотокенов" or
        "использованотокенов" or "всеготокенов" or "потреблениетокенов" or "tokens" or "totaltokens" or "usedtokens";
    static XDocument Xml(ZipArchive zip,string path)
    {
        var entry=zip.GetEntry(path)??throw new IOException("В отчёте отсутствует таблица Excel.");
        if(entry.Length>8*1024*1024)throw new IOException("Таблица отчёта слишком большая. Выгрузи меньший период.");
        using var stream=entry.Open();
        using var reader=XmlReader.Create(stream,new XmlReaderSettings {DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=8*1024*1024});
        return XDocument.Load(reader);
    }
    public static ReportSheet[] Read(string path)
    {
        if(new FileInfo(path).Length>12*1024*1024)throw new IOException("Отчёт должен быть не больше 12 МиБ.");
        using var zip=ZipFile.OpenRead(path);
        if(zip.Entries.Count>500||zip.Entries.Any(e=>e.Length>8*1024*1024)||zip.Entries.Sum(e=>e.Length)>32*1024*1024)throw new IOException("Отчёт слишком большой.");
        var strings=zip.GetEntry("xl/sharedStrings.xml")==null?[]:Xml(zip,"xl/sharedStrings.xml").Descendants(X+"si")
            .Select(si=>string.Concat(si.Descendants(X+"t").Select(t=>t.Value))).ToArray();
        var workbook=Xml(zip,"xl/workbook.xml");
        var rels=Xml(zip,"xl/_rels/workbook.xml.rels").Root!.Elements().Where(e=>(string?)e.Attribute("TargetMode")!="External")
            .ToDictionary(e=>(string)e.Attribute("Id")!,e=>(string)e.Attribute("Target")!);
        var result=new List<ReportSheet>();
        foreach(var sheet in workbook.Descendants(X+"sheet").Take(8)) {
            if(!rels.TryGetValue((string?)sheet.Attribute(R+"id")??"",out var target))continue;
            var sheetPath=target.StartsWith('/')?target.TrimStart('/') : "xl/"+target;
            if(sheetPath.Contains("..")||!sheetPath.StartsWith("xl/worksheets/",StringComparison.Ordinal))continue;
            var rows=new List<string[]>();
            foreach(var row in Xml(zip,sheetPath).Descendants(X+"row")) {
                if(rows.Count>=50000)throw new IOException("В отчёте больше 50 000 строк. Выгрузи меньший период.");
                var cells=new SortedDictionary<int,string>();
                foreach(var cell in row.Elements(X+"c")) {
                    int column=0;
                    foreach(var c in ((string?)cell.Attribute("r")??"")) {if(c<'A'||c>'Z'||column>96)break;column=column*26+c-'A'+1;}
                    if(column is <1 or >96)continue;
                    var value=(string?)cell.Element(X+"v")??string.Concat(cell.Descendants(X+"t").Select(t=>t.Value));
                    if((string?)cell.Attribute("t")=="s") {
                        if(!int.TryParse(value,out int at)||at<0||at>=strings.Length)throw new IOException("Повреждён текст в отчёте.");
                        value=strings[at];
                    }
                    if(value.Length>2000)throw new IOException("В отчёте слишком длинная ячейка.");
                    cells[column-1]=value.Trim();
                }
                if(cells.Count==0||cells.Values.All(string.IsNullOrEmpty))continue;
                var values=new string[cells.Keys.Max()+1];Array.Fill(values,"");foreach(var cell in cells)values[cell.Key]=cell.Value;
                rows.Add(values);
            }
            int header=rows.FindIndex(row=>row.Count(value=>!string.IsNullOrWhiteSpace(value))>=2&&row.Any(TokenHeader));
            if(header<0)header=rows.FindIndex(row=>row.Count(value=>!string.IsNullOrWhiteSpace(value))>=2&&row.Any(value=>Key(value) is "модель" or "услуга" or "количество" or "model" or "quantity"));
            if(header<0)continue;
            var headers=rows[header].Select((s,i)=>s.Length==0?"Столбец "+(i+1):s).ToArray();
            result.Add(new((string?)sheet.Attribute("name")??"Таблица",headers,rows.Skip(header+1).ToArray()));
        }
        if(result.Count==0)throw new IOException("Не найдена таблица потребления. Выгрузи XLSX из раздела «Статистика использования» Сбера.");
        return result.ToArray();
    }
    public static int GuessModel(ReportSheet sheet)=>Array.FindIndex(sheet.Headers,h=>Key(h) is "модель" or "наименованиемодели" or "услуга" or "model" or "service");
    public static int GuessUnit(ReportSheet sheet)=>Array.FindIndex(sheet.Headers,h=>Key(h) is "единицаизмерения" or "едизмерения" or "единицы" or "unit" or "units");
    public static int GuessTokens(ReportSheet sheet)
    {
        int exact=Array.FindIndex(sheet.Headers,TokenHeader);
        return exact>=0?exact:GuessUnit(sheet)>=0?Array.FindIndex(sheet.Headers,h=>Key(h) is "количество" or "потребление" or "quantity" or "amount"):-1;
    }
    public static SberUsageReport Summarize(string name,ReportSheet sheet,int tokens,int model,int unit)
    {
        if(tokens<0||tokens>=sheet.Headers.Length||model< -1||model>=sheet.Headers.Length||unit< -1||unit>=sheet.Headers.Length||model==tokens||unit==tokens||model>=0&&model==unit)
            throw new IOException("Проверь выбранные столбцы отчёта.");
        if(Regex.IsMatch(sheet.Headers[tokens],"стоим|руб|cost|price|сумма",RegexOptions.IgnoreCase))
            throw new IOException("Выбран денежный столбец. Выбери количество использованных токенов.");
        if(unit<0&&!Regex.IsMatch(sheet.Headers[tokens],"токен|token",RegexOptions.IgnoreCase))
            throw new IOException("Для столбца количества укажи единицу измерения, чтобы не смешать токены с другими услугами.");
        var groups=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);int count=0;
        string Value(string[] row,int index)=>index>=0&&index<row.Length?row[index]:"";
        foreach(var row in sheet.Rows) {
            if(row.Any(v=>Regex.IsMatch(v,@"^(?:итого|всего|total|grand total)(?:\s|:|$)",RegexOptions.IgnoreCase)))continue;
            if(Key(Value(row,tokens))==Key(sheet.Headers[tokens]))continue;
            if(unit>=0&&!Regex.IsMatch(Value(row,unit),"токен|token",RegexOptions.IgnoreCase))continue;
            var raw=Value(row,tokens);if(string.IsNullOrWhiteSpace(raw))continue;
            raw=Regex.Replace(raw,@"[\s\u00a0\u202f]","").Replace(',','.');
            if(!decimal.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out var number)||number<0||number!=decimal.Truncate(number)||number>1_000_000_000_000)
                throw new IOException("В столбце токенов есть неподходящие значения. Проверь столбец или выбери другую таблицу.");
            var label=Value(row,model);if(label.Length==0)label="Все модели";
            try{groups[label]=checked(groups.GetValueOrDefault(label)+(long)number);}catch(OverflowException){throw new IOException("Сумма в отчёте слишком большая.");}
            count++;
            if(groups.Count>200)throw new IOException("Слишком много групп. Выбери столбец с моделью или услугой.");
        }
        if(count==0)throw new IOException("В выбранных столбцах нет строк потребления токенов.");
        var models=groups.Select(g=>new ReportModel(g.Key,g.Value)).ToArray();
        long total=models.Sum(m=>m.Used);
        if(total>9_000_000_000_000_000)throw new IOException("Сумма в отчёте слишком большая.");
        return new(Path.GetFileName(name),DateTimeOffset.Now,total,count,models);
    }
}
