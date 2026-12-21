using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace CamWidget {
internal sealed class PixelScope : IDisposable {
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
    readonly IntPtr previous;
    public PixelScope(){
        previous=SetThreadDpiAwarenessContext(new IntPtr(-4));
        if(previous==IntPtr.Zero)throw new InvalidOperationException();
    }
    public void Dispose(){SetThreadDpiAwarenessContext(previous);}
}

internal sealed class WatchSource {
    [StructLayout(LayoutKind.Sequential)] struct Bounds {
        public int Left,Top,Right,Bottom;
        public Rectangle Rect {get{return Rectangle.FromLTRB(Left,Top,Right,Bottom);}}
    }
    delegate bool Visitor(IntPtr window,IntPtr param);
    [DllImport("user32.dll")]static extern bool EnumWindows(Visitor visit,IntPtr data);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out Bounds rect);
    [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr window,out Bounds rect);
    [DllImport("user32.dll")]static extern bool ClientToScreen(IntPtr window,ref Point point);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
    [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")]static extern bool GetWindowDisplayAffinity(IntPtr window,out uint affinity);
    [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr window,int index);
    [DllImport("user32.dll")]static extern IntPtr MonitorFromRect(ref Bounds rect,int flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr window,StringBuilder name,int length);
    [DllImport("user32.dll")]internal static extern bool GetPhysicalCursorPos(out Point point);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr window,int attribute,out int value,int size);
    [DllImport("dwmapi.dll")]internal static extern int DwmFlush();
    public readonly Rectangle Area;
    internal bool Matches(IntPtr expected){return handle==expected;}
    readonly IntPtr handle,monitor;
    readonly uint process,dpi;
    readonly long started;
    readonly Rectangle bounds;
    readonly Func<CamSettings> settings;
    static readonly int Self=Process.GetCurrentProcess().Id;
    public static string SizeError(Rectangle r){
        if(r.Width<16 || r.Height<12)return "Chọn ít nhất 16 × 12 pixel.";
        if(r.Width>2400 || r.Height>1600 || r.Width*r.Height>2000000)return "Tối đa 2 triệu pixel, rộng 2400 và cao 1600.";
        return "";
    }
    static IntPtr ScreenOf(Rectangle area){
        var rect=new Bounds{Left=area.Left,Top=area.Top,Right=area.Right,Bottom=area.Bottom};
        return MonitorFromRect(ref rect,0);
    }
    static IntPtr Visible(Rectangle area,IntPtr overlay=default(IntPtr)){
        IntPtr target=IntPtr.Zero;
        EnumWindows(delegate(IntPtr hwnd,IntPtr unused){
            Bounds box;
            if(hwnd==overlay)return true;
            if(!IsWindowVisible(hwnd) || IsIconic(hwnd) || !GetWindowRect(hwnd,out box) || !box.Rect.IntersectsWith(area))return true;
            int cloaked;
            if(DwmGetWindowAttribute(hwnd,14,out cloaked,4)==0 && cloaked!=0)return true;
            if(box.Rect.Contains(area))target=hwnd;
            return false;
        },IntPtr.Zero);
        return target;
    }
    public WatchSource(Rectangle area,Func<CamSettings> prefs,IntPtr overlay=default(IntPtr)){
        Area=area;settings=prefs;
        if(SizeError(area)!="")throw new ArgumentException();
        using(new PixelScope()){
            monitor=ScreenOf(area);
            if(monitor==IntPtr.Zero || !Screen.FromRectangle(area).Bounds.Contains(area))throw new ArgumentException();
            handle=Visible(area,overlay);
            Bounds box;
            if(handle==IntPtr.Zero || !GetWindowRect(handle,out box) || GetWindowThreadProcessId(handle,out process)==0 ||
               process==Self)throw new InvalidOperationException();
            bounds=box.Rect;
            dpi=GetDpiForWindow(handle);
            using(var app=Process.GetProcessById((int)process))started=app.StartTime.Ticks;
        }
    }
    string Verify(){
        if(!Desk.NormalDesktop())return "Desktop không khả dụng.";
        uint id;
        if(GetWindowThreadProcessId(handle,out id)==0 || id!=process || !IsWindowVisible(handle) || IsIconic(handle))
            return "Cửa sổ đã ẩn hoặc đóng.";
        Bounds box,client;
        Point origin=new Point();
        if(!GetWindowRect(handle,out box) || box.Rect!=bounds || GetDpiForWindow(handle)!=dpi ||
            dpi==0 || ScreenOf(Area)!=monitor || !GetClientRect(handle,out client) || !ClientToScreen(handle,ref origin))
            return "Cửa sổ hoặc màn hình đã đổi. Chọn lại vùng.";
        var interior=client.Rect;
        interior.Offset(origin);
        if(!interior.Contains(Area))return "Chọn trong phần nội dung của một cửa sổ.";
        var name=new StringBuilder(128);
        if(GetClassName(handle,name,name.Capacity)==0 || name.ToString()=="#32770" ||
            name.ToString()=="WorkerW" || name.ToString()=="Progman" || name.ToString().StartsWith("Shell_"))
            return "Chọn cửa sổ ứng dụng thông thường.";
        uint affinity;
        if((GetWindowLong(handle,-20)&0x80000)!=0 || (GetWindowDisplayAffinity(handle,out affinity) && affinity!=0))
            return "Nguồn trong suốt hoặc được bảo vệ.";
        var prefs=settings();
        if(prefs.SettingsInvalid)return "Kiểm tra cấu hình quyền riêng tư.";
        using(var app=Process.GetProcessById((int)id)){
            var safety=new MemoryOptions{Enabled=true,Exclude=prefs.Memory.Exclude};
            if(app.StartTime.Ticks!=started || Sample.Filter(app.ProcessName,safety,0,()=>null)==null)
                return "Ứng dụng bị loại trừ.";
        }
        if(Visible(Area)!=handle)return "Vùng bị che. Dời Cam hoặc cửa sổ khác rồi tiếp tục.";
        return "";
    }
    public string Check(){
        try{using(new PixelScope())return Verify();}
        catch(Exception){return "Chưa xác minh được nguồn. Chọn lại vùng.";}
    }
    public Bitmap Capture(CancellationToken token,out string error){
        Bitmap image=null;
        try{
            using(new PixelScope()){
                token.ThrowIfCancellationRequested();
                error=Verify();
                if(error!="")return null;
                Point pointer;
                if(!GetPhysicalCursorPos(out pointer)){
                    error="Chưa nhận được vị trí con trỏ.";return null;
                }
                if(Area.Contains(pointer)){
                    error="Đưa con trỏ ra ngoài vùng rồi tiếp tục.";
                    return null;
                }
                token.ThrowIfCancellationRequested();
                image=new Bitmap(Area.Width,Area.Height,PixelFormat.Format32bppRgb);
                using(var g=Graphics.FromImage(image))g.CopyFromScreen(Area.Location,Point.Empty,Area.Size,CopyPixelOperation.SourceCopy);
                token.ThrowIfCancellationRequested();
                error=Verify();
                if(error!="")return null;
                if(!GetPhysicalCursorPos(out pointer) || Area.Contains(pointer)){
                    error="Đưa con trỏ ra ngoài vùng rồi tiếp tục.";
                    return null;
                }
                var grid=WatchPixels.Grid(image);
                if(Array.TrueForAll(grid,x=>(x&0xffffff)==0)){
                    error="Ảnh đen hoàn toàn. Kiểm tra nguồn.";
                    return null;
                }
                var clean=image;
                image=null;
                return clean;
            }
        }finally{if(image!=null)image.Dispose();}
    }
}
}
