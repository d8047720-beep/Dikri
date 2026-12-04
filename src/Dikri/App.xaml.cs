using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

namespace ListAgent;

public partial class App : Application
{
    Mutex? single;
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr handle, int command);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr handle);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string id);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        SetCurrentProcessExplicitAppUserModelID("Dikri.Desktop");
        single = new Mutex(true, @"Local\List.GigaAgent.UI", out bool first);
        if (!first)
        {
            using var self = Process.GetCurrentProcess();
            foreach (var process in Process.GetProcesses().Where(p => p.ProcessName is "ListAgent" or "Dikri"))
            {
                using (process)
                {
                    if (process.Id == self.Id || process.MainWindowHandle == IntPtr.Zero) continue;
                    if (IsIconic(process.MainWindowHandle)) ShowWindow(process.MainWindowHandle, 9);
                    SetForegroundWindow(process.MainWindowHandle);
                    break;
                }
            }
            Shutdown();
            return;
        }
        try { new StudioWindow().Show(); }
        catch (Exception ex) { MessageBox.Show(Errors.Describe(ex), "Dikri"); Shutdown(1); }
    }
    protected override void OnExit(ExitEventArgs e) { single?.Dispose(); base.OnExit(e); }
}
