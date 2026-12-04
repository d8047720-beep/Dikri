using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace ListAgent;

/// <summary>Keep custom chrome inside the current monitor's working area.</summary>
public sealed class WindowFrame : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct Point {public int X,Y;public Point(int x,int y){X=x;Y=y;}}
    [StructLayout(LayoutKind.Sequential)] struct Rect {public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo {public int Size;public Rect Monitor,Work;public uint Flags;}
    [StructLayout(LayoutKind.Sequential)] struct MinMaxInfo {public Point Reserved,MaxSize,MaxPosition,MinTrackSize,MaxTrackSize;}
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr handle,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr handle,ref MonitorInfo info);
    readonly Window window;
    readonly HwndSource source;
    public WindowFrame(Window window)
    {
        this.window=window;
        source=HwndSource.FromHwnd(new WindowInteropHelper(window).Handle)??throw new InvalidOperationException("Окно ещё не создано.");
        source.AddHook(HandleMessage);
    }
    IntPtr HandleMessage(IntPtr handle,int message,IntPtr wParam,IntPtr lParam,ref bool handled)
    {
        if(message!=0x0024)return IntPtr.Zero; // WM_GETMINMAXINFO; coordinates are native monitor pixels.
        var monitor=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
        if(!GetMonitorInfoW(MonitorFromWindow(handle,2),ref monitor))return IntPtr.Zero;
        var info=Marshal.PtrToStructure<MinMaxInfo>(lParam);
        info.MaxPosition=new(monitor.Work.Left-monitor.Monitor.Left,monitor.Work.Top-monitor.Monitor.Top);
        info.MaxSize=new(monitor.Work.Right-monitor.Work.Left,monitor.Work.Bottom-monitor.Work.Top);
        var dpi=VisualTreeHelper.GetDpi(window);
        info.MinTrackSize=new((int)Math.Ceiling(window.MinWidth*dpi.DpiScaleX),(int)Math.Ceiling(window.MinHeight*dpi.DpiScaleY));
        Marshal.StructureToPtr(info,lParam,false);handled=true;return IntPtr.Zero;
    }
    public void Dispose()=>source.RemoveHook(HandleMessage);
}
