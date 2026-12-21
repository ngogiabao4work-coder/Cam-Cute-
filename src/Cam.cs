using System;
using System.IO; using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;
using Path=System.IO.Path;
using Forms=System.Windows.Forms;

namespace CamWidget {

/// <summary>Codex limits, visible only in the expanded pet panel.</summary>
sealed class ServiceView {
    public Border Led; public TextBlock Title,Status,Footer;
    public TextBlock[] Labels=new TextBlock[2],Values=new TextBlock[2],Dates=new TextBlock[2];
    public Border[] Meters=new Border[2];
}

public sealed partial class Cam : Window {
    const int PollSeconds=120;
    const string Dark="#37211C", Ivory="#FFF5DF", Clay="#E5794C", Green="#398268", Red="#BB4235", Muted="#785744", Track="#EAD7BC";
    // Sprite geometry: 8 × 11 cells of 192 × 208 px, drawn at 126 × 136.5 DIP.
    const double PanelW=236, Gap=12, MeterW=92;
    // Cam's size: 100% = 126 × 136.5 DIP. Set once from the settings before the window exists.
    static double Scale=126.0/192.0*0.5, PetW=63, PetH=68.25, HeadRoom=7, K=0.5;
    public static void ApplySize(int percent){
        percent=Math.Max(30,Math.Min(120,percent));
        K=percent/100.0;Scale=126.0/192.0*K;PetW=192*Scale;PetH=208*Scale;HeadRoom=14*K;
    }
    static double KS{get{return 0.5+0.5*K;}}   // speeds scale gently with size
    static double KJ{get{return 0.4+0.6*K;}}   // jump heights too
    static readonly int[] JumpFeet={196,177,148,177,196};

    readonly Canvas body=new Canvas();
    readonly Image pet=new Image{Width=PetW,Height=PetH,Stretch=Stretch.Fill};
    readonly Grid petRoot=new Grid{Width=PetW,Height=PetH};
    readonly BitmapSource[,] frames=new BitmapSource[11,8];
    readonly ServiceView codexView=new ServiceView();
    readonly DispatcherTimer anim=new DispatcherTimer(), poll=new DispatcherTimer(), motion=new DispatcherTimer(), rest=new DispatcherTimer();
    readonly Random random=new Random();
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly CamSettings settings;
    readonly Alerts alerts;
    Border box; System.Windows.Shapes.Path tail; TextBlock hint;
    Forms.NotifyIcon notifier; DispatcherTimer notifierHide;

    // ---- data state
    Usage snapshot; bool stale=false,busy=false,missing=false,closed=false;
    DateTime nextRefresh=DateTime.MinValue, lastTry=DateTime.MinValue;
    public readonly List<string> Fired=new List<string>();

    // ---- view state
    bool open=false, expanded=false, below=false, besides=false;
    bool pausedMovement=!SystemParameters.ClientAreaAnimation;
    bool calm{get{return pausedMovement||focus.Quiet;}}
    double petLeft, footY;           // screen DIP: pet's left edge and the line its feet stand on
    double petX, petY;               // pet position inside the window

    // ---- animation / motion state
    int row=0,col=0,cycles=0;
    enum Move{Rest,Run,Jump,Fall,Drag,Sleep,Climb,Float}
    Move move=Move.Rest;
    double runTarget, runSpeed, runDir; bool chasing=false;
    double jumpT0, jumpDur, jumpFromX, jumpToX, jumpFromY, jumpToY, jumpH;
    double vx, vy;                    // fall / throw velocity, DIP per second
    double lastTick, lastRepaint;
    bool hovering=false, pressing=false, menuOpen=false, special=false, looking=false, plainDrag=false;
    DateTime lastInteraction=DateTime.MinValue;
    IntPtr standOn=IntPtr.Zero; double standLeft, standTop;   // the window Cam is standing on
    List<Surface> surfaces=new List<Surface>(); double surfacesAt=-1;
    readonly List<double[]> dragSamples=new List<double[]>();
    double dragOffX, dragOffY, pressX, pressY;
    double curX, curY, lastCurMove=-100, startleAt=-100, tickleAt=-100, lastRubX; int rubDir; readonly List<double> rubFlips=new List<double>();
    readonly DispatcherTimer senses=new DispatcherTimer();
    public static Func<Rect> WorkOverride;
    FileSystemWatcher sourceWatcher; readonly DispatcherTimer updateDebounce=new DispatcherTimer();
    bool pending=false, pressedPet=false;

    const double Gravity=2600, MaxSpeed=2400;
    static readonly int[][] Times=new int[][] {
        new[]{1150,160,120,190,290,990},          // 0 idle, blink
        new[]{95,95,95,95,95,95,95,95},            // 1 run right
        new[]{95,95,95,95,95,95,95,95},            // 2 run left
        new[]{120,175,160,220},                    // 3 wave
        new[]{120,140,150,160,230},                // 4 jump
        new[]{70,70,80,110,170,110,80,80},         // 5 squish (landing, sad)
        new[]{80,80,80,80,80,110},                 // 6 jiggle (tickled)
        new[]{145,130,150,150,140,225},            // 7 typing
        new[]{130,130,150,220,160,130},            // 8 dizzy
        new[]{220,120,120,700,120,600,120,700},    // 9 look around (right, down)
        new[]{220,120,120,700,120,600,120,700}     // 10 look around (down, left)
    };
    // Eye offsets (sprite px from the resting eye) of the look-around frames: row, col, dx, dy.
    static readonly int[,] Eyes={{9,0,0,0},{9,2,8,0},{9,3,11,1},{9,5,9,7},{9,7,3,13},{10,0,0,10},{10,2,-8,9},{10,4,-11,5},{10,6,-8,0}};
    public static int[] EyeFrame(double dx,double dy){
        double len=Math.Sqrt(dx*dx+dy*dy);
        double reach=Math.Min(12,len/22);
        double tx=len>0?dx/len*reach:0, ty=len>0?dy/len*reach:0;
        int best=0;double bestD=double.MaxValue;
        for(int i=0;i<Eyes.GetLength(0);i++){
            double ex=Eyes[i,2]-tx, ey=Eyes[i,3]-ty, d=ex*ex+ey*ey;
            if(d<bestD){bestD=d;best=i;}
        }
        return new[]{Eyes[best,0],Eyes[best,1]};
    }

    static SolidColorBrush Ink(string hex) {
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze(); return brush;
    }
    static void Add(Canvas parent,UIElement ui,double x,double y){
        Canvas.SetLeft(ui,x);Canvas.SetTop(ui,y);parent.Children.Add(ui);
    }
    static TextBlock Text(string value,double size,string color,bool strong) {
        return new TextBlock{Text=value,FontSize=size,FontFamily=new FontFamily("Segoe UI"),
            FontWeight=strong?FontWeights.Bold:FontWeights.SemiBold,Foreground=Ink(color)};
    }

    void LoadArt(){
        var sprite=new BitmapImage();
        using(var data=Assembly.GetExecutingAssembly().GetManifestResourceStream("cam.png")){
            sprite.BeginInit();sprite.CacheOption=BitmapCacheOption.OnLoad;sprite.StreamSource=data;sprite.EndInit();sprite.Freeze();
        }
        if(sprite.PixelWidth!=1536 || sprite.PixelHeight!=2288)throw new InvalidDataException();
        for(int k=0;k<11;k++){
            int n=k<Times.Length && Times[k]!=null?Times[k].Length:0;
            for(int i=0;i<n;i++){
                var cell=new CroppedBitmap(sprite,new Int32Rect(i*192,k*208,192,208));
                cell.Freeze();frames[k,i]=cell;
            }
        }
        pet.Source=frames[0,0];
        Icon=frames[0,0];
        RenderOptions.SetBitmapScalingMode(pet,BitmapScalingMode.HighQuality);
    }

