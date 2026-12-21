using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace CamWidget {
// Recognise several long sideways strokes within one second from Cam's existing
// 100ms cursor samples. No global input hook and no saved cursor positions.
sealed class PointerShake {
    int direction,turns;
    double started,last,ready,edge,baseY;
    bool tracking;
    public void Reset(){tracking=false;direction=turns=0;}
    public bool Feed(double now,double x,double y){
        if(now<ready)return false;
        if(!tracking || now-last>.32 || now-started>1.15 || Math.Abs(y-baseY)>200){
            Reset();tracking=true;started=last=now;edge=x;baseY=y;return false;
        }
        last=now;
        double delta=x-edge;
        if(direction!=0 && delta*direction>0){edge=x;return false;}
        if(Math.Abs(delta)<90)return false;
        if(Math.Abs(delta)>1200){Reset();return false;}
        int sign=Math.Sign(delta);
        if(direction!=0 && sign!=direction)turns++;
        direction=sign;edge=x;
        if(turns<3)return false;
        Reset();ready=now+3;return true;
    }
}

public sealed partial class Cam {
    readonly PointerShake shake=new PointerShake();
    PropWindow pointerRing;
    readonly DispatcherTimer ringTimer=new DispatcherTimer();
    double ringUntil;
    void InitPointer(){
        ringTimer.Interval=TimeSpan.FromMilliseconds(24);
        ringTimer.Tick+=(o,e)=>PositionRing();
    }
    void HideRing(){
        ringTimer.Stop();
        if(pointerRing!=null){try{pointerRing.Close();}catch(Exception){}pointerRing=null;}
    }
    void PositionRing(){
        double x,y;
        if(pointerRing==null || Now>=ringUntil || !Desk.Cursor(DpiX(),DpiY(),out x,out y)){
            HideRing();return;
        }
        pointerRing.Left=x-54;pointerRing.Top=y-54;
    }
    void LocatePointer(){
        if(closed || testing)return;
        HideRing();
        var grid=new Grid{Width=108,Height=108};
        var bright=Ink("#FF8C4F");
        foreach(int w in new[]{74,84,94}){
            grid.Children.Add(new Ellipse{Width=w,Height=w,Stroke=w==84?bright:w==74?White:Ink(Dark),
                StrokeThickness=w==84?7:3,Opacity=w==94?0.75:1});
        }
        pointerRing=new PropWindow(grid,108,108);
        ringUntil=Now+1.25;
        PositionRing();
        if(pointerRing==null)return;
        pointerRing.Show();
        if(!calm){
            var fade=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(330)){BeginTime=TimeSpan.FromMilliseconds(900)};
            grid.BeginAnimation(UIElement.OpacityProperty,fade);
        }
        ringTimer.Start();
    }
    void CheckPointer(){
        var q=new PointerShake();
        Assert(!q.Feed(1,20,40) && !q.Feed(1.1,220,40) && !q.Feed(1.2,420,40) && !q.Feed(1.3,600,60),"Di chuột thẳng không bật tìm");
        q.Reset();
        bool found=false;
        for(int i=0;i<8;i++)found|=q.Feed(2+i*.11,i%2==0?10:170,70);
        Assert(found,"Lắc ngang tìm con trỏ");
        for(int i=0;i<8;i++)Assert(!q.Feed(3+i*.11,i%2==0?10:170,70),"Không bật vòng liên tiếp");
        q.Reset();found=false;
        for(int i=0;i<10;i++)found|=q.Feed(8+i*.12,i%2==0?10:60,50);
        Assert(!found,"Rung nhẹ bỏ qua");
    }
}
}
