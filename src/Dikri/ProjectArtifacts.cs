using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace ListAgent;

public static class ProjectArtifacts
{
    public static FileAttachment AttachFile(FileService files,string path)
    {
        if(Path.GetExtension(path).Equals(".pptx",StringComparison.OrdinalIgnoreCase)) {
            var bytes=files.ReadBytes(path);PresentationFile.Read(bytes);
            return new(Guid.NewGuid(),Path.GetFileName(files.Resolve(path)),Convert.ToBase64String(bytes),PresentationFile.MediaType);
        }
        var doc=files.Read(path);
        if(doc.Truncated)throw new IOException("Файл больше 1 МиБ. Выбери файл меньшего размера.");
        return new(Guid.NewGuid(),Path.GetFileName(files.Resolve(path)),doc.Text);
    }
    public static FileAttachment Archive(FileService files,string name,string paths,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(name)||name.Length>120||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||!name.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)||name.EndsWith(' ')||Regex.IsMatch(name,@"^(con|prn|aux|nul|com[1-9]|lpt[1-9])\.",RegexOptions.IgnoreCase))throw new IOException("Укажи обычное имя архива с расширением .zip, без пути.");
        var selected=paths.ReplaceLineEndings("\n").Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        if(selected.Length is 0 or >50)throw new IOException("Выбери от 1 до 50 файлов, по одному пути на строку.");
        var entries=selected.Select(path=>files.Relative(files.Resolve(path))).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(entries.Any(path=>path.Length==0||Path.IsPathRooted(path)||path.Split('/').Any(part=>part is "." or "..")))throw new IOException("Недопустимый путь в архиве.");
        using var buffer=new MemoryStream();long total=0;
        using(var archive=new ZipArchive(buffer,ZipArchiveMode.Create,true))
            foreach(var path in entries)
            {
                ct.ThrowIfCancellationRequested();
                var bytes=files.ReadBytes(path);total+=bytes.Length;
                if(total>8*1024*1024)throw new IOException("Общий размер выбранных файлов больше 8 МиБ.");
                using var output=archive.CreateEntry(path,CompressionLevel.Fastest).Open();output.Write(bytes);
            }
        return new(Guid.NewGuid(),name,Convert.ToBase64String(buffer.ToArray()),"application/zip");
    }
}
