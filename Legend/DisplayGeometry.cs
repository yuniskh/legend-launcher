using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

public static class DisplayGeometry
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    public static void ThemeLauncherCaption(IntPtr window)
    {
        int dark = 1;
        int color = 0x00160F11; // DWM uses COLORREF (BGR).
        if (DwmSetWindowAttribute(window, 20, ref dark, sizeof(int)) != 0)
            DwmSetWindowAttribute(window, 19, ref dark, sizeof(int));
        DwmSetWindowAttribute(window, 35, ref color, sizeof(int));
    }

    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }

    public sealed class Measurement
    {
        public int ProcessId, Awareness, WindowDpi, MonitorScale, LogicalWidth, LogicalHeight;
        public int PhysicalWidth, PhysicalHeight, MonitorWidth, MonitorHeight, OriginX, OriginY;
    }

    [DllImport("user32")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
    [DllImport("user32")] static extern IntPtr GetWindowDpiAwarenessContext(IntPtr hwnd);
    [DllImport("user32")] static extern int GetAwarenessFromDpiAwarenessContext(IntPtr ctx);
    [DllImport("user32")] static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32")] static extern bool GetClientRect(IntPtr hwnd, out Rect r);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr hwnd, out Rect r);
    [DllImport("user32")] static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
    [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32", CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32")] static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32", SetLastError=true)] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();

    static void Require(bool ok, string operation)
    {
        if (!ok) throw new InvalidOperationException(operation);
    }
    public static IntPtr FindWindow(int pid)
    {
        using (Process process=Process.GetProcessById(pid)) {
            for(int i=0;i<100;i++) {
                process.Refresh();
                if (process.HasExited) break;
                if (process.MainWindowHandle!=IntPtr.Zero) return process.MainWindowHandle;
                Thread.Sleep(100);
            }
        }
        throw new InvalidOperationException("Process has no visible main window.");
    }
    public static Measurement Read(IntPtr hwnd)
    {
        var m=new Measurement();
        uint pid;
        Require(GetWindowThreadProcessId(hwnd,out pid)!=0,"No window for this handle.");
        m.ProcessId=(int)pid;
        IntPtr context=GetWindowDpiAwarenessContext(hwnd);
        IntPtr old=SetThreadDpiAwarenessContext(context);
        Require(old!=IntPtr.Zero,"Cannot select the window's DPI context.");
        try {
            Rect r;
            Require(GetClientRect(hwnd,out r),"Cannot read logical client.");
            m.LogicalWidth=r.Right-r.Left; m.LogicalHeight=r.Bottom-r.Top;
            m.Awareness=GetAwarenessFromDpiAwarenessContext(context); m.WindowDpi=(int)GetDpiForWindow(hwnd);
            Require(SetThreadDpiAwarenessContext(new IntPtr(-4))!=IntPtr.Zero,"Cannot select per-monitor v2.");
            Require(GetClientRect(hwnd,out r),"Cannot read physical client.");
            m.PhysicalWidth=r.Right-r.Left; m.PhysicalHeight=r.Bottom-r.Top;
            Point origin=new Point(); Require(ClientToScreen(hwnd,ref origin),"Cannot read client origin.");
            m.OriginX=origin.X; m.OriginY=origin.Y;
            IntPtr mon=MonitorFromWindow(hwnd,2);
            var info=new MonitorInfo(); info.Size=Marshal.SizeOf(typeof(MonitorInfo));
            Require(GetMonitorInfo(mon,ref info),"Cannot read containing monitor.");
            m.MonitorWidth=info.Monitor.Right-info.Monitor.Left; m.MonitorHeight=info.Monitor.Bottom-info.Monitor.Top;
            Require(SetThreadDpiAwarenessContext(new IntPtr(-1))!=IntPtr.Zero,"Cannot select logical desktop coordinates.");
            Require(GetMonitorInfo(mon,ref info),"Cannot read logical monitor extent.");
            int logicalMonitorWidth=info.Monitor.Right-info.Monitor.Left;
            Require(logicalMonitorWidth>0,"Empty monitor rectangle.");
            m.MonitorScale=(int)Math.Round(100.0*m.MonitorWidth/logicalMonitorWidth);
            return m;
        } finally {SetThreadDpiAwarenessContext(old);}
    }

    public static Measurement FitAwareClient(IntPtr hwnd,int width,int height)
    {
        if (IsZoomed(hwnd)||IsIconic(hwnd)) throw new InvalidOperationException("Requires an ordinary window.");
        Measurement current=Read(hwnd);
        Require(current.Awareness>=1,"Start the intended child process with HIGHDPIAWARE first.");
        IntPtr old=SetThreadDpiAwarenessContext(new IntPtr(-4));
        Require(old!=IntPtr.Zero,"Cannot select per-monitor v2.");
        try {
            for(int i=0;i<3;i++){
                if(current.PhysicalWidth==width && current.PhysicalHeight==height)return current;
                Rect frame;
                Require(GetWindowRect(hwnd,out frame),"Cannot read window frame.");
                int w=frame.Right-frame.Left + width-current.PhysicalWidth;
                int h=frame.Bottom-frame.Top + height-current.PhysicalHeight;
                Require(SetWindowPos(hwnd,IntPtr.Zero,0,0,w,h,0x0216),"Could not size the client.");
                Thread.Sleep(110);
                current=Read(hwnd);
            }
            if(current.PhysicalWidth!=width||current.PhysicalHeight!=height)
                throw new InvalidOperationException("Window did not hold the requested client dimensions.");
            return current;
        } finally {SetThreadDpiAwarenessContext(old);}
    }
}
