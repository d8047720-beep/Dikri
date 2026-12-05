using System.Diagnostics;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace ListAgent;

public static class Commands
{
    public static string PowerShell => Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
    public static Task<(int code,string output,bool truncated)> Shell(string cwd,string command,Action<string> print,CancellationToken ct) =>
        Run(cwd,PowerShell,["-NoLogo","-NoProfile","-NonInteractive","-OutputFormat","Text","-Command","[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); $ProgressPreference='SilentlyContinue';\n"+command],print,ct,keepOutputTail:true);
    public static async Task<(int code,string output,bool truncated)> Run(string cwd,string executable,string[] args,Action<string> print,CancellationToken ct,bool keepOutputTail=false)
    {
        var info=new ProcessStartInfo(executable){WorkingDirectory=cwd,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        foreach(var arg in args)info.ArgumentList.Add(arg);
        using var proc=Process.Start(info)??throw new IOException("Процесс не запустился.");
        proc.StandardInput.Close();
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(90));
        using var kill=timeout.Token.Register(()=>{try{proc.Kill(true);}catch(InvalidOperationException){}});
        var output=new CommandOutput(keepOutputTail); int shown=0;
        async Task Drain(StreamReader stream){
            char[] buf=new char[2048]; int n;
            while((n=await stream.ReadAsync(buf,timeout.Token))>0){
                string part=new(buf,0,n);
                lock(output) output.Append(part);
                if(Interlocked.Add(ref shown,n)<200000)print(part);
            }
        }
        await Task.WhenAll(Drain(proc.StandardOutput),Drain(proc.StandardError),proc.WaitForExitAsync(timeout.Token));
        return(proc.ExitCode,output.ToString(),output.Truncated);
    }
}

public sealed class LocalTerminal : IDisposable
{
    public bool IsRunning=>!disposed&&!process.HasExited;
    readonly Process process;
    readonly StringBuilder line=new();
    readonly Action<string> print;
    readonly bool cmd;
    bool disposed;
    public LocalTerminal(string cwd,bool cmd,Action<string> output)
    {
        this.cmd=cmd;print=output;
        var info=new ProcessStartInfo(cmd?Path.Combine(Environment.SystemDirectory,"cmd.exe"):Commands.PowerShell){
            WorkingDirectory=cwd,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardInputEncoding=new UTF8Encoding(false),
            StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        if(cmd){info.ArgumentList.Add("/D");info.ArgumentList.Add("/Q");}
        else foreach(var arg in new[]{"-NoLogo","-NoProfile","-NonInteractive","-Command","-"})info.ArgumentList.Add(arg);
        process=Process.Start(info)??throw new IOException("Не удалось открыть оболочку.");
        process.OutputDataReceived+=(_,e)=>{if(e.Data!=null&&!disposed)print(e.Data+"\r\n");};
        process.ErrorDataReceived+=(_,e)=>{if(e.Data!=null&&!disposed)print(e.Data+"\r\n");};
        process.BeginOutputReadLine();process.BeginErrorReadLine();
        process.StandardInput.WriteLine(cmd?"chcp 65001 >nul":"[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); [Console]::InputEncoding=[Text.UTF8Encoding]::new($false)");
        print(cwd+"\r\n");
    }
    public void Input(string s)
    {
        if(process.HasExited)throw new IOException("Сеанс завершён.");
        foreach(char c in s.Replace("\r\n","\r")){
            if(c is '\r' or '\n'){print("\r\n");process.StandardInput.WriteLine(line.ToString());line.Clear();}
            else if(c=='\u007f'||c=='\b'){if(line.Length>0){line.Length--;print("\b \b");}}
            else if(c>=' '){line.Append(c);print(c.ToString());}
        }
    }
    public void Resize(int cols,int rows) {}
    public void Dispose(){disposed=true;try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}process.Dispose();}
}
