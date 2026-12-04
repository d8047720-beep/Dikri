using System.IO;

namespace ListAgent;

public static class GitTools
{
    public static string Executable()=>new[]{
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Git","cmd","git.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Git","cmd","git.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Git","cmd","git.exe")
    }.FirstOrDefault(File.Exists)??throw new IOException("Git не найден в стандартной папке установки.");
    public static async Task<string> Read(FileService files,string operation,string path,CancellationToken ct)
    {
        var git=Executable();
        async Task<string> Run(params string[] args)
        {
            var result=await Commands.Run(files.Root,git,["--no-pager","--no-optional-locks","--no-lazy-fetch","--literal-pathspecs","-c","core.fsmonitor=false","-c","core.hooksPath=NUL","-c","core.quotepath=false",..args],_=>{},ct);
            if(result.code!=0)throw new IOException("Git: "+result.output);
            return result.output;
        }
        var root=(await Run("rev-parse","--show-toplevel")).Trim();
        if(!Path.GetFullPath(root).Equals(files.Root,StringComparison.OrdinalIgnoreCase))throw new IOException("Открой корень Git-репозитория.");
        if(operation=="status")return await Run("status","--short","--branch","--ignore-submodules=all");
        if(operation is not ("diff" or "cached"))throw new IOException("Неизвестная операция чтения Git.");
        if(string.IsNullOrWhiteSpace(path))throw new IOException("Укажи конкретный файл для сравнения.");
        var normalized=files.Relative(files.Resolve(path));
        var tracked=(await Run("ls-files","-z","--error-unmatch","--",normalized)).Split('\0',StringSplitOptions.RemoveEmptyEntries);
        if(tracked.Length!=1||!tracked[0].Equals(normalized,StringComparison.OrdinalIgnoreCase))throw new IOException("Выбери один отслеживаемый файл.");
        return operation=="cached"?await Run("diff","--cached","--no-ext-diff","--no-textconv","--",normalized)
            :await Run("diff","--no-ext-diff","--no-textconv","--",normalized);
    }
}
