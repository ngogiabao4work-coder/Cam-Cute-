using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace CamWidget {
public sealed partial class Cam {
    readonly FocusClock focus=new FocusClock();
    readonly DispatcherTimer focusTimer=new DispatcherTimer();
    Border badge;
    TextBlock clockLabel,clockPanel;
    bool badgeDirty=true;
    static readonly Size FreeSize=new Size(double.PositiveInfinity,double.PositiveInfinity);

    void InitFocusBadge(){
        clockLabel=Text("",12.5,"#25664C",true);
        badge=new Border{Background=Ink(Ivory),BorderBrush=Ink(Dark),BorderThickness=new Thickness(1.8),
            CornerRadius=new CornerRadius(8),Child=clockLabel,Padding=new Thickness(6,1,6,2),Cursor=Cursors.Hand,
            HorizontalAlignment=HorizontalAlignment.Left};
        Add(body,badge,0,0);
        badge.MouseEnter+=(o,e)=>{hovering=true;Interrupt();};
        badge.MouseLeave+=(o,e)=>{hovering=false;lastInteraction=DateTime.UtcNow;};
        focusTimer.Interval=TimeSpan.FromSeconds(1);
        focusTimer.Tick+=(o,e)=>TickFocus();
    }
    void PlaceBadge(){
        if(badge==null)return;
        // During brief tricks the speech or prop gets the space above Cam.
        bool visible=focus.Active && !open && bubble.Visibility!=Visibility.Visible && balloonArt.Visibility!=Visibility.Visible && !parachute;
        badge.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
        if(!visible)return;
        if(!badge.IsMeasureValid || badgeDirty){
            InvalidateTree(badge);badge.Measure(FreeSize);badgeDirty=false;
        }
        var size=badge.DesiredSize;
        double x=petX+(PetW-size.Width)/2;
        double y=petY+HeadSpace-size.Height-4;
        Rect screen=Work();
        if(wall==Wall.Top)y=petY+PetH+2;
        if(wall==Wall.Right||wall==Wall.Left)y=petY-size.Height-3;
        if(Top+y<screen.Top && wall==Wall.Floor){
            // Keep the timer inside the monitor when Cam nears its top edge.
            x=petX+(PetW-size.Width)/2;
            y=Math.Max(0,screen.Top-Top);
        }
        y=Math.Max(0,Math.Min(Height-size.Height,Math.Min(y,screen.Bottom-Top-size.Height)));
        x=Math.Max(screen.Left-Left+1,Math.Min(x,screen.Right-Left-size.Width-1));
        Canvas.SetLeft(badge,Math.Max(0,Math.Min(Width-size.Width,x)));
        Canvas.SetTop(badge,y);
    }
    void AddFocusMenu(){
        var locator=new MenuItem{Header="Tìm con trỏ"};
        Toggle(locator,"Lắc chuột ngang để tìm",settings.Finder,v=>{settings.Finder=v;shake.Reset();if(!v)HideRing();});
        MenuLine(locator,"Thử vòng sáng",LocatePointer);
        ContextMenu.Items.Add(locator);
        var items=new MenuItem{Header=focus.Active?"Hẹn giờ · "+focus.Time(Clock.UtcNow):"Hẹn giờ tập trung"};
        if(focus.Active){
            MenuLine(items,focus.Paused?"Tiếp tục":"Tạm dừng",()=>{focus.Toggle(Clock.UtcNow);SyncFocus();});
            MenuLine(items,"Kết thúc phiên",()=>{focus.Stop();SyncFocus();});
        }else{
            foreach(int length in new[]{15,25,50}){
                int minutes=length;
                MenuLine(items,minutes+" phút · Nghỉ 5 phút",()=>{focus.Start(minutes,Clock.UtcNow);SyncFocus();});
            }
        }
        ContextMenu.Items.Add(items);ContextMenu.Items.Add(new Separator());
    }
    void PaintFocus(){
        badgeDirty=true;
        string time=focus.Time(Clock.UtcNow);
        clockPanel.Visibility=clockLabel.Visibility=focus.Active?Visibility.Visible:Visibility.Collapsed;
        clockPanel.Text=focus.Active?(focus.Paused?"Tạm dừng":focus.Quiet?"Tập trung":"Nghỉ mắt")+" · "+time:"";
        clockLabel.Text=focus.Active?(focus.Paused?"Ⅱ ":focus.Quiet?"":"Nghỉ ")+time:"";
    }
    void SyncFocus(){
        if(memory!=null)memory.FocusChanged();
        panelDirty=true;
        if(focus.Active && !testing)focusTimer.Start();else focusTimer.Stop();
        if(focus.Quiet){
            CancelScript();ResetWall();CloseToys();HideBubble();DropProps();ClearFace();
            ResetRunStyle();motion.Stop();rest.Stop();move=Move.Rest;standOn=IntPtr.Zero;
            chasing=false;peekPhase=0;climbAfter=false;napUntil=-1;
            var w=Work();
            petLeft=Math.Max(w.Left,Math.Min(w.Right-PetW,petLeft));
            footY=Math.Max(w.Top+PetH+30,Math.Min(w.Bottom,footY));
            Play(0,1);
        }else if(move==Move.Rest){Play(0,1);ScheduleRest(2,4);}
        PaintFocus();Layout();
    }
    void TickFocus(){
        if(focus.Advance(Clock.UtcNow)){
            SyncFocus();bool restTime=focus.Phase==FocusClock.Mode.Break;
            if(!testing)ShowToast(restTime?"Xong phiên tập trung. Nghỉ mắt 5 phút nhé!":"Hết giờ nghỉ rồi em ơi!",false);
            if(!calm&&!open&&move==Move.Rest){
                Say(restTime?"Nghỉ mắt 5 phút nha!":"Hết giờ nghỉ rồi!",4,true);
                PlaySpecial(3,1);
            }
        }else{PaintFocus();PlaceBadge();}
    }

    void CheckFocus(DateTime fake,string dir){
        WorkOverride=delegate{return new Rect(0,0,1366,768);};
        petLeft=300;footY=756;open=false;Layout();
        Assert(badge.Visibility==Visibility.Collapsed && clockPanel.Visibility==Visibility.Collapsed,"Dành chỗ cho biểu cảm khi không hẹn giờ");
        focus.Start(25,fake);SyncFocus();
        Assert(!CanRoam() && focus.Quiet && calm && clockLabel.Text=="25:00" && badge.Visibility==Visibility.Visible,"Tập trung chỉ hiện đồng hồ");
        SaveView(Path.Combine(dir,"preview-focus.png"));
        Assert(Math.Abs(Canvas.GetLeft(badge)+badge.ActualWidth/2-petX-PetW/2)<1,"Đồng hồ căn giữa trên Cam");
        open=true;Paint();Layout();
        Assert(clockPanel.Text=="Tập trung · 25:00" && badge.Visibility==Visibility.Collapsed,"Bấm vào đồng hồ thấy phiên trong bảng");
        open=false;Layout();
        focus.Toggle(fake.AddMinutes(2));PaintFocus();
        Assert(focus.Paused && clockLabel.Text=="Ⅱ 23:00" && focus.Time(fake.AddMinutes(9))=="23:00","Tạm dừng giữ nguyên thời gian");
        focus.Toggle(fake.AddMinutes(9));
        Assert(focus.Advance(fake.AddMinutes(32)) && focus.Phase==FocusClock.Mode.Break && focus.Time(fake.AddMinutes(32))=="05:00" && !focus.Quiet,"Hết giờ tập trung chuyển giờ nghỉ");
        Assert(focus.Advance(fake.AddMinutes(37)) && !focus.Active && !calm,"Hết giờ nghỉ trả chuyển động cũ");
        settings.Finder=true;settings.Save();
        Assert(CamSettings.Load().Finder,"Lưu tùy chọn tìm con trỏ");
        settings.Finder=false;
        focus.Start(15,fake);Assert(focus.Advance(fake.AddHours(2)) && !focus.Active,"Máy ngủ qua cả phiên");
        SyncFocus();WorkOverride=null;
    }
}
}
