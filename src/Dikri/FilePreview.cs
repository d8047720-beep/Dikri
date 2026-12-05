using System.IO;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ListAgent;

public sealed class FilePreview : Window
{
    readonly WebView2 browser = new();
    public FilePreview()
    {
        Title = "Просмотр файла";
        Width = 1080;
        Height = 760;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Content = browser;
        Closed += (_, _) => browser.Dispose();
    }

    public async Task Display(FileAttachment file, string profile, CancellationToken ct)
    {
        bool presentation=Path.GetExtension(file.Name).Equals(".pptx",StringComparison.OrdinalIgnoreCase);
        if(presentation)PresentationFile.Read(file.Bytes());
        if(file.IsBinary&&!file.IsImage&&!presentation)throw new IOException("Этот формат можно сохранить кнопкой «Сохранить» в карточке файла и открыть в соответствующем приложении.");
        Title = file.Name + " · Dikri";
        if(file.IsImage){
            ct.ThrowIfCancellationRequested();
            using var input=new MemoryStream(file.Bytes());
            var bitmap=new BitmapImage();
            bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.StreamSource=input;bitmap.EndInit();bitmap.Freeze();
            var image=new Image{Source=bitmap,Stretch=Stretch.Uniform,Margin=new Thickness(12)};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            Content=new Border{Background=new SolidColorBrush(Color.FromRgb(20,21,25)),Child=image};
            Show();return;
        }
        Show();
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(profile, "preview"));
            ct.ThrowIfCancellationRequested();
            if (!IsVisible) throw new OperationCanceledException("Окно просмотра закрыто.");
            await browser.EnsureCoreWebView2Async(environment);
            var core = browser.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, e) => e.Cancel = true;
            bool initialNavigation = true;
            string navigation = "";
            core.NavigationStarting += (_, e) => {
                navigation = e.Uri[..Math.Min(60,e.Uri.Length)];
                e.Cancel = !initialNavigation;
                initialNavigation = false;
            };
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, e) =>
            {
                if (!e.Request.Uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) &&
                    !e.Request.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
                    e.Response = environment.CreateWebResourceResponse(null, 403, "Blocked", "");
            };
            string extension = Path.GetExtension(file.Name).ToLowerInvariant();
            string document = presentation ? PresentationFile.Preview(file.Bytes()) : extension is ".html" or ".htm" ? file.Content :
                "<!doctype html><meta charset=utf-8><style>body{background:#111615;color:#e9ebe9;font:14px/1.6 Consolas;margin:24px}pre{white-space:pre-wrap;overflow-wrap:anywhere}</style><pre>" +
                WebUtility.HtmlEncode(file.Content) + "</pre>";
            // Sandboxed content has an opaque origin and no access to the application bridge or local files.
            string page = "<!doctype html><meta charset=utf-8><meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; frame-src about:; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; font-src data:; connect-src 'none'; form-action 'none'\">" +
                "<style>html,body{height:100%;margin:0}iframe{width:100%;height:100%;border:0}</style>" +
                "<iframe title=\"Просмотр файла\" sandbox=\"allow-scripts\" srcdoc=\"" + WebUtility.HtmlEncode(document) + "\"></iframe>";
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Loaded(object? sender, CoreWebView2NavigationCompletedEventArgs e)
            {
                if (e.IsSuccess) loaded.TrySetResult();
                else loaded.TrySetException(new IOException("Не удалось открыть просмотр файла. "+e.WebErrorStatus+" "+navigation));
            }
            core.NavigationCompleted += Loaded;
            try
            {
                core.NavigateToString(page);
                await loaded.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
            }
            finally { core.NavigationCompleted -= Loaded; }
        }
        catch { Close(); throw; }
    }
}
