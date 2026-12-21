using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using PointPx=System.Drawing.Point;
using Area=System.Drawing.Rectangle;
using Forms=System.Windows.Forms;

namespace CamWidget {
internal sealed partial class WatchPicker : Window {
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr handle,IntPtr after,int x,int y,int width,int height,uint flags);
    readonly Canvas area=new Canvas();
    readonly Border frame=new Border{BorderBrush=Brushes.Turquoise,BorderThickness=new Thickness(2)};
    readonly TextBlock label=new TextBlock{Background=Brushes.Black,Foreground=Brushes.White,
        FontSize=15,Padding=new Thickness(12,6,12,6),Text="Kéo để chọn · Esc để hủy"};
    PointPx first;
    Area desktop;
    bool drawing;
    public WatchSource Target {get;private set;}
    readonly Func<CamSettings> preferences;
    public static Area Normalize(PointPx a,PointPx b){
        return Area.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));
    }
    internal WatchPicker(Func<CamSettings> preferences){
        this.preferences=preferences;
        Title="Cam · Chọn vùng";
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;Topmost=true;ShowInTaskbar=false;
        Background=new SolidColorBrush(Color.FromArgb(52,0,0,0));Cursor=Cursors.Cross;
        Content=area;
        area.Children.Add(frame);area.Children.Add(label);
        SourceInitialized+=(o,e)=>{
            using(new PixelScope()){
                desktop=Forms.SystemInformation.VirtualScreen;
                if(!SetWindowPos(new WindowInteropHelper(this).Handle,new IntPtr(-1),desktop.X,desktop.Y,desktop.Width,desktop.Height,0))
                    throw new InvalidOperationException();
            }
        };
        Loaded+=(o,e)=>{Activate();Focus();PositionLabel();};
        KeyDown+=(o,e)=>{if(e.Key==Key.Escape)Close();};
        Deactivated+=(o,e)=>{if(IsVisible)Close();};
        MouseLeftButtonDown+=(o,e)=>{
            drawing=WatchSource.GetPhysicalCursorPos(out first) && CaptureMouse();
            if(drawing)Draw(first);
        };
        MouseMove+=(o,e)=>{
            PointPx current;
            if(drawing && WatchSource.GetPhysicalCursorPos(out current))Draw(current);
            else PositionLabel();
        };
        MouseLeftButtonUp+=(o,e)=>{
            PointPx current;
            if(!drawing || !WatchSource.GetPhysicalCursorPos(out current))return;
            drawing=false;ReleaseMouseCapture();
            Finish(Normalize(first,current));
        };
        LostMouseCapture+=(o,e)=>{if(drawing && IsVisible)Close();};
        Closed+=(o,e)=>{drawing=false;if(IsMouseCaptured)ReleaseMouseCapture();};
    }
    internal void Finish(Area candidate){
        string error=WatchSource.SizeError(candidate);
        if(error!=""){label.Text=error+" Kéo lại · Esc để hủy";return;}
        try{
            Target=new WatchSource(candidate,preferences,new WindowInteropHelper(this).Handle);
        }catch(Exception){
            label.Text="Chọn trong một cửa sổ và một màn hình · Tránh vùng có Cam · Esc để hủy";
            return;
        }
        Close();
    }
    void PositionLabel(){
        var mouse=Mouse.GetPosition(area);
        Canvas.SetLeft(label,Math.Max(0,Math.Min(ActualWidth-label.ActualWidth,mouse.X+14)));
        Canvas.SetTop(label,Math.Max(0,Math.Min(ActualHeight-label.ActualHeight,mouse.Y+16)));
    }
    void Draw(PointPx current){
        Area rect=Normalize(first,current);
        double sx=ActualWidth/desktop.Width,sy=ActualHeight/desktop.Height;
        Canvas.SetLeft(frame,(rect.Left-desktop.Left)*sx);
        Canvas.SetTop(frame,(rect.Top-desktop.Top)*sy);
        frame.Width=rect.Width*sx;frame.Height=rect.Height*sy;
        label.Text=rect.Width+" × "+rect.Height+" px · Thả để chọn · Esc để hủy";
        PositionLabel();
    }
}
}
