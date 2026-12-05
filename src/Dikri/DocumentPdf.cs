using System.IO;
using System.Net;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ListAgent;

public static class DocumentPdf
{
    public static Task<FileAttachment> Create(string name,string title,string content,string profile,CancellationToken ct)
    {
        ArtifactFiles.ValidateDocument(name,title,content);
        if(Application.Current is Application app)return app.Dispatcher.InvokeAsync(()=>Render(name,title,content,profile,ct)).Task.Unwrap();
        var result=new TaskCompletionSource<FileAttachment>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>{
            var dispatcher=Dispatcher.CurrentDispatcher;
            dispatcher.BeginInvoke(new Action(async()=>{
                try{result.TrySetResult(await Render(name,title,content,profile,ct));}
                catch(OperationCanceledException) when(ct.IsCancellationRequested){result.TrySetCanceled(ct);}
                catch(Exception ex){result.TrySetException(ex);}
                finally{dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);}
            }));
            Dispatcher.Run();
        }){IsBackground=true,Name="Dikri PDF"};
        thread.SetApartmentState(ApartmentState.STA);thread.Start();return result.Task;
    }
    static async Task<FileAttachment> Render(string name,string title,string content,string profile,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);limit.CancelAfter(TimeSpan.FromSeconds(60));
        var browser=new WebView2();var window=new Window{Content=browser,Width=816,Height=1056,Opacity=0,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None};
        try{
            window.Show();
            var environment=await CoreWebView2Environment.CreateAsync(null,Path.Combine(profile,"pdf-renderer"));
            limit.Token.ThrowIfCancellationRequested();await browser.EnsureCoreWebView2Async(environment);
            var core=browser.CoreWebView2;
            core.Settings.IsScriptEnabled=false;core.Settings.AreHostObjectsAllowed=false;core.Settings.IsWebMessageEnabled=false;
            core.Settings.AreDevToolsEnabled=false;core.Settings.AreDefaultContextMenusEnabled=false;
            core.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
            core.NewWindowRequested+=(_,e)=>e.Handled=true;core.DownloadStarting+=(_,e)=>e.Cancel=true;
            core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
            core.WebResourceRequested+=(_,e)=>{if(!e.Request.Uri.StartsWith("about:",StringComparison.OrdinalIgnoreCase))e.Response=environment.CreateWebResourceResponse(null,403,"Blocked","");};
            var loaded=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            core.NavigationCompleted+=(_,e)=>{if(e.IsSuccess)loaded.TrySetResult();else loaded.TrySetException(new IOException("Не удалось подготовить PDF."));};
            core.NavigateToString("<!doctype html><meta charset=utf-8><meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'; form-action 'none'\"><title>"+WebUtility.HtmlEncode(title)+"</title><style>@page{size:A4}body{font:12pt/1.55 'Segoe UI',sans-serif;color:#14251e}h1{font-size:25pt;line-height:1.2;color:#245947}p{white-space:pre-wrap;overflow-wrap:anywhere;orphans:3;widows:3}</style><h1>"+WebUtility.HtmlEncode(title)+"</h1>"+string.Join("",content.ReplaceLineEndings("\n").Split('\n').Select(line=>"<p>"+WebUtility.HtmlEncode(line)+"</p>")));
            await loaded.Task.WaitAsync(limit.Token);
            var settings=environment.CreatePrintSettings();settings.PageWidth=8.27;settings.PageHeight=11.69;settings.MarginTop=.65;settings.MarginBottom=.65;settings.MarginLeft=.65;settings.MarginRight=.65;settings.ShouldPrintBackgrounds=true;
            using var stream=await core.PrintToPdfStreamAsync(settings).WaitAsync(limit.Token);
            using var output=new MemoryStream();var chunk=new byte[16384];int count;
            while((count=await stream.ReadAsync(chunk,limit.Token))>0){if(output.Length+count>ArtifactFiles.Limit)throw new IOException("PDF больше 8 МиБ.");output.Write(chunk,0,count);}
            return ArtifactFiles.Binary(name,output.ToArray());
        }catch(OperationCanceledException) when(!ct.IsCancellationRequested){throw new IOException("Локальный рендерер PDF не успел завершить создание файла за минуту.");}
        finally{browser.Dispose();window.Close();}
    }
}
