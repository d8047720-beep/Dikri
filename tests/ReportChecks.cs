using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security;
using ListAgent;

static class ReportChecks
{
    static void Check(bool value,string label){if(!value)throw new Exception(label);Console.WriteLine("OK "+label);}
    public static void Run()
    {
        var root=Path.GetFullPath("work/report-check-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var path=Path.Combine(root,"sber.xlsx");
        using(var zip=ZipFile.Open(path,ZipArchiveMode.Create)) {
            void Add(string name,string text){using var writer=new StreamWriter(zip.CreateEntry(name).Open());writer.Write(text);}
            Add("xl/workbook.xml","""
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Статистика" sheetId="1" r:id="rId1"/></sheets></workbook>
                """);
            Add("xl/_rels/workbook.xml.rels","""
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>
                """);
            var rows=new[]{new[]{"Токены"},new[]{"Модель","Количество","Единица измерения","Стоимость"},
                new[]{"GigaChat-2","1 000","токен","2,5"},new[]{"GigaChat-2","2000","токен","5"},
                new[]{"text2image","1","изображение","3"},new[]{"GigaChat-3-Ultra","500","токен","2"},
                new[]{"Итого по моделям","3500","токен","9,5"}};
            var xml="<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>";
            for(int r=0;r<rows.Length;r++) {
                xml+="<row r=\""+(r+1)+"\">";
                for(int c=0;c<rows[r].Length;c++)xml+="<c r=\""+(char)('A'+c)+(r+1)+"\" t=\"inlineStr\"><is><t>"+SecurityElement.Escape(rows[r][c])+"</t></is></c>";
                xml+="</row>";
            }
            Add("xl/worksheets/sheet1.xml",xml+"</sheetData></worksheet>");
        }
        var sheet=SberReport.Read(path).Single();
        Check(SberReport.GuessTokens(sheet)==1&&SberReport.GuessUnit(sheet)==2&&SberReport.GuessModel(sheet)==0,"report detects quantities and token units rather than money column");
        var report=SberReport.Summarize("sber.xlsx",sheet,1,0,2);
        Check(report.Used==3500&&report.Rows==3&&report.Models.Single(x=>x.Model=="GigaChat-2").Used==3000,"report totals exclude images and subtotal rows");
        var store=new Store(Path.Combine(root,"profile"));store.SaveSberReport(report);
        Check(store.ReadSberReport()?.Used==3500,"provider report aggregate survives restart");
        try{SberReport.Summarize("bad.xlsx",sheet with{Rows=[new[]{"model","oops","токен"}]},1,0,2);throw new Exception("Text treated as token count");}catch(IOException){}
        try{SberReport.Summarize("bad.xlsx",sheet with{Rows=[new[]{"model","-1","токен"}]},1,0,2);throw new Exception("Negative count accepted");}catch(IOException){}
        try{SberReport.Summarize("bad.xlsx",sheet,-1,0,2);throw new Exception("Missing mapping accepted");}catch(IOException){}
        try{SberReport.Summarize("bad.xlsx",sheet,3,0,2);throw new Exception("Money treated as tokens");}catch(IOException){}
        try{SberReport.Summarize("bad.xlsx",sheet,1,0,-1);throw new Exception("Mixed units accepted");}catch(IOException){}
        Check(store.ReadSberReport()?.Used==3500,"invalid import cannot overwrite previous provider report");
        Check(typeof(GigaClient).Assembly.GetName().Name=="Dikri"&&typeof(GigaClient).Assembly.GetCustomAttribute<AssemblyTitleAttribute>()?.Title=="Dikri","binary and file title are Dikri rather than ListAgent");
    }
}