    // ------------------------------------------------------------------ panel
    UIElement BuildService(ServiceView v,string name){
        var stack=new StackPanel();
        var head=new DockPanel{LastChildFill=true,Margin=new Thickness(0,0,0,4)};
        v.Led=new Border{Width=7,Height=7,CornerRadius=new CornerRadius(2),Background=Ink(Clay),Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center};
        v.Title=Text(name,12,Dark,true);
        v.Status=Text("Đang tải",12,Muted,false);v.Status.TextAlignment=TextAlignment.Right;v.Status.TextTrimming=TextTrimming.CharacterEllipsis;
        DockPanel.SetDock(v.Led,Dock.Left);DockPanel.SetDock(v.Title,Dock.Left);
        head.Children.Add(v.Led);head.Children.Add(v.Title);head.Children.Add(v.Status);
        stack.Children.Add(head);
        for(int i=0;i<2;i++){
            var grid=new Grid{Margin=new Thickness(0,1,0,1)};
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(46)});
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(MeterW)});
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            v.Labels[i]=Text(i==0?"5 giờ":"Tuần",13,Dark,false);
            var meter=new Grid{Height=9,VerticalAlignment=VerticalAlignment.Center};
            meter.Children.Add(new Border{Background=Ink(Track),CornerRadius=new CornerRadius(3)});
            v.Meters[i]=new Border{Background=Ink(Green),CornerRadius=new CornerRadius(3),HorizontalAlignment=HorizontalAlignment.Left,Width=0};
            meter.Children.Add(v.Meters[i]);
            v.Values[i]=Text("—",15,Dark,true);v.Values[i].TextAlignment=TextAlignment.Right;
            Grid.SetColumn(meter,1);Grid.SetColumn(v.Values[i],2);
            grid.Children.Add(v.Labels[i]);grid.Children.Add(meter);grid.Children.Add(v.Values[i]);
            stack.Children.Add(grid);
            v.Dates[i]=Text("",11.5,Muted,false);v.Dates[i].Margin=new Thickness(0,0,0,2);v.Dates[i].Visibility=Visibility.Collapsed;
            stack.Children.Add(v.Dates[i]);
        }
        v.Footer=Text("",11.5,Muted,false);v.Footer.TextWrapping=TextWrapping.Wrap;v.Footer.Visibility=Visibility.Collapsed;
        stack.Children.Add(v.Footer);
        return stack;
    }

    public Cam(){
        settings=CamSettings.Load();
        alerts=new Alerts(Store.AlertsFile);
        alerts.Notify=delegate(string service,string message){Fired.Add(message);ShowToast(message);if(!testing && move==Move.Rest && !calm){PlaySpecial(5,1);Say(service+" sắp hết lượt rồi á!",4,true);}};
        Title="Bé Cam · Codex";WindowStyle=WindowStyle.None;AllowsTransparency=true;Topmost=settings.Topmost;ResizeMode=ResizeMode.NoResize;
        Background=Brushes.Transparent;ShowInTaskbar=false;ShowActivated=false;SizeToContent=SizeToContent.Manual;
        UseLayoutRounding=true;SnapsToDevicePixels=true;
        Content=body;body.Background=null;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);

        var content=new StackPanel{Margin=new Thickness(11,7,11,8)};
        clockPanel=Text("",12,Dark,true);
        clockPanel.Margin=new Thickness(0,0,0,6);
        content.Children.Add(clockPanel);
        content.Children.Add(BuildService(codexView,"CODEX"));
        hint=Text("",11,Muted,false);hint.Margin=new Thickness(0,6,0,0);hint.TextWrapping=TextWrapping.Wrap;
        content.Children.Add(hint);
        box=new Border{Width=PanelW,BorderBrush=Ink(Dark),BorderThickness=new Thickness(3),
            Background=Ink(Ivory),CornerRadius=new CornerRadius(13),Child=content,Cursor=Cursors.Hand};
        tail=new System.Windows.Shapes.Path{Data=Geometry.Parse("M 0 0 L 10 10 L 20 0"),Stroke=Ink(Dark),Fill=Ink(Ivory),StrokeThickness=3,StrokeLineJoin=PenLineJoin.Round};
        box.Visibility=tail.Visibility=Visibility.Collapsed;
        LoadArt();petRoot.Children.Add(pet);Add(body,petRoot,0,0);
        Add(body,box,0,0);Add(body,tail,0,0);
        InitLife();
        InitFocusBadge();InitPointer();
        petRoot.Cursor=Cursors.Hand;

        ContextMenu=new ContextMenu{FontFamily=new FontFamily("Segoe UI"),FontSize=14};
        PreviewMouseRightButtonDown+=(o,e)=>{var h=Desk.ExternalWindow();if(h!=IntPtr.Zero)previousApp=h;};
        Deactivated+=(o,e)=>{var h=Desk.ExternalWindow();if(h!=IntPtr.Zero)previousApp=h;};
        ContextMenuOpening+=(o,e)=>BuildMenu();
        ContextMenu.Opened+=(o,e)=>{menuOpen=true;Interrupt();};
        ContextMenu.Closed+=(o,e)=>{menuOpen=false;lastInteraction=DateTime.UtcNow;};
        InitWatch();InitCodex();BuildMenu();
        PreviewMouseLeftButtonDown+=OnPress;
        PreviewMouseLeftButtonUp+=OnRelease;
        PreviewMouseMove+=OnMove;
        petRoot.MouseEnter+=(o,e)=>{var prior=Desk.ExternalWindow();if(prior!=IntPtr.Zero)previousApp=prior;hovering=true;Interrupt();lastRubX=curX;rubFlips.Clear();};
        petRoot.MouseLeave+=(o,e)=>{hovering=false;lastInteraction=DateTime.UtcNow;};
        PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape && open){SetOpen(false);e.Handled=true;}};

        anim.Tick+=(o,e)=>NextFrame();
        motion.Interval=TimeSpan.FromMilliseconds(33);
        motion.Tick+=(o,e)=>Step();
        rest.Tick+=(o,e)=>{rest.Stop();Decide();};
        poll.Interval=TimeSpan.FromSeconds(2);
        poll.Tick+=(o,e)=>OnPoll();
        senses.Interval=TimeSpan.FromMilliseconds(100);
        senses.Tick+=(o,e)=>Sense();
        Loaded+=(o,e)=>{
            if(testing)return;
            StartMemory();
            Place();Play(0,1);poll.Start();Refresh();senses.Start();
            WatchSources();
            if(!calm && settings.Gravity){   // drop in from the top of the screen
                Rect w=Work();footY=w.Top+PetH+4;petLeft=w.Right-PetW-80;Layout();StartFall(-160,0);
            }else ScheduleRest(2,4);
        };
        updateDebounce.Interval=TimeSpan.FromSeconds(4);
        updateDebounce.Tick+=(o,e)=>{updateDebounce.Stop();CheckForUpdate(false);};
        Closed+=(o,e)=>{closed=true;EndCodex();EndWatch();CloseMemory();poll.Stop();anim.Stop();motion.Stop();rest.Stop();senses.Stop();updateDebounce.Stop();scriptTimer.Stop();bubbleTimer.Stop();CloseToys();
            if(sourceWatcher!=null)sourceWatcher.Dispose();
            focusTimer.Stop();HideRing();
            if(notifier!=null){notifier.Visible=false;notifier.Dispose();}};
        Layout();
        Paint();
    }
    bool testing=false;

    // ------------------------------------------------------------- geometry
    double DpiX(){var src=PresentationSource.FromVisual(this);return src!=null && src.CompositionTarget!=null?src.CompositionTarget.TransformToDevice.M11:1.0;}
    double DpiY(){var src=PresentationSource.FromVisual(this);return src!=null && src.CompositionTarget!=null?src.CompositionTarget.TransformToDevice.M22:1.0;}
    /// <summary>Working area (DIP) of the screen that holds the pet's centre.</summary>
    Rect Work(){
        if(WorkOverride!=null)return WorkOverride();
        try{
            double sx=DpiX(),sy=DpiY();
            var p=new System.Drawing.Point((int)Math.Round((petLeft+PetW/2)*sx),(int)Math.Round((footY-PetH/2)*sy));
            var wa=Forms.Screen.FromPoint(p).WorkingArea;
            return new Rect(wa.Left/sx,wa.Top/sy,wa.Width/sx,wa.Height/sy);
        }catch(Exception){return SystemParameters.WorkArea;}
    }
    double FootOffset(){return (row==4 && col<JumpFeet.Length?JumpFeet[col]:198)*Scale;}

    /// <summary>Sizes the window around the pet (and the panel when open), keeping the feet still.</summary>
    void Layout(){
        double petTop=footY-FootOffset();
        if(!open){
            LayoutSolo(petTop);
        }else{
            if(bubble!=null)bubble.Visibility=Visibility.Collapsed;
            box.Visibility=tail.Visibility=Visibility.Visible;
            // Open, expand or refresh may change several nested text rows before
            // WPF propagates child invalidations to the panel on the next frame.
            if(!box.IsMeasureValid || panelDirty){
                InvalidateTree(box);panelDirty=false;
            }
            box.Measure(new Size(PanelW,double.PositiveInfinity));
            double panelH=Math.Ceiling(box.DesiredSize.Height);
            Rect work=Work();
            double aboveTop=petTop+HeadRoom-Gap-panelH;
            double belowTop=petTop+PetH+Gap-6;
            bool aboveFits=aboveTop>=work.Top, belowFits=belowTop+panelH<=work.Bottom+8;
            below=!aboveFits && belowFits;
            besides=!aboveFits && !belowFits;
            double centre=petLeft+PetW/2;
            double panelTop, panelLeft;
            if(besides){
                // no room above or below: stand the panel beside Cam, inside the visible area
                panelTop=Math.Max(work.Top,Math.Min(work.Bottom-panelH,petTop+PetH-panelH));
                panelLeft=petLeft-PanelW-6>=work.Left?petLeft-PanelW-6:petLeft+PetW+6;
            }else{
                panelTop=below?belowTop:aboveTop;
                panelLeft=Math.Max(work.Left+2,Math.Min(work.Right-PanelW-2,centre-PanelW/2));
            }
            double left=Math.Min(panelLeft,petLeft), right=Math.Max(panelLeft+PanelW,petLeft+PetW);
            double top=Math.Min(petTop,panelTop);
            double height=Math.Max(petTop+PetH,panelTop+panelH)-top;
            Canvas.SetLeft(box,panelLeft-left);Canvas.SetTop(box,panelTop-top);
            double tailX=Math.Max(panelLeft+18,Math.Min(panelLeft+PanelW-38,centre-10))-left;
            tail.RenderTransformOrigin=new Point(0.5,0.5);
            tail.RenderTransform=below?new ScaleTransform(1,-1):Transform.Identity;
            Canvas.SetLeft(tail,tailX);
            Canvas.SetTop(tail,below?panelTop-top-7:panelTop-top+panelH-3);
            tail.Visibility=besides?Visibility.Collapsed:Visibility.Visible;
            petX=petLeft-left;petY=petTop-top;
            SetBounds(left,top,right-left,height);
        }
        Canvas.SetLeft(petRoot,petX);Canvas.SetTop(petRoot,petY);
        PlaceBadge();
    }
    bool panelDirty=true;
    static void InvalidateTree(UIElement element){
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(element);i++){
            var child=VisualTreeHelper.GetChild(element,i) as UIElement;
            if(child!=null)InvalidateTree(child);
        }
        element.InvalidateMeasure();
    }
    static bool Differs(double a,double b){return double.IsNaN(a)||Math.Abs(a-b)>0.1;}
    void SetBounds(double l,double t,double w,double h){
        if(Differs(Width,w))Width=w;
        if(Differs(Height,h))Height=h;
        if(Differs(Left,l))Left=l;
        if(Differs(Top,t))Top=t;
    }
    void Place(){
        Rect work=SystemParameters.WorkArea;            // primary screen first…
        petLeft=work.Right-PetW-22;footY=work.Bottom;
        var w=Work();petLeft=w.Right-PetW-22;footY=w.Bottom;   // …then that screen in true DIP
        Layout();
    }

    // ---------------------------------------------------------------- mouse
    void Cursor2(out double x,out double y){
        if(!Desk.Cursor(DpiX(),DpiY(),out x,out y)){x=curX;y=curY;}
    }
    void OnPress(object sender,MouseButtonEventArgs e) {
        var src=e.OriginalSource as DependencyObject;
        pressedPet=src!=null && (src==petRoot||petRoot.IsAncestorOf(src)||src==badge||badge.IsAncestorOf(src));
        pending=true;pressing=true;Interrupt();
        if(wall!=Wall.Floor||move==Move.Climb)ResetWall();
        HideBubble();
        Cursor2(out pressX,out pressY);
        dragOffX=pressX-petLeft;dragOffY=pressY-footY;
        CaptureMouse();e.Handled=true;
    }
    void OnMove(object sender,MouseEventArgs e){
        if(e.LeftButton!=MouseButtonState.Pressed)return;
        double cx,cy;Cursor2(out cx,out cy);
        if(pending){
            if(Math.Sqrt((cx-pressX)*(cx-pressX)+(cy-pressY)*(cy-pressY))<5)return;
            pending=false;
            if(move==Move.Jump||move==Move.Fall||move==Move.Run||move==Move.Climb||move==Move.Float){motion.Stop();}
            DropProps();
            CancelScript();peekPhase=0;climbAfter=false;
            move=Move.Drag;plainDrag=open||calm;standOn=IntPtr.Zero;chasing=false;
            rest.Stop();anim.Stop();special=false;looking=false;
            dragSamples.Clear();
            if(!plainDrag){row=8;col=1;pet.Source=frames[8,1];}
        }
        if(move!=Move.Drag)return;
        petLeft=cx-dragOffX;footY=cy-dragOffY;
        double t=clock.Elapsed.TotalSeconds;
        dragSamples.Add(new[]{t,cx,cy});
        while(dragSamples.Count>2 && t-dragSamples[0][0]>0.12)dragSamples.RemoveAt(0);
        if(!plainDrag){
            double v=dragSamples.Count>1?(cx-dragSamples[0][1])/Math.Max(0.016,t-dragSamples[0][0]):0;
            int want=Math.Abs(v)>700?2:1;
            if(col!=want){col=want;pet.Source=frames[8,want];}
        }
        Layout();
    }
    void OnRelease(object sender,MouseButtonEventArgs e){
        pressing=false;lastInteraction=DateTime.UtcNow;
        ReleaseMouseCapture();
        if(move==Move.Drag){
            move=Move.Rest;
            double t=clock.Elapsed.TotalSeconds, tvx=0, tvy=0;
            if(dragSamples.Count>1){
                var first=dragSamples[0];var last=dragSamples[dragSamples.Count-1];
                double span=Math.Max(0.016,last[0]-first[0]);
                if(t-last[0]<0.08){tvx=(last[1]-first[1])/span;tvy=(last[2]-first[2])/span;}
            }
            if(open)Layout();
            if(!plainDrag && settings.Gravity){StartFall(tvx,tvy);}
            else{Play(0,1);ScheduleRest(3,6);}   // rest where dropped (new screen: rest, then roam there)
            return;
        }
        if(!pending)return;
        pending=false;
        if(pressedPet)SetOpen(!open);
        else if(open){expanded=!expanded;Paint();Layout();}
    }
    public void SetOpen(bool value){
        if(value){Interrupt();if(wall!=Wall.Floor||move==Move.Climb)ResetWall();if(move==Move.Float){motion.Stop();move=Move.Rest;}DropProps();HideBubble();ClearFace();happiness=Math.Min(1,happiness+0.03);}
        if(open==value)return;
        open=value;
        if(!open)expanded=false;
        Paint();Layout();
        if(open){
            if(!calm && move==Move.Rest)PlaySpecial(3,1);
            if(snapshot==null || (Clock.UtcNow-snapshot.AtUtc).TotalSeconds>60)Refresh();
        }else lastInteraction=DateTime.UtcNow;
    }

    // ----------------------------------------------------------------- menu
    MenuItem MenuLine(ItemsControl parent,string label,Action action){
        var entry=new MenuItem{Header=label};
        entry.Click+=(o,e)=>action();parent.Items.Add(entry);return entry;
    }
    MenuItem Toggle(ItemsControl parent,string label,bool value,Action<bool> set){
        var item=MenuLine(parent,label,()=>{});
        item.IsCheckable=true;item.IsChecked=value;
        item.Click+=(o,e)=>{set(item.IsChecked);settings.Save();};
        return item;
    }
    void BuildMenu(){
        ContextMenu.Items.Clear();
        AddWatchMenu();
        AddCodexMenu();
        AddFocusMenu();
        AddMemoryMenu();
        MenuLine(ContextMenu,"Cập nhật ngay",()=>{lastTry=DateTime.MinValue;Refresh();});
        MenuLine(ContextMenu,open?"Đóng bảng":"Mở bảng",()=>SetOpen(!open));
        MenuLine(ContextMenu,expanded?"Thu gọn":"Xem giờ đặt lại",()=>{expanded=!expanded;if(expanded)SetOpen(true);Paint();Layout();});
        MenuLine(ContextMenu,settings.Remaining?"Codex · Hiện % đã dùng":"Codex · Hiện % còn lại",()=>{settings.Remaining=!settings.Remaining;settings.Save();Paint();Layout();});
        var warn=new MenuItem{Header="Nhắc hạn mức Codex"};
        foreach(var t in new[]{0,5,10,15,20}){
            int value=t;
            var item=MenuLine(warn,t==0?"Tắt":"Còn "+t+"% hoặc ít hơn",()=>{settings.Threshold=value;settings.Save();});
            item.IsCheckable=true;item.IsChecked=settings.Threshold==t;
        }
        ContextMenu.Items.Add(warn);
        ContextMenu.Items.Add(new Separator());
        var play=new MenuItem{Header="Bé Cam chơi"};
        Toggle(play,"Tự đi chơi",settings.Roam,v=>{settings.Roam=v;if(v)ScheduleRest(1,2);else ToRest();});
        Toggle(play,"Trọng lực (thả ra thì rơi, ném được)",settings.Gravity,v=>{settings.Gravity=v;});
        Toggle(play,"Đi trên cửa sổ",settings.Windows,v=>{settings.Windows=v;surfacesAt=-1;if(!v && standOn!=IntPtr.Zero)Fall(0,0);});
        Toggle(play,"Đuổi theo chuột",settings.Chase,v=>{settings.Chase=v;});
        Toggle(play,"Leo mép màn hình",settings.Climb,v=>{settings.Climb=v;if(!v && move==Move.Climb)LetGo();});
        Toggle(play,"Nói chuyện (bong bóng lời)",settings.Talk,v=>{settings.Talk=v;if(!v){pendingWatch=null;codexQueue.Clear();HideBubble();}});
        Toggle(play,"Ngủ gật khi em vắng",settings.Nap,v=>{settings.Nap=v;if(!v && move==Move.Sleep)WakeUp();});
        ContextMenu.Items.Add(play);
        var tricks=new MenuItem{Header="Làm trò"};
        Action<string,Action> trick=(label,act)=>MenuLine(tricks,label,()=>{if(calm)return;WakeIfSleeping();if(move==Move.Run)ToRest();if(move==Move.Rest&&wall==Wall.Floor)act();});
        trick("Tấu hài đi Cam!",StartSketch);
        trick("Nhảy múa",Dance);
        trick("Leo tường",()=>{climbAfter=true;Rect w=Work();StartRun(petLeft+PetW/2>w.Left+w.Width/2?w.Right:w.Left-PetW,130);});
        trick("Nhảy lên cửa sổ",()=>{if(!TryJumpOnWindow())Say("Không thấy cửa sổ nào gần…",2,true);});
        trick("Ló đầu ra mép màn hình",()=>StartPeek(false));
        trick("Trốn tìm",()=>StartPeek(true));
        trick("Lộn nhào",Flip);
        trick("Lăn tròn",Roll);
        trick("Chạy loạn xạ",Zoomies);
        trick("Moonwalk",Moonwalk);
        trick("Bay bóng bay",BalloonRide);
        trick("Nhảy dù",Skydive);
        trick("Chơi bóng",StartBall);
        trick("Ăn bánh",StartFood);
        trick("Thiền",Meditate);
        trick("Hít đất",PushUps);
        trick("Thổi bong bóng",Bubbles);
        trick("Làm mặt",IdleFace);
        trick("Vươn vai",DoStretch);
        trick("Hắt xì",Sneeze);
        trick("Nói gì đó đi",()=>{lastTalk=-100;Say(Chatter(DateTime.Now.Hour),3.5,false);PlaySpecial(3,1);});
        ContextMenu.Items.Add(tricks);
        MenuLine(ContextMenu,"Nhảy một cái",()=>{if(!calm){WakeIfSleeping();if(move==Move.Run)ToRest();if(move==Move.Rest)StartJump(0,true);}});
        MenuLine(ContextMenu,"Nhảy từ trên trời xuống",()=>{if(!calm){WakeIfSleeping();ToRest();Rect w=Work();footY=w.Top+PetH+4;Layout();StartFall(random.Next(2)==0?-260:260,0);}});
        MenuLine(ContextMenu,pausedMovement?"Bật chuyển động":"Tạm dừng chuyển động",()=>{pausedMovement=!pausedMovement;ToRest();Play(0,1);if(!calm)ScheduleRest(1,3);}).IsEnabled=!focus.Quiet;
        MenuLine(ContextMenu,"Về góc màn hình",()=>{ToRest();Place();});
        var size=new MenuItem{Header="Kích cỡ bé Cam"};
        foreach(var pct in new[]{35,50,75,100}){
            int value=pct;
            var item=MenuLine(size,pct+"%"+(pct==50?" (mặc định)":""),()=>{settings.SizePct=value;settings.Save();Restart();});
            item.IsCheckable=true;item.IsChecked=settings.SizePct==pct;
        }
        ContextMenu.Items.Add(size);
        Toggle(ContextMenu,"Ghim trên cùng",Topmost,v=>{Topmost=v;settings.Topmost=v;});
        ContextMenu.Items.Add(new Separator());
        MenuLine(ContextMenu,"Cập nhật & khởi động lại",()=>CheckForUpdate(true));
        MenuLine(ContextMenu,"Thoát Cam Usage",()=>Close());
    }
    void Restart(){
        try{Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location){UseShellExecute=false,WorkingDirectory=ExeDir,Arguments="--after-restart"});}catch(Exception){}
        Close();
    }
    // ------------------------------------------------------------ animation
    void Play(int k,int reps) {
        anim.Stop();special=false;looking=false;
        if(calm){pet.Source=frames[0,0];row=0;col=0;return;}
        row=k;col=0;cycles=reps;pet.Source=frames[row,col];
        anim.Interval=TimeSpan.FromMilliseconds(Times[row][col]);anim.Start();
    }
    /// <summary>A one-shot reaction (wave, squish, dizzy, jiggle) that eye-tracking won't override.</summary>
    void PlaySpecial(int k,int reps){Play(k,reps);if(!calm)special=true;}
    void NextFrame(){
        if(move==Move.Jump||move==Move.Fall||move==Move.Drag||move==Move.Climb||move==Move.Float)return;   // physics drives these frames
        if(move==Move.Sleep){col=col==3?4:3;pet.Source=frames[5,col];anim.Interval=TimeSpan.FromMilliseconds(1300);return;}
        if(++col>=Times[row].Length){
            col=0;
            if(move==Move.Run){ /* keep running until the controller stops */ }
            else if(--cycles<=0){
                if(row==9){Play(10,1);special=true;return;}
                if(row==0){
                    double r=random.NextDouble();
                    if(r<0.14)Play(7,random.Next(2,4));            // types for a bit
                    else if(r<0.26){Play(9,1);special=true;}        // looks around
                    else if(r<0.31)PlaySpecial(6,1);                // wiggles
                    else Play(0,random.Next(1,3));
                }else Play(0,random.Next(1,3));
                return;
            }
        }
        pet.Source=frames[row,col];anim.Interval=TimeSpan.FromMilliseconds(Times[row][col]);
    }

    // --------------------------------------------------------------- motion
    bool Busy(){return memoryWindow!=null||hovering||pressing||move==Move.Drag||menuOpen||open;}
    bool CanRoam(){return settings.Roam && !calm && !Busy() && (DateTime.UtcNow-lastInteraction).TotalSeconds>=2;}
    /// <summary>Hover, press, menu, panel: stop walking now and stand still.</summary>
    void Interrupt(){
        CancelScript();OnPetHover();ResetRunStyle();
        if(peekPhase!=0 && move==Move.Run){peekPhase=0;}
        if(move==Move.Sleep){napUntil=-1;}
        WakeIfSleeping();
        if(move==Move.Run)ToRest();
        chasing=false;
        if(move==Move.Rest && (row==1||row==2))Play(0,1);
    }
    void ToRest(){
        if(move==Move.Jump||move==Move.Fall||move==Move.Drag||move==Move.Climb||move==Move.Float)return;   // let a jump, fall, climb or float finish
        motion.Stop();
        chasing=false;ResetRunStyle();
        bool wasRunning=move==Move.Run;
        move=Move.Rest;
        if(wasRunning||row==1||row==2)Play(0,1);
        Layout();
        ScheduleRest(2.5,7);
    }
    void ScheduleRest(double min,double max){
        if(testing)return;
        rest.Stop();
        rest.Interval=TimeSpan.FromSeconds(min+random.NextDouble()*(max-min));
        rest.Start();
    }
    void StartMotion(){if(testing)return;lastTick=clock.Elapsed.TotalSeconds;motion.Start();}

    // ---- surfaces: the floor of the work area, plus window tops when enabled
    void RefreshSurfaces(bool force){
        double now=clock.Elapsed.TotalSeconds;
        if(!force && now-surfacesAt<0.25)return;
        surfacesAt=now;
        if(!settings.Windows){surfaces=new List<Surface>();return;}
        Rect w=Work();
        var all=Desk.Surfaces(DpiX(),DpiY());
        var keep=new List<Surface>();
        foreach(var s in all)if(s.Top>w.Top+PetH*0.6 && s.Top<w.Bottom-20 && s.Right>w.Left && s.Left<w.Right)keep.Add(s);
        surfaces=keep;
    }
    bool Over(Surface s,double left){double c=left+PetW/2;double m=2+10*K;return c>=s.Left+m && c<=s.Right-m;}
    /// <summary>What Cam is standing on now: true when supported; hwnd is Zero for the floor.</summary>
    bool Supported(out IntPtr hwnd,out Surface on){
        hwnd=IntPtr.Zero;on=new Surface();
        Rect w=Work();
        if(Math.Abs(footY-w.Bottom)<=2.5)return true;
        foreach(var s in surfaces)if(Over(s,petLeft) && Math.Abs(s.Top-footY)<=2.5){hwnd=s.Hwnd;on=s;return true;}
        return false;
    }
    /// <summary>First surface crossed by the feet moving from prevFoot to newFoot, or NaN.</summary>
    double Landing(double prevFoot,double newFoot,double left,out IntPtr hwnd){
        hwnd=IntPtr.Zero;double best=double.NaN;
        foreach(var s in surfaces)
            if(Over(s,left) && prevFoot<=s.Top+0.5 && newFoot>=s.Top && (double.IsNaN(best)||s.Top<best)){best=s.Top;hwnd=s.Hwnd;}
        double floor=Work().Bottom;
        if(newFoot>=floor && (double.IsNaN(best)||floor<best)){best=floor;hwnd=IntPtr.Zero;}
        return best;
    }

    void Decide(){
        if(closed||move!=Move.Rest)return;
        if(!CanRoam()){ScheduleRest(2,2.5);return;}
        RefreshSurfaces(true);
        Rect work=Work();
        IntPtr h;Surface on;
        if(!Supported(out h,out on)){
            if(settings.Gravity){Fall(0,0);return;}
            // no gravity: hop down to the floor
            StartJumpTo(Math.Max(work.Left,Math.Min(work.Right-PetW,petLeft)),work.Bottom,40);return;
        }
        standOn=h;
        double minX=work.Left, maxX=work.Right-PetW;
        if(ChooseActivity(work))return;
        double lo=minX,hi=maxX;
        if(h!=IntPtr.Zero && random.NextDouble()<0.65){lo=Math.Max(minX,on.Left);hi=Math.Min(maxX,on.Right-PetW);}
        double target;int guard=0;
        do{target=lo+random.NextDouble()*Math.Max(1,hi-lo);}while(Math.Abs(target-petLeft)<50 && ++guard<10);
        StartRun(target,(90+random.NextDouble()*60)*KS);
    }
    void StartRun(double target,double speed){
        Rect work=Work();
        runTarget=Math.Max(work.Left-PeekOut(),Math.Min(work.Right-PetW+PeekOut(),target));
        runDir=runTarget>petLeft?1:-1;runSpeed=speed*(0.7+0.45*energy);
        move=Move.Run;
        Play(runDir>0?1:2,int.MaxValue);
        StartMotion();
    }
    /// <summary>dir: -1/1 = hop sideways, 0 = in place.</summary>
    void StartJump(int dir,bool forced){
        Rect work=Work();
        double dx=dir*(50+random.NextDouble()*40)*KS;
        double to=Math.Max(work.Left,Math.Min(work.Right-PetW,petLeft+dx));
        StartJumpTo(to,footY,(forced?48:36+random.NextDouble()*22)*KJ);
    }
    void StartJumpTo(double toX,double toY,double height){
        anim.Stop();rest.Stop();special=false;looking=false;
        jumpFromX=petLeft;jumpFromY=footY;jumpToX=toX;jumpToY=toY;jumpH=height;
        jumpDur=0.42+Math.Sqrt(Math.Max(0,height))/28.0;jumpT0=clock.Elapsed.TotalSeconds;
        Pulse(0.9,1.12,0.09);
        move=Move.Jump;row=4;col=0;pet.Source=frames[4,0];
        StartMotion();
    }
    void Fall(double fvx,double fvy){StartFall(fvx,fvy);}
    public void StartFall(double fvx,double fvy){
        anim.Stop();rest.Stop();special=false;looking=false;chasing=false;
        vx=Math.Max(-MaxSpeed,Math.Min(MaxSpeed,fvx));vy=Math.Max(-MaxSpeed,Math.Min(MaxSpeed,fvy));
        standOn=IntPtr.Zero;
        move=Move.Fall;row=4;col=2;pet.Source=frames[4,2];
        RefreshSurfaces(true);
        StartMotion();
    }
    public static double Arc(double h,double t){return 4*h*t*(1-t);}

    void Step(){
        if(closed){motion.Stop();return;}
        double now=clock.Elapsed.TotalSeconds;
        double dt=Math.Min(0.1,Math.Max(0,now-lastTick)); // clamp after sleep / stalls
        lastTick=now;
        if(move==Move.Run){
            if(Busy()){ToRest();return;}
            if(chasing){
                double target=ChaseX()-PetW/2;
                runTarget=target;runDir=target>petLeft?1:-1;
                if(row!=(runDir>0?1:2))Play(runDir>0?1:2,int.MaxValue);
            }
            StepRun(dt);
        }else if(move==Move.Jump)StepJump(now);
        else if(move==Move.Fall)StepFall(dt);
        else if(move==Move.Climb)StepClimb(dt);
        else if(move==Move.Float)StepFloat(dt);
        else motion.Stop();
    }
    void StepRun(double dt){
        Rect work=Work();
        RefreshSurfaces(false);
        petLeft+=runDir*runSpeed*dt;
        RunExtras(dt);
        double minX=work.Left-PeekOut(),maxX=work.Right-PetW+PeekOut();
        bool arrived=runDir>0?petLeft>=runTarget:petLeft<=runTarget;
        if(petLeft<=minX||petLeft>=maxX){petLeft=Math.Max(minX,Math.Min(maxX,petLeft));arrived=true;}
        IntPtr h;Surface on;
        if(!Supported(out h,out on)){
            Layout();
            if(settings.Gravity){StartFall(runDir*runSpeed*0.7,-90);return;}  // walked off a window edge
            footY=work.Bottom;
        }
        Layout();
        if(!arrived)return;
        if(AfterRun())return;
        if(chasing){
            chasing=false;
            if(OnChaseArrived())return;
            double above=footY-curY;
            if(above>40 && above<320){motion.Stop();move=Move.Rest;StartJumpTo(petLeft,footY,Math.Min(130,above*0.55));return;} // reach for the pointer
        }
        if(EndRunStyle())return;
        if(random.Next(3)==0){motion.Stop();move=Move.Rest;StartJump(-(int)runDir,false);return;}   // turn around with a hop
        ToRest();
    }
    void StepJump(double now){
        double t=Math.Min(1,(now-jumpT0)/jumpDur);
        int f=Math.Min(4,(int)(t*5));
        if(f!=col){col=f;pet.Source=frames[4,col];}
        petLeft=jumpFromX+(jumpToX-jumpFromX)*t;
        footY=jumpFromY+(jumpToY-jumpFromY)*t-Arc(jumpH,t);
        Layout();
        if(t>=1){
            motion.Stop();move=Move.Rest;footY=jumpToY;petLeft=jumpToX;
            RefreshSurfaces(true);
            IntPtr h;Surface on;
            if(settings.Gravity && !Supported(out h,out on)){StartFall((jumpToX-jumpFromX)/jumpDur*0.5,0);return;}
            col=0;row=0;Layout();Play(0,1);ScheduleRest(2.5,7);
        }
    }
    /// <summary>One physics step: gravity, wall bounces, landing on the floor or a window top.</summary>
    public void StepFall(double dt){
        Rect work=Work();
        RefreshSurfaces(false);
        double prev=footY;
        vy=Math.Min(MaxSpeed,vy+Gravity*dt);
        if(parachute){vy=Math.Min(vy,95*KS);vx*=0.985;}
        petLeft+=vx*dt;footY+=vy*dt;
        double minX=work.Left,maxX=work.Right-PetW;
        if(petLeft<minX){petLeft=minX;vx=Math.Abs(vx)*0.55;}
        if(petLeft>maxX){petLeft=maxX;vx=-Math.Abs(vx)*0.55;}
        if(footY-PetH*0.75<work.Top && vy<0){footY=work.Top+PetH*0.75;vy=0;}
        int want=Math.Abs(vx)>650?2:vy<-200?1:2;
        int r=Math.Abs(vx)>650?8:4;
        if(row!=r||col!=want){row=r;col=want;pet.Source=frames[row,col];}
        IntPtr h=IntPtr.Zero;
        double land=vy>0?Landing(prev,footY,petLeft,out h):double.NaN;
        if(vy>0 && !double.IsNaN(land)){
            double impact=parachute?0:vy;
            if(parachute)CloseParachute();
            footY=land;standOn=h;vx=0;vy=0;
            if(h!=IntPtr.Zero)foreach(var s in surfaces)if(s.Hwnd==h){standLeft=s.Left;standTop=s.Top;}
            motion.Stop();move=Move.Rest;row=0;col=0;
            Layout();
            OnLanded(impact);
            return;
        }
        Layout();
    }

    // ---- sleep
    void EnterSleep(){
        if(move!=Move.Rest)return;
        rest.Stop();anim.Stop();special=false;looking=false;
        move=Move.Sleep;row=5;col=3;pet.Source=frames[5,3];ClearFace();
        anim.Interval=TimeSpan.FromMilliseconds(1300);anim.Start();
    }
    void WakeIfSleeping(){if(move==Move.Sleep)WakeUp();}
    void WakeUp(){
        HideBubble();napUntil=-1;
        anim.Stop();move=Move.Rest;row=0;col=0;Layout();
        if(!calm)StartJumpTo(petLeft,footY,34);else Play(0,1);
    }

    // ---- senses: cursor, rubbing, startle, idle, the window under Cam
    void Sense(){
        if(closed||testing||(focus.Quiet&&!settings.Finder))return;
        double now=clock.Elapsed.TotalSeconds;
        double cx,cy;
        if(!Desk.Cursor(DpiX(),DpiY(),out cx,out cy))return;
        if(settings.Finder && !pressing && !menuOpen && shake.Feed(now,cx,cy))LocatePointer();
        if(focus.Quiet)return;
        double mx=cx-curX,my=cy-curY;
        double speed=Math.Sqrt(mx*mx+my*my)/0.1;
        if(Math.Abs(mx)+Math.Abs(my)>1.5)lastCurMove=now;
        curX=cx;curY=cy;
        double ecx=petLeft+PetW/2, ecy=footY-FootOffset()+124*Scale;   // eye line
        double dx=cx-ecx, dy=cy-ecy, dist=Math.Sqrt(dx*dx+dy*dy);

        // nap when the user is away, wake when they come back
        double idle=Desk.IdleSeconds();
        SenseLife(now,idle);
        if(move==Move.Sleep){if(idle<1.5 && napUntil<0)WakeUp();return;}
        if(settings.Nap && !calm && move==Move.Rest && !open && !pressing && idle>240){EnterSleep();return;}

        // ride the window Cam stands on; fall when it moves away or closes
        if(move==Move.Rest && !Busy()){
            RefreshSurfaces(false);
            if(standOn!=IntPtr.Zero){
                bool found=false;
                foreach(var s in surfaces)if(s.Hwnd==standOn){
                    found=true;
                    double sx=s.Left-standLeft, sy=s.Top-standTop;
                    if(Math.Abs(sx)>0.5||Math.Abs(sy)>0.5){petLeft+=sx;footY=s.Top;standLeft=s.Left;standTop=s.Top;Layout();}
                    if(!Over(s,petLeft))found=false;
                    break;
                }
                if(!found){if(settings.Gravity && !calm)StartFall(0,0);else{standOn=IntPtr.Zero;footY=Work().Bottom;Layout();}return;}
            }else{
                Rect w=Work();
                if(footY<w.Bottom-2.5){
                    IntPtr h;Surface on;
                    if(!Supported(out h,out on) && settings.Gravity && !calm && (DateTime.UtcNow-lastInteraction).TotalSeconds>1.5){StartFall(0,0);return;}
                    if(h!=IntPtr.Zero){standOn=h;standLeft=on.Left;standTop=on.Top;}
                }else if(Math.Abs(footY-w.Bottom)>0.5 && footY>w.Bottom){footY=w.Bottom;Layout();}
            }
        }
        if(calm||open)return;

        // startled by a fast swipe close by
        if(move==Move.Rest && !pressing && speed>2800 && dist<170 && now-startleAt>8){
            startleAt=now;OnStartled();StartJumpTo(petLeft,footY,30);return;
        }
        // tickled: rubbing back and forth over Cam
        if(hovering && move==Move.Rest){
            if(Math.Abs(cx-lastRubX)>3){
                int d=cx>lastRubX?1:-1;
                if(d!=rubDir){rubFlips.Add(now);rubDir=d;}
                lastRubX=cx;
            }
            rubFlips.RemoveAll(t=>now-t>1.2);
            if(rubFlips.Count>=4 && now-tickleAt>2.5){tickleAt=now;rubFlips.Clear();PlaySpecial(6,2);OnTickled();return;}
        }
        // eyes follow the pointer while it moves nearby
        if(move==Move.Rest && wall==Wall.Floor && !special && (row==0||row==9||row==10||looking)){
            if(dist<460 && now-lastCurMove<2.5){
                var f=EyeFrame(dx/Scale,dy/Scale);
                if(!looking){anim.Stop();looking=true;}
                if(row!=f[0]||col!=f[1]){row=f[0];col=f[1];pet.Source=frames[row,col];}
            }else if(looking){looking=false;Play(0,1);}
        }
    }

    // --------------------------------------------------------------- update
    // Cam rebuilds itself: when the source next to the exe is newer than the exe,
    // it starts cap-nhat-cam.cmd (close → build → self-test → reopen) and exits.
    static string ExeDir{get{return AppDomain.CurrentDomain.BaseDirectory;}}
    static string Updater{get{return Path.GetFullPath(Path.Combine(ExeDir,"..","cap-nhat-cam.cmd"));}}
    static string Attempted{get{return Path.Combine(Store.DataDir,"last-update.txt");}}
    void WatchSources(){
        try{
            sourceWatcher=new FileSystemWatcher(ExeDir){NotifyFilter=NotifyFilters.LastWrite|NotifyFilters.FileName|NotifyFilters.Size,IncludeSubdirectories=false};
            FileSystemEventHandler h=(o,e)=>{if(IsSource(e.Name))Dispatcher.BeginInvoke(new Action(()=>{updateDebounce.Stop();updateDebounce.Start();}));};
            sourceWatcher.Changed+=h;sourceWatcher.Created+=h;
            sourceWatcher.Renamed+=(o,e)=>{if(IsSource(e.Name))Dispatcher.BeginInvoke(new Action(()=>{updateDebounce.Stop();updateDebounce.Start();}));};
            sourceWatcher.EnableRaisingEvents=true;
        }catch(Exception){}
        updateDebounce.Start();   // also catch changes made while Cam was closed
    }
    static bool IsSource(string name){
        if(string.IsNullOrEmpty(name))return false;
        string n=name.ToLowerInvariant();
        if(n=="localusage.cs")return false;
        return n.EndsWith(".cs")||n=="build.ps1"||n=="cam.png";
    }
    static string SourceSignature(out DateTime newest){
        newest=DateTime.MinValue;
        var parts=new List<string>();
        foreach(var f in Directory.GetFiles(ExeDir)){
            if(!IsSource(Path.GetFileName(f)))continue;
            var fi=new FileInfo(f);
            if(fi.LastWriteTimeUtc>newest)newest=fi.LastWriteTimeUtc;
            parts.Add(fi.Name+":"+fi.Length+":"+fi.LastWriteTimeUtc.Ticks);
        }
        parts.Sort(StringComparer.Ordinal);
        return string.Join("|",parts.ToArray());
    }
    void CheckForUpdate(bool force){
        if(closed||testing)return;
        try{
            if(!File.Exists(Updater)){if(force)MessageBox.Show("Không thấy "+Updater,"Cam Usage");return;}
            DateTime newest;string sig=SourceSignature(out newest);
            if(!force){
                DateTime built=File.GetLastWriteTimeUtc(Assembly.GetExecutingAssembly().Location);
                if(newest<=built.AddSeconds(2))return;
                string last=File.Exists(Attempted)?File.ReadAllText(Attempted):"";
                if(last==sig)return;                    // that exact source already failed to build: don't loop
            }
            Store.WriteAtomic(Attempted,sig);
            ShowToast("Bé Cam đang tự cập nhật, chờ chút nha…");
            var ps=new ProcessStartInfo("cmd.exe","/d /c \""+Updater+"\""){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(Updater)};
            Process.Start(ps);
            Close();
        }catch(Exception ex){if(force)MessageBox.Show(ex.Message,"Cam Usage");}
    }

    // ----------------------------------------------------------------- data
    void OnPoll(){
        if(closed)return;
        if(!busy && DateTime.UtcNow>=nextRefresh)Refresh();
        else if(!busy && snapshot!=null && ((snapshot.Short!=null && snapshot.Short.Expired)||(snapshot.Long!=null && snapshot.Long.Expired))) {
            Paint();
            if((DateTime.UtcNow-lastTry).TotalSeconds>30) Refresh();
        }
        // staleness / reset times change with the clock alone
        if(clock.Elapsed.TotalSeconds-lastRepaint>=15){lastRepaint=clock.Elapsed.TotalSeconds;Paint();if(open)Layout();}
    }
    async void Refresh(){
        if(busy||closed)return;
        if((DateTime.UtcNow-lastTry).TotalSeconds<5)return;
        busy=true;lastTry=DateTime.UtcNow;Paint();Usage fresh=null;missing=false;
        try{fresh=await Task.Run(()=>Usage.Read());}
        catch(FileNotFoundException){missing=true;}
        catch(Exception){}
        if(closed)return;
        ApplyCodex(fresh);
        busy=false;nextRefresh=DateTime.UtcNow.AddSeconds(PollSeconds);Paint();if(open)Layout();
    }
    void ApplyCodex(Usage fresh){
        stale=fresh==null;
        if(fresh!=null){
            snapshot=fresh;
            alerts.Observe("Codex","5 giờ",fresh.Short,settings.Threshold);
            alerts.Observe("Codex","Tuần",fresh.Long,settings.Threshold);
        }
    }
    void ShowToast(string message,bool warning=true){
        if(testing)return;
        try{
            if(notifier==null){
                notifier=new Forms.NotifyIcon();
                try{notifier.Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);}catch(Exception){notifier.Icon=System.Drawing.SystemIcons.Information;}
                notifier.Text="Cam Usage";
                notifierHide=new DispatcherTimer{Interval=TimeSpan.FromSeconds(20)};
                notifierHide.Tick+=(o,e)=>{notifierHide.Stop();notifier.Visible=false;};
            }
            notifier.Visible=true;
            notifier.ShowBalloonTip(8000,"Cam",message,warning?Forms.ToolTipIcon.Warning:Forms.ToolTipIcon.Info);
            notifierHide.Stop();notifierHide.Start();
        }catch(Exception){}
    }

    // ---------------------------------------------------------------- paint
    void PaintRow(ServiceView v,int i,WindowUsage w,string fallbackLabel,bool old,StringBuilder info,ref bool any){
        string label=w==null?fallbackLabel:w.Duration;
        v.Labels[i].Text=label;
        bool valid=w!=null && !w.Expired;
        int pct=valid?w.Shown(settings.Remaining):0;
        string str=valid?pct.ToString(CultureInfo.InvariantCulture)+"%":"—";
        double used=valid?w.Used:0;
        string color=!valid||old?Muted:used>=90?Red:used>=70?Clay:Green;
        if(valid)any=true;
        v.Values[i].Text=str;
        v.Values[i].Foreground=Ink(valid && used>=90 && !old?Red:valid?Dark:Muted);
        double fill=valid?(settings.Remaining?w.Remaining:w.Used):0;
        v.Meters[i].Width=MeterW*Math.Max(0,Math.Min(100,fill))/100;
        v.Meters[i].Background=Ink(color);
        string reset=valid?w.When:w!=null?"Đang đặt lại":"Chưa có dữ liệu";
        v.Dates[i].Text="↻ "+label+"  "+reset;
        v.Dates[i].Visibility=expanded?Visibility.Visible:Visibility.Collapsed;
        info.Append("  "+label+"  "+str+"  ·  "+reset+"\n");
    }
    void Paint(){
        panelDirty=true;
        var info=new StringBuilder();
        string mode=settings.Remaining?"Còn lại":"Đã dùng";
        // Codex
        bool cold=stale || (snapshot!=null && (Clock.UtcNow-snapshot.AtUtc).TotalMinutes>5);
        bool cany=false;
        info.Append("Codex ("+mode.ToLowerInvariant()+")\n");
        PaintRow(codexView,0,snapshot==null?null:snapshot.Short,"5 giờ",cold,info,ref cany);
        PaintRow(codexView,1,snapshot==null?null:snapshot.Long,"Tuần",cold,info,ref cany);
        bool cun=!cany && !busy;
        codexView.Led.Background=Ink(busy?Clay:cold||cun?Red:Green);
        codexView.Status.Text=cun?"Chưa có số":busy && !cany?"Đang tải…":mode+(cold?" *":"");
        codexView.Footer.Text=cun?(missing?"Chưa tìm thấy Codex":"Kiểm tra đăng nhập Codex"):
            busy?"Đang cập nhật…":(cold?"Số liệu cũ · ":"Cập nhật ")+(snapshot==null?"":snapshot.AtUtc.ToLocalTime().ToString("HH:mm",CultureInfo.InvariantCulture));
        codexView.Footer.Visibility=expanded||cun?Visibility.Visible:Visibility.Collapsed;

        PaintFocus();PlaceBadge();
        hint.Text=expanded?"Bấm bảng để thu gọn · Esc đóng":"Bấm bảng xem giờ đặt lại Codex";
        box.ToolTip=info.ToString().TrimEnd();
    }

    // ---------------------------------------------------------------- tests
    void SaveView(string path) {
        double w=Width,h=Height;
        Measure(new Size(w,h));Arrange(new Rect(0,0,w,h));UpdateLayout();
        body.Measure(new Size(w,h));body.Arrange(new Rect(0,0,w,h));body.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)Math.Ceiling(w*2),(int)Math.Ceiling(h*2),192,192,PixelFormats.Pbgra32);
        bitmap.Render(body);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bitmap));
        using(var file=File.Create(path))enc.Save(file);
    }
    static int passed=0;
    static readonly List<string> failures=new List<string>();
    static void Assert(bool ok,string reason){if(ok)passed++;else failures.Add(reason);}
    static Map J(string json){return new JavaScriptSerializer().DeserializeObject(json) as Map;}
    string V(ServiceView v){return v.Values[0].Text+"/"+v.Values[1].Text;}
    /// <summary>Offline self-test. Fake clock 2030-01-01T00:00:00Z, temp data dir, no network.</summary>
    int Check(string outDir,bool live) {
        testing=true;pausedMovement=false;
        var report=new StringBuilder();
        DateTime fake=new DateTime(2030,1,1,0,0,0,DateTimeKind.Utc);
        Clock.UtcNowSource=delegate{return fake;};
        // ---- Codex
        snapshot=Usage.Parse(J(@"{""rateLimitsByLimitId"":{""codex"":{""primary"":{""usedPercent"":82,""windowDurationMins"":300},""secondary"":{""usedPercent"":35,""windowDurationMins"":10080}}},""rateLimits"":{""primary"":{""usedPercent"":0}}}"));
        snapshot.AtUtc=fake;Paint();
        Assert(V(codexView)=="18%/65%","Codex còn lại 18/65: "+V(codexView));
        settings.Remaining=false;Paint();Assert(V(codexView)=="82%/35%","Codex đã dùng 82/35");settings.Remaining=true;
        stale=true;Paint();Assert(codexView.Status.Text.Contains("*"),"Codex số cũ có *");stale=false;
        snapshot=Usage.Parse(J(@"{""rateLimits"":{""primary"":{""usedPercent"":73,""windowDurationMins"":10080}}}"));snapshot.AtUtc=fake;Paint();
        Assert(V(codexView)=="—/27%","Codex chỉ có tuần");
        snapshot=Usage.Parse(J(@"{""rateLimits"":{""primary"":{""usedPercent"":99,""windowDurationMins"":300,""resetsAt"":1}}}"));snapshot.AtUtc=fake;Paint();
        Assert(codexView.Values[0].Text=="—","Codex qua giờ đặt lại");

        CheckFocus(fake,outDir);CheckPointer();
        CheckMemory(fake);

        // ---- missing or stale Codex readings
        Usage.Override=delegate{throw new FileNotFoundException();};
        try{Usage fresh=null;missing=false;try{fresh=Usage.Read();}catch(FileNotFoundException){missing=true;}ApplyCodex(fresh);}finally{Usage.Override=null;}
        Paint();
        Assert(codexView.Status.Text=="Chưa có số" || codexView.Status.Text.Contains("*"),"Codex lỗi");
        Assert(badge.Visibility==Visibility.Collapsed,"Lỗi Codex không hiện số trên đầu Cam");
        snapshot=Usage.Parse(J(@"{""rateLimitsByLimitId"":{""codex"":{""primary"":{""usedPercent"":82,""windowDurationMins"":300},""secondary"":{""usedPercent"":35,""windowDurationMins"":10080}}}}"));snapshot.AtUtc=fake;stale=false;
        Usage.Override=delegate{throw new IOException("mất mạng");};
        try{Usage fresh=null;try{fresh=Usage.Read();}catch(Exception){}ApplyCodex(fresh);}finally{Usage.Override=null;}
        Paint();Assert(stale && codexView.Status.Text.Contains("*") && V(codexView)=="18%/65%","Mất mạng: Codex giữ số cũ, đánh dấu *");

        // ---- alerts: 12 → 10 → 8 → 8 fires once
        Fired.Clear();
        var a=new Alerts(Path.Combine(Store.DataDir,"alerts-test.json"));
        a.Notify=delegate(string s,string m){Fired.Add(m);};
        DateTime r1=Clock.FromUnix(1893474000);
        foreach(var used in new[]{88.0,90.0,92.0,92.0})a.Observe("Codex","5 giờ",new WindowUsage{Used=used,Minutes=300,ResetUtc=r1},10);
        Assert(Fired.Count==1,"12→10→8→8 chỉ báo 1 lần (được "+Fired.Count+")");
        Assert(Fired.Count>0 && Fired[0].StartsWith("Codex · 5 giờ còn 10% · Đặt lại lúc "),"Nội dung cảnh báo: "+(Fired.Count>0?Fired[0]:""));
        var a2=new Alerts(Path.Combine(Store.DataDir,"alerts-test.json"));a2.Notify=a.Notify;
        a2.Observe("Codex","5 giờ",new WindowUsage{Used=93,Minutes=300,ResetUtc=r1},10);
        Assert(Fired.Count==1,"Mở lại ứng dụng không báo lại");
        a2.Observe("Codex","5 giờ",new WindowUsage{Used=93,Minutes=300,ResetUtc=r1.AddHours(5)},10);
        Assert(Fired.Count==2,"Kỳ đặt lại mới báo lại");
        Fired.Clear();
        foreach(var used in new[]{92.0,88.0,91.0,92.0,85.0,93.0})a2.Observe("Codex","Tuần",new WindowUsage{Used=used,Minutes=10080},10);
        Assert(Fired.Count==2,"Không có giờ đặt lại: chỉ báo khi đi từ trên xuống (được "+Fired.Count+")");
        a2.Observe("Codex","Tuần",new WindowUsage{Used=95,Minutes=10080},0);
        Assert(Fired.Count==2,"Ngưỡng 0 = tắt cảnh báo");
        Fired.Clear();

        // ---- motion math
        Assert(Math.Abs(Arc(50,0.5)-50)<1e-9 && Arc(50,0)==0 && Arc(50,1)==0,"Cung nhảy 4H·t·(1−t)");

        // ---- previews: hidden, open, detail
        snapshot=Usage.Parse(J(@"{""rateLimitsByLimitId"":{""codex"":{""primary"":{""usedPercent"":82,""windowDurationMins"":300,""resetsAt"":1893466800},""secondary"":{""usedPercent"":35,""windowDurationMins"":10080,""resetsAt"":1894060800}}}}"));
        snapshot.AtUtc=fake;stale=false;missing=false;
        petLeft=300;footY=760;open=false;Layout();Paint();
        SaveView(Path.Combine(outDir,"preview-hidden.png"));
        Assert(Width<=Solo+1 && box.Visibility==Visibility.Collapsed,"Khởi động: chỉ có bé Cam, khung nhỏ");
        double feet=Top+petY+FootOffset();
        open=true;Paint();Layout();
        Assert(box.Visibility==Visibility.Visible && Math.Abs(Top+petY+FootOffset()-feet)<0.5,"Mở bảng: chân Cam đứng yên");
        SaveView(Path.Combine(outDir,"preview-open.png"));
        expanded=true;Paint();Layout();SaveView(Path.Combine(outDir,"preview-detail.png"));
        Assert(Math.Abs(Top+petY+FootOffset()-feet)<0.5,"Xem chi tiết: chân Cam đứng yên");
        Assert(Canvas.GetTop(box)+box.ActualHeight<=petY+HeadRoom && Math.Abs(Canvas.GetTop(tail)+3-box.ActualHeight)<2,"Bảng chi tiết không che Cam");
        WorkOverride=delegate{return new Rect(0,0,1366,PetH+box.DesiredSize.Height+35);};
        Rect wk=Work();
        footY=wk.Top+PetH+box.DesiredSize.Height/2;petLeft=wk.Left+600;Layout();
        double bx=Left+Canvas.GetLeft(box), by=Top+Canvas.GetTop(box), px=Left+petX, py=Top+petY;
        bool overlap=bx<px+PetW-4 && bx+PanelW>px+4 && by<py+PetH-20 && by+box.DesiredSize.Height>py+30;
        Assert(besides && !overlap && by>=wk.Top-0.5,"Thiếu chỗ: bảng đứng cạnh Cam, không che bé");
        SaveView(Path.Combine(outDir,"preview-tight.png"));
        WorkOverride=null;wk=Work();
        footY=wk.Top+40;petLeft=wk.Left+400;expanded=false;Layout();
        Assert(below && Top+Canvas.GetTop(box)>Top+petY,"Sát mép trên: bảng lật xuống dưới");
        expanded=true;open=false;Layout();

        // ---- physics: fall onto a window top, walk off its edge, bounce off a wall
        WorkOverride=delegate{return new Rect(0,0,1600,860);};
        Desk.Override=delegate{var l=new List<Surface>();l.Add(new Surface(new IntPtr(7),300,900,500));return l;};
        settings.Windows=true;settings.Gravity=true;
        petLeft=450;footY=150;StartFall(0,0);
        for(int i=0;i<600 && move==Move.Fall;i++)StepFall(1/60.0);
        Assert(move==Move.Rest && Math.Abs(footY-500)<0.01 && standOn==new IntPtr(7),"Rơi xuống đứng trên cửa sổ (foot="+footY+")");
        IntPtr hh;Surface onn;
        Assert(Supported(out hh,out onn) && hh==new IntPtr(7),"Đang đứng trên cửa sổ");
        petLeft=900-PetW/2+20;
        Assert(!Supported(out hh,out onn),"Bước ra khỏi mép cửa sổ thì hết chỗ đứng");
        StartFall(200,0);
        for(int i=0;i<600 && move==Move.Fall;i++)StepFall(1/60.0);
        Assert(move==Move.Rest && Math.Abs(footY-860)<0.01 && standOn==IntPtr.Zero,"Rơi tiếp xuống mép dưới màn hình");
        petLeft=20;footY=860;StartFall(-2000,-900);
        double minLeft=petLeft;
        for(int i=0;i<900 && move==Move.Fall;i++){StepFall(1/60.0);minLeft=Math.Min(minLeft,petLeft);}
        Assert(move==Move.Rest && minLeft>=0 && petLeft>0 && Math.Abs(footY-860)<0.01,"Ném vào tường: nảy lại, đáp đất, không ra ngoài màn hình");
        petLeft=450;footY=100;StartFall(0,0);
        for(int i=0;i<600 && move==Move.Fall;i++)StepFall(1/60.0);
        Assert(row==8 || row==5,"Rơi mạnh thì chóng mặt hoặc xẹp người (row "+row+")");
        Desk.Override=null;WorkOverride=null;move=Move.Rest;standOn=IntPtr.Zero;Play(0,1);

        // ---- eyes follow the pointer
        var ef=EyeFrame(300,0);Assert(ef[0]==9&&ef[1]==3,"Mắt nhìn sang phải");
        ef=EyeFrame(-300,10);Assert(ef[0]==10&&(ef[1]==4||ef[1]==6),"Mắt nhìn sang trái");
        ef=EyeFrame(0,300);Assert((ef[0]==9&&ef[1]==7)||(ef[0]==10&&ef[1]==0),"Mắt nhìn xuống");
        ef=EyeFrame(0,0);Assert(ef[0]==9&&ef[1]==0,"Chuột ngay trên bé: mắt nhìn thẳng");

        // ---- climbing the right edge, hanging, the top edge, letting go
        WorkOverride=delegate{return new Rect(0,0,1600,860);};
        Desk.Override=delegate{return new List<Surface>();};     // no real windows in the way
        settings.Climb=true;settings.Gravity=true;settings.Talk=true;
        petLeft=1600-PetW;footY=860;open=false;Layout();
        StartClimb(true);climbTarget=400;
        Assert(wall==Wall.Right && Math.Abs(fxRotate.Angle+90)<0.01,"Leo tường phải: xoay -90°");
        double feetX=Left+Solo/2+(PetH/2-(PetH-FootOffset()));
        Assert(Math.Abs(feetX-1600)<0.6,"Leo tường: chân sát mép màn hình ("+feetX+")");
        for(int i=0;i<900 && climb==ClimbPhase.Up;i++)StepClimb(1/30.0);
        Assert(climb==ClimbPhase.Hang && Math.Abs(cY-400)<0.01,"Leo lên tới độ cao rồi bám");
        SaveView(Path.Combine(outDir,"preview-climb.png"));
        climb=ClimbPhase.Up;climbTarget=0;
        for(int i=0;i<900 && wall==Wall.Right;i++)StepClimb(1/30.0);
        if(wall==Wall.Right){ToCeiling(Work());}
        if(climb==ClimbPhase.Hang){ToCeiling(Work());}
        Assert(wall==Wall.Top && Math.Abs(fxRotate.Angle-180)<0.01 && Top<=0.5,"Lên tới góc thì đi lộn ngược trên mép trên");
        SaveView(Path.Combine(outDir,"preview-ceiling.png"));
        LetGo();
        Assert(wall==Wall.Floor && move==Move.Fall,"Buông tay thì rơi");
        for(int i=0;i<900 && move==Move.Fall;i++)StepFall(1/60.0);
        Assert(move==Move.Rest && Math.Abs(footY-860)<0.01 && wall==Wall.Floor,"Rơi xuống đứng thẳng lại (move "+move+", foot "+footY+", wall "+wall+")");
        // speech bubble keeps the feet still
        petLeft=600;CancelScript();HideBubble();ClearFace();Layout();
        double feet2=Top+petY+FootOffset();
        hovering=true;hoverSince=2;hoverSaid=false;
        lastHourSaid=DateTime.Now.Hour;
        SenseLife(4.1,10);
        Assert(hoverSaid && lastCheer>=0,"Rê chuột hai giây để Cam cổ vũ");
        hovering=false;
        Assert(bubble.Visibility==Visibility.Visible && Math.Abs(Top+petY+FootOffset()-feet2)<0.5,"Bong bóng lời: chân đứng yên");
        Assert(lastCheer>=0 && face!=Face.None && nextCheer>Now+230,"Cổ vũ kèm biểu cảm và giãn cách");
        int previousCheer=lastCheer;
        HideBubble();ClearFace();Play(0,1);
        nextCheer=Now-1;lastTalk=Now-20;
        SenseLife(Now,10);
        Assert(lastCheer!=previousCheer,"Cổ vũ không lặp câu vừa nói");
        SaveView(Path.Combine(outDir,"preview-bubble.png"));
        HideBubble();ClearFace();
        settings.Talk=false;
        Cheer();
        Assert(bubble.Visibility==Visibility.Collapsed && face!=Face.None,"Tắt lời thoại vẫn có biểu cảm");
        settings.Talk=true;ClearFace();
        focus.Start(15,fake);Cheer();
        Assert(face==Face.None && bubble.Visibility==Visibility.Collapsed,"Cổ vũ nhường chỗ cho hẹn giờ");
        focus.Stop();
        double previousLeft=petLeft;
        foreach(double edge in new[]{0.0,1600-PetW}){
            petLeft=edge;
            Say("Cam bé xíu, mà tin em nhiều lắm!",5,true);
            Assert(Math.Abs(Left+petX-edge)<0.5 && Left>=-0.5 && Left+Width<=1600.5,"Bong bóng nằm trong mép màn hình");
            HideBubble();
        }
        petLeft=previousLeft;Layout();
        Assert(Math.Abs(Top+petY+FootOffset()-feet2)<0.5 && bubble.Visibility==Visibility.Collapsed,"Tắt bong bóng: chân vẫn đứng yên");
        CheckComedy(outDir,fake);
        // peeking out past the edge is allowed only while peeking
        peekPhase=1;StartRun(5000,110);Assert(Math.Abs(runTarget-(1600-PetW+PetW*0.55))<0.01,"Ló đầu: được ra quá mép nửa người");
        motion.Stop();move=Move.Rest;peekPhase=0;
        StartRun(5000,110);Assert(Math.Abs(runTarget-(1600-PetW))<0.01,"Bình thường: không ra khỏi màn hình");
        motion.Stop();move=Move.Rest;
        // every activity can be picked without errors
        for(int i=0;i<200;i++){move=Move.Rest;wall=Wall.Floor;CancelScript();try{ChooseActivity(Work());}catch(Exception ex){Assert(false,"Hoạt động lỗi: "+ex.Message);break;}motion.Stop();if(wall!=Wall.Floor)SetWall(Wall.Floor);petLeft=600;footY=860;}
        Assert(Chatter(23).Length>0 && Chatter(8).Length>0 && Chatter(12).Length>0,"Câu nói theo giờ");
        move=Move.Rest;SetWall(Wall.Floor);HideBubble();CancelScript();CloseToys();ResetRunStyle();DropProps();ClearFace();WorkOverride=null;Desk.Override=null;Play(0,1);
        // faces draw over the resting frame and clear themselves when the sprite moves
        SetFace(Face.Love,3,true,true,"open");
        Assert(face==Face.Love && faceLayer.Children.Count>8 && row==0 && col==0,"Biểu cảm: vẽ được mặt lên khung đứng yên");
        petLeft=300;footY=760;open=false;Layout();
        SaveView(Path.Combine(outDir,"preview-face.png"));
        row=1;col=2;TickFace();
        Assert(face==Face.None && faceLayer.Children.Count==0,"Biểu cảm: tự tắt khi bé cử động");
        foreach(Face f in Enum.GetValues(typeof(Face))){try{SetFace(f,1,true,true,"smile");}catch(Exception ex){Assert(false,"Mặt "+f+": "+ex.Message);}}
        ClearFace();Play(0,1);
        expanded=true;
        report.AppendLine("Bé Cam · "+(live?"--check-live":"--check")+" · "+(int)Math.Round(K*100)+"%");
        report.AppendLine("Mô phỏng · Codex "+V(codexView));

        if(live){
            Clock.UtcNowSource=delegate{return DateTime.UtcNow;};
            Usage real=null;try{real=Usage.Read();}catch(Exception){}
            snapshot=null;ApplyCodex(real);
            HideBubble();ClearFace();Play(0,1);open=false;Paint();Layout();
            SaveView(Path.Combine(outDir,"preview-live.png"));
            Assert(badge.Visibility==Visibility.Collapsed && box.Visibility==Visibility.Collapsed,"Cam thu gọn không hiện số");
            open=true;expanded=false;Paint();Layout();
            Assert(badge.Visibility==Visibility.Collapsed && box.Visibility==Visibility.Visible && clockPanel.Visibility==Visibility.Collapsed,"Bảng Codex thu gọn");
            SaveView(Path.Combine(outDir,"preview-live-open.png"));
            report.AppendLine("Codex thật: "+(real==null?"không đọc được":(real.Short==null?"—":real.Short.Shown(true)+"%")+" / "+(real.Long==null?"—":real.Long.Shown(true)+"%")));
        }
        report.AppendLine("Đạt "+passed+" · Lỗi "+failures.Count);
        foreach(var f in failures)report.AppendLine("  ✗ "+f);
        File.WriteAllText(Path.Combine(outDir,"test-result.txt"),report.ToString(),new UTF8Encoding(true));
        return failures.Count==0?0:1;
    }

    [STAThread] public static int Main(string[] args){
        string dir=AppDomain.CurrentDomain.BaseDirectory;
        if(args.Length==1 && (args[0]=="--install-codex-watch" || args[0]=="--remove-codex-watch")){
            try{
                var hooks=CodexRegistration.Local();
                bool install=args[0]=="--install-codex-watch";
                hooks.Configure(install);
                return hooks.Installed()==(install?CodexRegistration.Events.Length:0)?0:1;
            }catch(Exception){return 1;}
        }
        bool check=args.Length>0 && (args[0]=="--check"||args[0]=="--check-live");
        try{
            var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
            ApplySize(check && args[0]=="--check"?50:CamSettings.Load().SizePct);
            if(check){
                string data=Path.Combine(Path.GetTempPath(),"CamUsageCheck-"+Guid.NewGuid().ToString("N").Substring(0,8));
                Store.DataDir=data;
                try{
                    var preview=new Cam();
                    int result=preview.Check(dir,args[0]=="--check-live");
                    if(result!=0)return result;
                    app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
                    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                    WatchChecks.Run(dir);
                    preview.CheckCodexWatch(dir,data);
                    return 0;
                }
                finally{try{Directory.Delete(data,true);}catch{}}
            }
            bool created;
            using(var lockHandle=new Mutex(true,@"Local\CamUsagePixelCodex-v2",out created)){
                if(!created && Array.IndexOf(args,"--after-restart")>=0){
                    // restarting after a size change: wait for the old Cam to let go
                    try{created=lockHandle.WaitOne(6000);}catch(AbandonedMutexException){created=true;}
                }
                if(!created){EventWaitHandle signal;if(EventWaitHandle.TryOpenExisting(@"Local\CamUsageShow-v2",out signal)){signal.Set();signal.Close();}return 0;}
                using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\CamUsageShow-v2")){
                    var win=new Cam();
                    var listener=ThreadPool.RegisterWaitForSingleObject(signal,delegate(object a,bool t){win.Dispatcher.BeginInvoke(new Action(()=>{win.ToRest();win.Place();win.Topmost=true;win.Play(3,1);}));},null,-1,false);
                    int result=app.Run(win);listener.Unregister(null);return result;
                }
            }
        }catch(Exception ex){
            if(check)File.WriteAllText(Path.Combine(dir,"test-result.txt"),ex.ToString());
            else MessageBox.Show("Không thể mở Cam Usage. Hãy kiểm tra .NET Framework và mở lại.\n\n"+ex.Message,"Cam Usage");
            return 1;
        }
    }
}
}
