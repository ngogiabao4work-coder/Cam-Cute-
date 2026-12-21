using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace CamWidget {

/// <summary>A window top edge Cam can stand on (DIP).</summary>
struct Surface {
    public IntPtr Hwnd; public double Left,Right,Top;
    public Surface(IntPtr h,double l,double r,double t){Hwnd=h;Left=l;Right=r;Top=t;}
}

/// <summary>Small Win32 helpers: other windows' top edges, the cursor, and user idle time.</summary>
static partial class Desk {
    [StructLayout(LayoutKind.Sequential)] struct RECT{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)] struct POINT{public int X,Y;}
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO{public uint cbSize;public uint dwTime;}
    delegate bool EnumProc(IntPtr hwnd,IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb,IntPtr lParam);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out RECT r);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder s,int max);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    [DllImport("kernel32.dll")] static extern uint GetTickCount();
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out RECT r,int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int v,int size);
    const int GWL_EXSTYLE=-20, WS_EX_TOOLWINDOW=0x80, WS_EX_NOACTIVATE=0x08000000, DWMWA_EXTENDED_FRAME_BOUNDS=9, DWMWA_CLOAKED=14;
    static readonly string[] SkipClasses={"Progman","WorkerW","Shell_TrayWnd","Shell_SecondaryTrayWnd","Windows.UI.Core.CoreWindow","NotifyIconOverflowWindow"};

    /// <summary>Test hook: replaces the live window scan.</summary>
    public static Func<List<Surface>> Override;

    /// <summary>Top edges of ordinary visible windows, in DIP (pixel / scale).</summary>
    public static List<Surface> Surfaces(double scaleX,double scaleY){
        if(Override!=null)return Override();
        var list=new List<Surface>();
        uint me=(uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        try{
            EnumWindows(delegate(IntPtr h,IntPtr l){
                try{
                    if(!IsWindowVisible(h)||IsIconic(h)||IsZoomed(h))return true;
                    uint pid;GetWindowThreadProcessId(h,out pid);if(pid==me)return true;
                    int ex=GetWindowLong(h,GWL_EXSTYLE);
                    if((ex&WS_EX_TOOLWINDOW)!=0||(ex&WS_EX_NOACTIVATE)!=0)return true;
                    if(GetWindowTextLength(h)==0)return true;
                    int cloaked;
                    if(DwmGetWindowAttribute(h,DWMWA_CLOAKED,out cloaked,4)==0 && cloaked!=0)return true;
                    var sb=new StringBuilder(128);GetClassName(h,sb,sb.Capacity);
                    if(Array.IndexOf(SkipClasses,sb.ToString())>=0)return true;
                    RECT r;
                    if(DwmGetWindowAttribute(h,DWMWA_EXTENDED_FRAME_BOUNDS,out r,Marshal.SizeOf(typeof(RECT)))!=0 && !GetWindowRect(h,out r))return true;
                    if(r.Right-r.Left<160||r.Bottom-r.Top<80)return true;
                    list.Add(new Surface(h,r.Left/scaleX,r.Right/scaleX,r.Top/scaleY));
                }catch(Exception){}
                return true;
            },IntPtr.Zero);
        }catch(Exception){}
        return list;
    }

    /// <summary>Cursor position in DIP.</summary>
    public static bool Cursor(double scaleX,double scaleY,out double x,out double y){
        POINT p;x=y=0;
        try{if(!GetCursorPos(out p))return false;}catch(Exception){return false;}
        x=p.X/scaleX;y=p.Y/scaleY;return true;
    }

    /// <summary>Seconds since the user last touched mouse or keyboard.</summary>
    public static double IdleSeconds(){
        double seconds;
        return TryIdle(out seconds)?seconds:0;
    }
    public static bool TryIdle(out double seconds){
        seconds=0;
        try{
            var info=new LASTINPUTINFO{cbSize=(uint)Marshal.SizeOf(typeof(LASTINPUTINFO))};
            if(!GetLastInputInfo(ref info))return false;
            seconds=unchecked(GetTickCount()-info.dwTime)/1000.0;
            return true;
        }catch(Exception){return false;}
    }
}
}
