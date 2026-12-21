using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace CamWidget {

/// <summary>A tiny click-through window for Cam's toys (ball, cookie) anywhere on screen.</summary>
sealed class PropWindow : Window {
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int i,int v);
    public PropWindow(UIElement content,double w,double h){
        WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;Topmost=true;
        ShowInTaskbar=false;ShowActivated=false;ResizeMode=ResizeMode.NoResize;Width=w;Height=h;
        Content=content;IsHitTestVisible=false;Focusable=false;
        SourceInitialized+=(o,e)=>{
            try{var hwnd=new WindowInteropHelper(this).Handle;SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x20|0x08000000|0x80);}catch(Exception){}
        };
    }
}

/// <summary>
/// Cam as a little creature: moods and a daily rhythm decide what it does next — climbing the
/// screen edges, walking upside down along the top, peeking and hiding, hopping onto windows,
/// flips, rolls, zoomies, a balloon ride, a parachute, push-ups, meditation, playing ball,
/// snacking — with a face that changes (happy, laughing, surprised, sleepy, in love, angry,
/// sad, winking, dizzy, smug, starry-eyed, worried), blushing, sweat, and floating emotes.
/// </summary>
public sealed partial class Cam {
    enum Wall{Floor,Left,Right,Top}
    enum ClimbPhase{Up,Hang,Down,Ceiling}
    enum Face{None,Happy,Laugh,Surprised,Closed,Love,Angry,Sad,Wink,Dizzy,Smug,Star,Worried,
        Shades,Professor,Cat,Tongue,Detective,SideEye,Sparkle,Swirl,Bot,Puff}
    enum Chase{Cursor,Ball,Food}
    enum FloatKind{Balloon,Meditate}

    Wall wall=Wall.Floor;
    ClimbPhase climb;
    double wallX, wallY, cX, cY;
    double climbTarget, climbSpeed, climbDir, hangUntil, climbFrameAt;
    bool climbAfter; int peekPhase; bool peekFull;
    double napUntil=-1;
    Chase chaseKind=Chase.Cursor;

    // run styles
    bool rolling, moonwalk, zoom, whistle; double extrasAt;

    // floating
    FloatKind floatKind; double floatT0, floatUntil, floatBase, floatX0;
    bool parachute;

    readonly ScaleTransform fxScale=new ScaleTransform(1,1);
    readonly RotateTransform fxRotate=new RotateTransform(0);
    readonly TranslateTransform fxShake=new TranslateTransform(0,0);
    double effectUntil=-1;

    Border bubble; Grid bubbleHost; TextBlock bubbleText; readonly DispatcherTimer bubbleTimer=new DispatcherTimer();
    double lastTalk=-100;
    double nextCheer=5;
    int lastCheer=-1;
    static readonly Face[] CheerFaces={Face.Wink,Face.Love,Face.Laugh,Face.Happy,Face.Star};
    Canvas fx;                    // floating emotes, in window coordinates
    Canvas faceLayer;             // drawn over the sprite, in sprite pixels (192 × 208)
    Canvas balloonArt, chuteArt;
    Face face=Face.None; double faceUntil=-1;

    // toys
    PropWindow ballWin, foodWin;
    double bx, by, bvx, bvy, ballUntil=-1, ballR, kickAt=-10;
    double foodX, foodY; bool foodOut;
    readonly DispatcherTimer toyTimer=new DispatcherTimer();

    // moods, 0..1
    double energy, boredom=0.2, happiness=0.65;
    readonly List<double> throwsAt=new List<double>();
    double sulkUntil=-1, idlePrev=0, hoverSince=-1, pokeAt=-100, zAt=-100; bool hoverSaid; string morningDay=""; int lastHourSaid=-1;

    sealed class Beat{public double Wait;public Action Do;public bool UntilRest;}
    readonly Queue<Beat> script=new Queue<Beat>();
    readonly DispatcherTimer scriptTimer=new DispatcherTimer();
    double beatDue=-1;

    const double Solo=160, Room=76;
    double HeadSpace{get{return 51*Scale;}}

    double Now{get{return clock.Elapsed.TotalSeconds;}}
    string Pick(params string[] lines){return lines[random.Next(lines.Length)];}
    static readonly SolidColorBrush BodyInk=Frozen("#E66A48"), EyeInk=Frozen("#33100A"), Pink=Frozen("#FF7F9B"),
        Blue=Frozen("#62B8F0"), Gold=Frozen("#FFC83D"), Heart=Frozen("#E8354F"), White=Frozen("#FFFFFF"), Grey=Frozen("#B9A99C");
    static SolidColorBrush Frozen(string hex){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;}

    void InitLife(){
        var group=new TransformGroup();
        group.Children.Add(fxScale);group.Children.Add(fxRotate);group.Children.Add(fxShake);
        petRoot.RenderTransform=group;petRoot.RenderTransformOrigin=new Point(0.5,1);
        faceLayer=new Canvas{Width=192,Height=208,IsHitTestVisible=false,RenderTransform=new ScaleTransform(Scale,Scale),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};
        RenderOptions.SetEdgeMode(faceLayer,EdgeMode.Aliased);
        petRoot.Children.Add(faceLayer);
        bubbleText=new TextBlock{FontFamily=new FontFamily("Segoe UI"),FontSize=11.5,FontWeight=FontWeights.Bold,
            Foreground=Ink(Dark),TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,MaxWidth=160};
        bubble=new Border{Background=Ink(Ivory),BorderBrush=Ink(Dark),BorderThickness=new Thickness(2),
            CornerRadius=new CornerRadius(9),Padding=new Thickness(7,2,7,3),Child=bubbleText,
            Visibility=Visibility.Collapsed,IsHitTestVisible=false,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom};
        bubbleHost=new Grid{IsHitTestVisible=false};
        bubbleHost.Children.Add(bubble);
        Add(body,bubbleHost,0,0);
        fx=new Canvas{IsHitTestVisible=false};Panel.SetZIndex(fx,40);Add(body,fx,0,0);
        balloonArt=BalloonArt();chuteArt=ChuteArt();
        balloonArt.Visibility=chuteArt.Visibility=Visibility.Collapsed;
        Add(body,balloonArt,0,0);Add(body,chuteArt,0,0);
        bubbleTimer.Tick+=(o,e)=>{bubbleTimer.Stop();HideBubble();};
        scriptTimer.Interval=TimeSpan.FromMilliseconds(100);
        scriptTimer.Tick+=(o,e)=>RunBeats();
        toyTimer.Interval=TimeSpan.FromMilliseconds(33);
        toyTimer.Tick+=(o,e)=>StepToys();
        int h=DateTime.Now.Hour;
        energy=h>=6&&h<12?0.9:h<18?0.8:h<23?0.7:0.45;
    }

    // ================================================================= face
    void Px(double x,double y,double w,double h,Brush b){
        var r=new Rectangle{Width=w,Height=h,Fill=b};
        Canvas.SetLeft(r,x);Canvas.SetTop(r,y);faceLayer.Children.Add(r);
    }
    void Cover(){Px(63,105,24,40,BodyInk);Px(107,105,24,40,BodyInk);}
    void Chevron(double cx,double cy,bool up,Brush b){   // ^ (up) or v
        double s=up?-1:1;
        Px(cx-10,cy+s*4-2,5,5,b);Px(cx-6,cy-2,5,5,b);Px(cx-2,cy-s*4-2,5,5,b);Px(cx+2,cy-2,5,5,b);Px(cx+6,cy+s*4-2,5,5,b);
    }
    void Arrow(double cx,double cy,int dir,Brush b){       // > (dir 1) or < (dir -1)
        Px(cx-dir*6-2,cy-10,5,5,b);Px(cx-dir*2-2,cy-6,5,5,b);Px(cx+dir*2-2,cy-2,5,5,b);Px(cx-dir*2-2,cy+2,5,5,b);Px(cx-dir*6-2,cy+6,5,5,b);
    }
    void Ring(double cx,double cy,double w,double h,Brush b){
        Px(cx-w/2,cy-h/2,w,4,b);Px(cx-w/2,cy+h/2-4,w,4,b);Px(cx-w/2,cy-h/2,4,h,b);Px(cx+w/2-4,cy-h/2,4,h,b);
    }
    void HeartPx(double cx,double cy,Brush b){
        Px(cx-8,cy-6,6,4,b);Px(cx+2,cy-6,6,4,b);Px(cx-9,cy-2,18,4,b);Px(cx-7,cy+2,14,4,b);Px(cx-4,cy+6,8,3,b);Px(cx-2,cy+9,4,2,b);
    }
    void StarPx(double cx,double cy,Brush b){
        Px(cx-2,cy-9,4,5,b);Px(cx-9,cy-3,18,5,b);Px(cx-5,cy+2,10,4,b);Px(cx-7,cy+6,4,4,b);Px(cx+3,cy+6,4,4,b);
    }
    void Cross(double cx,double cy,Brush b){
        for(int i=-2;i<=2;i++){Px(cx+i*4-2,cy+i*4-2,5,5,b);Px(cx+i*4-2,cy-i*4-2,5,5,b);}
    }
    void Mouth(string kind){
        if(kind=="o")Ring(97,152,10,10,EyeInk);
        else if(kind=="smile"){Px(87,149,4,4,EyeInk);Px(90,153,4,3,EyeInk);Px(94,155,8,3,EyeInk);Px(102,153,4,3,EyeInk);Px(105,149,4,4,EyeInk);}
        else if(kind=="open"){Px(89,148,16,12,EyeInk);Px(92,154,10,5,Heart);}
        else if(kind=="flat")Px(90,152,14,3,EyeInk);
        else if(kind=="smirk"){Px(92,152,12,3,EyeInk);Px(103,148,3,4,EyeInk);}
        else if(kind=="wobble"){Px(88,153,4,3,EyeInk);Px(92,150,4,3,EyeInk);Px(96,153,4,3,EyeInk);Px(100,150,4,3,EyeInk);Px(104,153,4,3,EyeInk);}
    }
    void Blush(){
        foreach(var x in new[]{46.0,130.0}){var e=new Ellipse{Width=18,Height=9,Fill=Pink,Opacity=0.65};Canvas.SetLeft(e,x);Canvas.SetTop(e,140);faceLayer.Children.Add(e);}
    }
    void SweatPx(){Px(152,74,4,4,Blue);Px(150,78,8,5,Blue);Px(149,83,10,6,Blue);Px(151,89,6,3,Blue);Px(152,80,2,2,White);}
    void Tear(double x){Px(x,141,5,6,Blue);Px(x-1,147,7,7,Blue);}
    void Brows(bool angry){
        // angry: inner ends low (\ /); sad/worried: inner ends high (/ \)
        double s=angry?1:-1;
        for(int i=0;i<4;i++){Px(62+i*5,98+s*i*2-(angry?0:6),6,4,EyeInk);Px(126-i*5,98+s*i*2-(angry?0:6),6,4,EyeInk);}
    }
    /// <summary>Shows a facial expression for a while (the sprite holds its resting frame meanwhile).</summary>
    void SetFace(Face f,double seconds,bool blush,bool sweat,string mouth){
        if(calm && f!=Face.Closed)return;
        faceLayer.Children.Clear();
        face=f;
        if(f==Face.None){faceUntil=-1;return;}
        if(move==Move.Rest||move==Move.Sleep||move==Move.Float){anim.Stop();row=0;col=0;pet.Source=frames[0,0];special=true;looking=false;}
        Cover();
        const double L=74.5,R=118.5,Y=125;
        switch(f){
            case Face.Happy:Chevron(L,Y,true,EyeInk);Chevron(R,Y,true,EyeInk);break;
            case Face.Laugh:Arrow(L,Y,1,EyeInk);Arrow(R,Y,-1,EyeInk);break;
            case Face.Surprised:Ring(L,Y,16,22,EyeInk);Ring(R,Y,16,22,EyeInk);break;
            case Face.Closed:Px(L-9,Y+2,18,4,EyeInk);Px(R-9,Y+2,18,4,EyeInk);break;
            case Face.Love:HeartPx(L,Y,Heart);HeartPx(R,Y,Heart);break;
            case Face.Angry:Px(L-7,Y-4,14,18,EyeInk);Px(R-7,Y-4,14,18,EyeInk);Brows(true);break;
            case Face.Sad:Px(L-7,Y-6,14,22,EyeInk);Px(R-7,Y-6,14,22,EyeInk);Brows(false);Tear(L-3);Tear(R+1);break;
            case Face.Wink:Px(L-7,Y-15,14,30,EyeInk);Chevron(R,Y,true,EyeInk);break;
            case Face.Dizzy:Cross(L,Y,EyeInk);Cross(R,Y,EyeInk);break;
            case Face.Smug:Px(L-9,Y-4,18,4,EyeInk);Px(L-7,Y,14,10,EyeInk);Px(R-9,Y-4,18,4,EyeInk);Px(R-7,Y,14,10,EyeInk);break;
            case Face.Star:StarPx(L,Y,Gold);StarPx(R,Y,Gold);break;
            case Face.Worried:Px(L-7,Y-12,14,26,EyeInk);Px(R-7,Y-12,14,26,EyeInk);Brows(false);break;
            default:ComedyFace(f);break;
        }
        if(mouth!=null)Mouth(mouth);
        if(blush)Blush();
        if(sweat)SweatPx();
        faceUntil=seconds>0?Now+seconds:-1;
    }
    void ClearFace(){
        if(face==Face.None)return;
        faceLayer.Children.Clear();face=Face.None;faceUntil=-1;
        if(special && move==Move.Rest){special=false;}
    }
    void TickFace(){
        if(face==Face.None)return;
        bool resting=row==0&&col==0;
        if(!resting||(faceUntil>0&&Now>=faceUntil)){
            bool wasTimed=resting && move==Move.Rest;
            ClearFace();
            if(wasTimed)Play(0,1);
        }
    }

    // ============================================================ emotes
    Point HeadPoint(){return new Point(petX+PetW/2,petY+HeadSpace);}
    /// <summary>Floating glyphs (♥ ♪ Z ★ ! ? ...) that rise and fade above Cam.</summary>
    void Emote(string glyph,Brush color,double size,int count,double rise,double seconds){
        if(calm||fx==null)return;
        var head=HeadPoint();
        for(int i=0;i<count;i++){
            var t=new TextBlock{Text=glyph,FontFamily=new FontFamily("Segoe UI Symbol"),FontSize=size,FontWeight=FontWeights.Bold,Foreground=color,IsHitTestVisible=false};
            var tr=new TranslateTransform();t.RenderTransform=tr;
            double x=head.X-size/3+(random.NextDouble()-0.5)*PetW*0.9;
            Canvas.SetLeft(t,x);Canvas.SetTop(t,head.Y-size);
            fx.Children.Add(t);
            var begin=TimeSpan.FromSeconds(i*seconds*0.25);
            var up=new DoubleAnimation(0,-rise*(0.7+random.NextDouble()*0.6),TimeSpan.FromSeconds(seconds)){BeginTime=begin,EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}};
            var side=new DoubleAnimation(0,(random.NextDouble()-0.5)*24,TimeSpan.FromSeconds(seconds)){BeginTime=begin};
            var fade=new DoubleAnimation(1,0,TimeSpan.FromSeconds(seconds*0.45)){BeginTime=begin+TimeSpan.FromSeconds(seconds*0.55)};
            t.Opacity=0;
            var show=new DoubleAnimation(0,1,TimeSpan.FromSeconds(0.12)){BeginTime=begin};
            var item=t;
            fade.Completed+=(o,e)=>fx.Children.Remove(item);
            tr.BeginAnimation(TranslateTransform.YProperty,up);
            tr.BeginAnimation(TranslateTransform.XProperty,side);
            t.BeginAnimation(UIElement.OpacityProperty,show);
            var fadeLater=fade;var target=t;
            var starter=new DispatcherTimer{Interval=begin+TimeSpan.FromSeconds(seconds*0.55)};
            starter.Tick+=(o,e)=>{starter.Stop();target.BeginAnimation(UIElement.OpacityProperty,fadeLater);};
            starter.Start();
        }
    }
    void Dust(int dir){
        if(calm||fx==null||wall!=Wall.Floor)return;
        var t=new Ellipse{Width=5,Height=5,Fill=Grey,Opacity=0.8,IsHitTestVisible=false};
        var tr=new TranslateTransform();t.RenderTransform=tr;
        Canvas.SetLeft(t,petX+PetW/2-dir*PetW*0.35);Canvas.SetTop(t,petY+FootOffset()-5);
        fx.Children.Add(t);
        tr.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(0,-dir*14,TimeSpan.FromSeconds(0.45)));
        tr.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,-7,TimeSpan.FromSeconds(0.45)));
        var fade=new DoubleAnimation(0.8,0,TimeSpan.FromSeconds(0.45));
        fade.Completed+=(o,e)=>fx.Children.Remove(t);
        t.BeginAnimation(UIElement.OpacityProperty,fade);
    }

    // ============================================================ bubbles
    public void Say(string text,double seconds,bool reaction){
        if(focus.Quiet)return;
        if(!reaction && (!settings.Talk || Now-lastTalk<15))return;
        if(reaction && !settings.Talk && text.Length>3)return;
        lastTalk=Now;
        bubbleText.Text=text;
        bubble.Visibility=open||wall!=Wall.Floor?Visibility.Collapsed:Visibility.Visible;
        bubbleTimer.Stop();
        if(seconds>0){bubbleTimer.Interval=TimeSpan.FromSeconds(seconds);bubbleTimer.Start();}
        Layout();
    }
    void Cheer(){
        if(focus.Active || open || move!=Move.Rest || wall!=Wall.Floor)return;
        if(settings.Talk){
            lastCheer=cheerOrder.Next(random);
            Say(Cheers[lastCheer],5,true);
        }else{
            Emote("♥",Heart,12,2,24,1.5);
        }
        var expression=CheerFaces[random.Next(CheerFaces.Length)];
        SetFace(expression,2.8,true,false,expression==Face.Laugh?"open":"smile");
        if(!calm)Tilt(random.Next(2)==0?9:-9,0.5);
        boredom=0.1;
        nextCheer=Now+random.Next(240,421);
        nextSketch=Math.Max(nextSketch,Now+35);
        ScheduleRest(5.2,7);
    }
    void HideBubble(){if(bubble!=null && bubble.Visibility!=Visibility.Collapsed){bubble.Visibility=Visibility.Collapsed;Layout();}}

    // ============================================================= layout
    /// <summary>Pet-only window: a fixed box with room above for bubbles, emotes and the balloon.</summary>
    void LayoutSolo(double petTop){
        box.Visibility=tail.Visibility=Visibility.Collapsed;
        if(wall==Wall.Floor){
            bool show=bubble.Visibility==Visibility.Visible;
            double bw=0;
            if(show){bubble.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));bw=bubble.DesiredSize.Width;}
            double w=Math.Max(Solo,Math.Ceiling(bw)+24);
            petX=(w-PetW)/2;petY=Room;
            if(show){
                // Keep speech readable at either edge without moving Cam's feet.
                Rect work=Work();
                double left=Math.Max(work.Left,Math.Min(work.Right-w,petLeft-petX));
                petX=petLeft-left;
                bubbleHost.Width=w;bubbleHost.Height=Room+HeadSpace-2;
                Canvas.SetLeft(bubbleHost,0);Canvas.SetTop(bubbleHost,0);
            }
            SetBounds(petLeft-petX,petTop-Room,w,PetH+Room);
        }else{
            bubble.Visibility=Visibility.Collapsed;
            double pad=PetH-FootOffset();
            double x,y;
            if(wall==Wall.Right){x=wallX-(PetH/2-pad);y=cY;}
            else if(wall==Wall.Left){x=wallX+(PetH/2-pad);y=cY;}
            else{x=cX;y=wallY+(PetH/2-pad);}
            petX=(Solo-PetW)/2;petY=(Solo-PetH)/2;
            SetBounds(x-Solo/2,y-Solo/2,Solo,Solo);
        }
        PlaceProps();
    }
    void PlaceProps(){
        if(balloonArt.Visibility==Visibility.Visible){Canvas.SetLeft(balloonArt,petX+PetW*0.62);Canvas.SetTop(balloonArt,petY+HeadSpace-58);}
        if(chuteArt.Visibility==Visibility.Visible){Canvas.SetLeft(chuteArt,petX+PetW/2-40);Canvas.SetTop(chuteArt,petY+HeadSpace-50);}
    }
    Canvas BalloonArt(){
        var c=new Canvas{IsHitTestVisible=false,Width=30,Height=60};
        var line=new Line{X1=10,Y1=28,X2=4,Y2=58,Stroke=Ink(Dark),StrokeThickness=1.2};
        var b=new Ellipse{Width=22,Height=27,Fill=Heart,Stroke=Ink(Dark),StrokeThickness=1.6};
        var shine=new Ellipse{Width=5,Height=7,Fill=White,Opacity=0.8};
        c.Children.Add(line);c.Children.Add(b);Canvas.SetLeft(b,0);
        c.Children.Add(shine);Canvas.SetLeft(shine,5);Canvas.SetTop(shine,5);
        return c;
    }
    Canvas ChuteArt(){
        var c=new Canvas{IsHitTestVisible=false,Width=80,Height=56};
        var dome=new Path{Data=Geometry.Parse("M 2 26 C 6 2, 74 2, 78 26 Q 66 20 53 26 Q 40 20 27 26 Q 14 20 2 26 Z"),Fill=Ink(Clay),Stroke=Ink(Dark),StrokeThickness=1.8};
        var stripe=new Path{Data=Geometry.Parse("M 27 26 Q 34 6 40 4 Q 46 6 53 26 Q 40 20 27 26 Z"),Fill=Ink(Ivory),Stroke=Ink(Dark),StrokeThickness=1.2};
        c.Children.Add(dome);c.Children.Add(stripe);
        foreach(var p in new[]{new[]{4.0,26,30,52},new[]{76.0,26,50,52},new[]{40.0,24,40,50}})
            c.Children.Add(new Line{X1=p[0],Y1=p[1],X2=p[2],Y2=p[3],Stroke=Ink(Dark),StrokeThickness=1});
        return c;
    }
    void DropProps(){
        balloonArt.Visibility=Visibility.Collapsed;
        if(parachute)CloseParachute();
    }
    void CloseParachute(){
        parachute=false;chuteArt.Visibility=Visibility.Collapsed;
        fxRotate.BeginAnimation(RotateTransform.AngleProperty,null);
        if(wall==Wall.Floor)fxRotate.Angle=0;
    }

    void SetWall(Wall w){
        wall=w;
        fxRotate.BeginAnimation(RotateTransform.AngleProperty,null);
        petRoot.RenderTransformOrigin=w==Wall.Floor?new Point(0.5,1):new Point(0.5,0.5);
        fxRotate.Angle=w==Wall.Right?-90:w==Wall.Left?90:w==Wall.Top?180:0;
        if(w!=Wall.Floor){HideBubble();ClearFace();}
    }
    void ResetWall(){
        if(move==Move.Climb){motion.Stop();move=Move.Rest;}
        if(wall==Wall.Floor)return;
        double cx=Left+petX+PetW/2, cy=Top+petY+PetH/2;
        SetWall(Wall.Floor);
        row=0;col=0;pet.Source=frames[0,0];
        petLeft=cx-PetW/2;footY=cy-PetH/2+FootOffset();
        Layout();
    }
    void LetGo(){
        Wall from=wall;
        ResetWall();
        double away=from==Wall.Right?-1:from==Wall.Left?1:0;
        if(settings.Gravity)StartFall(away*(160+random.NextDouble()*120)*KS,from==Wall.Top?0:-140*KS);
        else{move=Move.Rest;Play(0,1);ScheduleRest(3,6);}
    }

    // ============================================================ climbing
    public void StartClimb(bool right){
        Rect work=Work();
        anim.Stop();rest.Stop();special=false;looking=false;chasing=false;ClearFace();
        move=Move.Climb;climb=ClimbPhase.Up;
        SetWall(right?Wall.Right:Wall.Left);
        wallX=right?work.Right:work.Left;
        cY=work.Bottom-PetW/2-1;
        climbTarget=work.Top+PetW/2+random.NextDouble()*work.Height*0.65;
        climbSpeed=(55+random.NextDouble()*35)*KS;
        row=right?1:2;col=0;pet.Source=frames[row,col];climbFrameAt=Now;
        Layout();
        energy=Math.Max(0.05,energy-0.04);
        StartMotion();
    }
    void ClimbFrames(int rowWanted){
        if(row!=rowWanted){row=rowWanted;col=0;pet.Source=frames[row,col];climbFrameAt=Now;return;}
        if(Now-climbFrameAt>=0.11){climbFrameAt=Now;col=(col+1)%8;pet.Source=frames[row,col];}
    }
    void StandStill(){if(row!=0||col!=0){row=0;col=0;pet.Source=frames[0,0];}}
    public void StepClimb(double dt){
        Rect work=Work();
        double lo=work.Top+PetW/2, hi=work.Bottom-PetW/2-1;
        if(Busy()){StandStill();return;}
        if(climb==ClimbPhase.Up||climb==ClimbPhase.Down){
            double dir=climb==ClimbPhase.Up?-1:1;
            cY+=dir*climbSpeed*dt;
            bool spriteRight=(wall==Wall.Right)==(dir<0);
            ClimbFrames(spriteRight?1:2);
            if(climb==ClimbPhase.Up && cY<=Math.Max(lo,climbTarget)){
                cY=Math.Max(lo,climbTarget);
                if(cY<=lo+0.5 && random.NextDouble()<0.7){ToCeiling(work);}
                else{climb=ClimbPhase.Hang;hangUntil=Now+2+random.NextDouble()*4;StandStill();Emote(Pick("♪","!","♥"),Ink(Dark),12,1,20,1.4);}
            }else if(climb==ClimbPhase.Down && cY>=hi){
                cY=hi;
                bool right=wall==Wall.Right;
                SetWall(Wall.Floor);
                petLeft=right?work.Right-PetW:work.Left;footY=work.Bottom;
                motion.Stop();move=Move.Rest;Layout();Play(0,1);ScheduleRest(2,6);return;
            }
        }else if(climb==ClimbPhase.Hang){
            StandStill();
            if(Now>=hangUntil){
                double r=random.NextDouble();
                if(r<0.3 && cY>lo+1){climb=ClimbPhase.Up;climbTarget=lo;}
                else if(r<0.7){LetGo();Say(Pick("Nhảy nè!","Hù!","Bắt Cam đi!","Wiii~"),2,false);return;}
                else climb=ClimbPhase.Down;
            }
        }else{
            double minX=work.Left+PetW/2+1, maxX=work.Right-PetW/2-1;
            cX+=climbDir*climbSpeed*dt;
            ClimbFrames(climbDir>0?2:1);
            bool arrived=climbDir>0?cX>=climbTarget:cX<=climbTarget;
            if(cX<=minX||cX>=maxX){cX=Math.Max(minX,Math.Min(maxX,cX));arrived=true;}
            if(arrived){
                bool corner=cX<=minX+0.5||cX>=maxX-0.5;
                if(corner && random.NextDouble()<0.5){
                    bool right=cX>=maxX-0.5;
                    SetWall(right?Wall.Right:Wall.Left);wallX=right?work.Right:work.Left;cY=lo;climb=ClimbPhase.Down;
                }else{
                    bool chute=random.NextDouble()<0.35;
                    LetGo();
                    if(chute && move==Move.Fall)OpenParachute();
                    else Say(Pick("Á á á!","Ối rơi!","Wiii~"),2,true);
                    return;
                }
            }
        }
        Layout();
    }
    void ToCeiling(Rect work){
        bool right=wall==Wall.Right;
        SetWall(Wall.Top);wallY=work.Top;
        cX=right?work.Right-PetW/2-1:work.Left+PetW/2+1;
        climbDir=right?-1:1;
        climbTarget=work.Left+PetW/2+random.NextDouble()*(work.Width-PetW);
        climb=ClimbPhase.Ceiling;
    }

    // ============================================================= peeking / hiding
    double PeekOut(){return peekPhase==0?0:peekFull?PetW+4:PetW*0.55;}
    void StartPeek(bool full){
        Rect w=Work();
        bool right=petLeft+PetW/2>w.Left+w.Width/2;
        peekFull=full;peekPhase=1;
        StartRun(right?w.Right-PetW+PeekOut():w.Left-PeekOut(),110*KS);
    }
    bool AfterRun(){
        Rect w=Work();
        if(climbAfter){
            climbAfter=false;
            bool right=petLeft>=w.Right-PetW-1, left=petLeft<=w.Left+1;
            if(right||left){motion.Stop();move=Move.Rest;StartClimb(right);return true;}
        }
        if(peekPhase==1){
            peekPhase=2;motion.Stop();move=Move.Rest;
            bool outLeft=petLeft<w.Left;
            double back=outLeft?w.Left+40+random.NextDouble()*180:w.Right-PetW-40-random.NextDouble()*180;
            if(peekFull){
                RunScript(At(2.5+random.NextDouble()*4,()=>{StartRun(back,150*KS);Say(Pick("Ú òa!","Hù!","Cam đây nè!"),2,true);}));
            }else{
                var f=EyeFrame(outLeft?-300:300,0);
                anim.Stop();special=true;row=f[0];col=f[1];pet.Source=frames[row,col];
                Say(Pick("Ngoài này có gì ta…","Hi hi, trốn nè","Ai đó?"),3,false);
                RunScript(At(3.2,()=>{special=false;StartRun(back,100*KS);}));
            }
            return true;
        }
        if(peekPhase==2)peekPhase=0;
        return false;
    }

    // ============================================================ windows
    bool TryJumpOnWindow(){
        RefreshSurfaces(true);
        var options=new List<Surface>();
        double c=petLeft+PetW/2, reach=240*KS, high=300*KJ;
        foreach(var s in surfaces)
            if(s.Top<footY-30 && s.Top>footY-high && s.Right-s.Left>=PetW+30 && s.Left<c+reach && s.Right>c-reach)options.Add(s);
        if(options.Count==0)return false;
        var t=options[random.Next(options.Count)];
        double m=2+10*K;
        double tx=Math.Max(t.Left+m,Math.Min(t.Right-PetW-m,petLeft+(random.NextDouble()-0.5)*160*KS));
        tx=Math.Max(petLeft-reach,Math.Min(petLeft+reach,tx));
        if(tx+PetW/2<t.Left+m||tx+PetW/2>t.Right-m)tx=Math.Max(t.Left+m,Math.Min(t.Right-m,c))-PetW/2;
        StartJumpTo(tx,t.Top,footY-t.Top+45*KJ);
        return true;
    }

    // ============================================================ effects
    void EndEffect(DependencyObject target,DependencyProperty p){((IAnimatable)target).BeginAnimation(p,null);}
    void Pulse(double sx,double sy,double seconds){
        if(calm)return;
        effectUntil=Now+seconds*2+0.05;
        var ax=new DoubleAnimation(1,sx,TimeSpan.FromSeconds(seconds)){AutoReverse=true};
        var ay=new DoubleAnimation(1,sy,TimeSpan.FromSeconds(seconds)){AutoReverse=true};
        ay.Completed+=(o,e)=>{EndEffect(fxScale,ScaleTransform.ScaleXProperty);EndEffect(fxScale,ScaleTransform.ScaleYProperty);fxScale.ScaleX=1;fxScale.ScaleY=1;};
        fxScale.BeginAnimation(ScaleTransform.ScaleXProperty,ax);
        fxScale.BeginAnimation(ScaleTransform.ScaleYProperty,ay);
    }
    void Tilt(double degrees,double seconds){
        if(calm||wall!=Wall.Floor)return;
        var a=new DoubleAnimation(0,degrees,TimeSpan.FromSeconds(seconds)){AutoReverse=true,EasingFunction=new SineEase()};
        a.Completed+=(o,e)=>{if(wall==Wall.Floor && !rolling){EndEffect(fxRotate,RotateTransform.AngleProperty);fxRotate.Angle=0;}};
        fxRotate.BeginAnimation(RotateTransform.AngleProperty,a);
    }
    void Spin(double seconds,int turns){
        if(calm||wall!=Wall.Floor)return;
        petRoot.RenderTransformOrigin=new Point(0.5,0.55);
        var a=new DoubleAnimation(0,360*turns,TimeSpan.FromSeconds(seconds));
        a.Completed+=(o,e)=>{EndEffect(fxRotate,RotateTransform.AngleProperty);fxRotate.Angle=0;if(wall==Wall.Floor)petRoot.RenderTransformOrigin=new Point(0.5,1);};
        fxRotate.BeginAnimation(RotateTransform.AngleProperty,a);
    }
    void Shiver(double seconds){
        if(calm)return;
        var a=new DoubleAnimationUsingKeyFrames{Duration=TimeSpan.FromSeconds(seconds)};
        int n=(int)(seconds/0.05);
        for(int i=0;i<=n;i++)a.KeyFrames.Add(new LinearDoubleKeyFrame(i==n?0:(i%2==0?2:-2),KeyTime.FromTimeSpan(TimeSpan.FromSeconds(i*0.05))));
        a.Completed+=(o,e)=>{EndEffect(fxShake,TranslateTransform.XProperty);fxShake.X=0;};
        fxShake.BeginAnimation(TranslateTransform.XProperty,a);
    }
    void Breathe(){
        if(calm||wall!=Wall.Floor||Now<effectUntil)return;
        if(move==Move.Rest||move==Move.Sleep||move==Move.Float){
            double rate=move==Move.Sleep?1.2:2.4;
            fxScale.ScaleY=1+(move==Move.Sleep?0.03:0.015)*Math.Sin(Now*rate);
        }else if(Math.Abs(fxScale.ScaleY-1)>0.001)fxScale.ScaleY=1;
    }

    // ============================================================ scripts
    void RunScript(params Beat[] beats){
        script.Clear();
        foreach(var b in beats)script.Enqueue(b);
        beatDue=-1;
        if(!testing)scriptTimer.Start();
    }
    void CancelScript(){script.Clear();scriptTimer.Stop();zoom=false;moonwalk=false;whistle=false;}
    void RunBeats(){
        if(script.Count==0){scriptTimer.Stop();return;}
        var b=script.Peek();
        if(beatDue<0)beatDue=Now+b.Wait;
        if(Now<beatDue)return;
        if(b.UntilRest && move!=Move.Rest)return;
        script.Dequeue();beatDue=-1;
        if(b.Do!=null)b.Do();
        if(script.Count==0)scriptTimer.Stop();
    }
    static Beat At(double wait,Action a){return new Beat{Wait=wait,Do=a};}
    static Beat AfterLanding(double wait,Action a){return new Beat{Wait=wait,Do=a,UntilRest=true};}

    // ============================================================ run styles
    void RunExtras(double dt){
        double now=Now;
        if(rolling && wall==Wall.Floor){
            fxRotate.BeginAnimation(RotateTransform.AngleProperty,null);
            fxRotate.Angle+=runDir*runSpeed*dt/(Math.PI*PetW)*360;
        }
        if(zoom && now-extrasAt>0.09){extrasAt=now;Dust((int)runDir);}
        if(moonwalk && now-extrasAt>0.9){extrasAt=now;Emote("♪",Ink(Dark),11,1,22,1.2);}
        if(whistle && now-extrasAt>1.1){extrasAt=now;Emote(Pick("♪","♫"),Ink(Dark),11,1,22,1.3);}
    }
    /// <summary>Clean up a run style when a run ends. True when something else took over.</summary>
    bool EndRunStyle(){
        if(rolling){
            rolling=false;fxRotate.BeginAnimation(RotateTransform.AngleProperty,null);fxRotate.Angle=0;petRoot.RenderTransformOrigin=new Point(0.5,1);
            ToRestQuiet();SetFace(Face.Dizzy,1.6,false,false,"wobble");Emote("✦",Gold,11,3,22,1.2);return true;
        }
        if(moonwalk){moonwalk=false;ToRestQuiet();SetFace(Face.Smug,2,false,false,"smirk");return true;}
        if(whistle){whistle=false;}
        return false;
    }
    void ResetRunStyle(){
        if(rolling){rolling=false;fxRotate.BeginAnimation(RotateTransform.AngleProperty,null);fxRotate.Angle=0;if(wall==Wall.Floor)petRoot.RenderTransformOrigin=new Point(0.5,1);}
        moonwalk=false;zoom=false;whistle=false;
    }
    void ToRestQuiet(){motion.Stop();move=Move.Rest;Layout();ScheduleRest(3,6);}
    double ChaseX(){
        if(chaseKind==Chase.Ball && ballWin!=null)return bx;
        if(chaseKind==Chase.Food && foodOut)return foodX;
        return curX;
    }
    /// <summary>Called when a chase arrives. True when handled (ball, food).</summary>
    bool OnChaseArrived(){
        var kind=chaseKind;chaseKind=Chase.Cursor;
        if(kind==Chase.Food && foodOut){motion.Stop();move=Move.Rest;Eat();return true;}
        if(kind==Chase.Ball && ballWin!=null){motion.Stop();move=Move.Rest;Layout();ScheduleRest(0.6,1.4);return true;}
        if(kind==Chase.Cursor){SetFace(Face.Star,1.6,true,false,"open");Say(Pick("Bắt được rồi nè!","Hehe ♪","Hụt mất rồi!"),2,true);}
        return false;
    }

    // ============================================================ tricks
    void Dance(){
        Say(Pick("♪ ♫ ♪","♪ La la la ♪","Nhảy với Cam nè ♪"),4,false);
        SetFace(Face.Happy,4.5,true,false,"open");
        Emote("♪",Ink(Dark),12,4,34,2);
        RunScript(
            At(0,()=>{Tilt(-12,0.22);}),
            At(0.45,()=>{Tilt(12,0.22);}),
            At(0.45,()=>{Pulse(1.12,0.86,0.12);Emote("♫",Ink(Dark),12,1,26,1.2);}),
            At(0.35,()=>{Tilt(-12,0.22);}),
            At(0.45,()=>{Tilt(12,0.22);}),
            At(0.45,()=>{ClearFace();Spin(0.5,1);}),
            At(0.6,()=>StartJumpTo(petLeft,footY,34*KJ)),
            AfterLanding(0.2,()=>{PlaySpecial(3,1);}));
    }
    void DoStretch(){
        Say(Pick("Vươn vai nè~","Hừm… dãn gân cốt!"),3,false);
        SetFace(Face.Closed,1.6,false,false,"o");
        effectUntil=Now+1.5;
        var a=new DoubleAnimation(1,1.18,TimeSpan.FromSeconds(0.7)){AutoReverse=true,EasingFunction=new SineEase()};
        a.Completed+=(o,e)=>{EndEffect(fxScale,ScaleTransform.ScaleYProperty);fxScale.ScaleY=1;};
        if(!calm)fxScale.BeginAnimation(ScaleTransform.ScaleYProperty,a);
        RunScript(At(1.6,()=>PlaySpecial(3,1)));
    }
    void Yawn(){
        Say(Pick("Oáp~","Buồn ngủ quá…","Oáaap…"),2.5,false);
        SetFace(Face.Closed,2.2,false,false,"open");Pulse(1.06,1.1,0.55);
    }
    void Sneeze(){
        RunScript(
            At(0,()=>{SetFace(Face.Closed,0.9,false,false,"o");Say("Hắt…",1,true);Pulse(1,1.1,0.35);}),
            At(0.9,()=>{SetFace(Face.Surprised,1.2,false,false,"open");Say("Hắt xì!",1.5,true);Shiver(0.35);Emote("✱",Grey,12,3,18,0.8);StartJumpTo(petLeft,footY,16*KJ);}));
    }
    void CatNap(){EnterSleep();napUntil=Now+20+random.NextDouble()*25;}
    void SeekAttention(){
        Say(Pick("Cam chạy tiếp sức nè!","Để Cam hộ tống em!","Tiếp năng lượng nè ♥"),3,false);
        SetFace(Face.Happy,2.5,true,false,"smile");
        chaseKind=Chase.Cursor;chasing=true;StartRun(curX-PetW/2,150*KS);
        boredom=0.3;
    }
    void Flip(){
        int dir=random.Next(2)==0?-1:1;
        Rect w=Work();
        double to=Math.Max(w.Left,Math.Min(w.Right-PetW,petLeft+dir*36*KS));
        StartJumpTo(to,footY,64*KJ);
        petRoot.RenderTransformOrigin=new Point(0.5,0.55);
        var a=new DoubleAnimation(0,-dir*360,TimeSpan.FromSeconds(jumpDur*0.9)){BeginTime=TimeSpan.FromSeconds(jumpDur*0.05)};
        a.Completed+=(o,e)=>{EndEffect(fxRotate,RotateTransform.AngleProperty);fxRotate.Angle=0;if(wall==Wall.Floor)petRoot.RenderTransformOrigin=new Point(0.5,1);};
        if(!calm)fxRotate.BeginAnimation(RotateTransform.AngleProperty,a);
        if(random.Next(2)==0)Say(Pick("Lộn nè!","Hây!","Xem Cam nè!"),1.8,false);
        RunScript(AfterLanding(0.1,()=>{SetFace(Face.Star,1.4,false,false,"open");Emote("✦",Gold,11,3,22,1.2);}));
    }
    void Roll(){
        Rect w=Work();
        double target=petLeft+(random.Next(2)==0?-1:1)*(120+random.NextDouble()*200)*KS;
        rolling=true;petRoot.RenderTransformOrigin=new Point(0.5,0.55);
        StartRun(target,170*KS);
        anim.Stop();row=0;col=0;pet.Source=frames[0,0];   // a ball rolls with a still face
        Say(Pick("Lăn lăn~","Wiii~"),1.5,false);
    }
    void Moonwalk(){
        Rect w=Work();
        double target=petLeft+(random.Next(2)==0?-1:1)*(100+random.NextDouble()*160)*KS;
        moonwalk=true;StartRun(target,45*KS);
        Play(runDir>0?2:1,int.MaxValue);   // faces the other way while sliding
        Say("Moonwalk ♪",2,false);
    }
    void Zoomies(){
        Rect w=Work();
        zoom=true;
        SetFace(Face.Laugh,0.6,false,false,"open");
        Say(Pick("Chạy nè chạy nè!","Không ai bắt được Cam!","Zoom zoom!"),2,false);
        Action leg=()=>{double t=w.Left+random.NextDouble()*(w.Width-PetW);StartRun(t,300*KS);};
        RunScript(At(0.3,leg),AfterLanding(0.05,leg),AfterLanding(0.05,leg),AfterLanding(0.05,leg),
            AfterLanding(0.1,()=>{zoom=false;SetFace(Face.Worried,2.2,false,true,"open");Say("Hộc hộc…",2,true);energy=Math.Max(0.05,energy-0.12);}));
    }
    void PushUps(){
        Say("Tập thể dục nè!",1.5,false);
        var beats=new List<Beat>();
        for(int i=1;i<=5;i++){int n=i;beats.Add(At(i==1?0.6:0.65,()=>{Pulse(1.1,0.78,0.22);Say(n.ToString(CultureInfo.InvariantCulture),0.6,true);}));}
        beats.Add(At(0.8,()=>{SetFace(Face.Happy,2,false,true,"open");Say(Pick("Khỏe ghê!","Đổ mồ hôi luôn!"),2,true);}));
        RunScript(beats.ToArray());
    }
    void Meditate(){
        floatKind=FloatKind.Meditate;floatT0=Now;floatUntil=Now+6+random.NextDouble()*3;floatBase=footY;floatX0=petLeft;
        move=Move.Float;anim.Stop();rest.Stop();
        SetFace(Face.Closed,0,false,false,"flat");
        Say("Ommm…",3,false);
        StartMotion();
    }
    void BalloonRide(){
        floatKind=FloatKind.Balloon;floatT0=Now;floatUntil=Now+4+random.NextDouble()*2.5;floatBase=footY;floatX0=petLeft;
        move=Move.Float;anim.Stop();rest.Stop();
        balloonArt.Visibility=Visibility.Visible;
        SetFace(Face.Happy,0,true,false,"open");
        Say(Pick("Bay nè!","Cao quá đi!","Wiii~ bóng bay!"),2.5,false);
        Layout();StartMotion();
    }
    public void StepFloat(double dt){
        double t=Now-floatT0;
        if(Busy() && floatKind==FloatKind.Meditate){EndFloat(false);return;}
        if(floatKind==FloatKind.Balloon){
            Rect w=Work();
            footY-=36*KS*dt;
            petLeft=floatX0+Math.Sin(t*1.6)*10*KS;
            if(!calm){fxRotate.BeginAnimation(RotateTransform.AngleProperty,null);fxRotate.Angle=Math.Sin(t*1.6)*6;}
            Layout();
            if(Now>=floatUntil||footY-PetH-60<w.Top){
                balloonArt.Visibility=Visibility.Collapsed;fxRotate.Angle=0;
                Emote("✦",Heart,13,4,16,0.6);Say("Bụp!",1.2,true);
                ClearFace();
                bool chute=random.NextDouble()<0.4;
                StartFall(0,0);
                if(chute)OpenParachute();else SetFaceLater(Face.Surprised);
            }
        }else{
            footY=floatBase-(10+Math.Sin(t*2)*4)*KJ;
            if(Now-zAt>1.6){zAt=Now;Emote("~",Ink(Dark),12,1,18,1.4);}
            Layout();
            if(Now>=floatUntil)EndFloat(true);
        }
    }
    void SetFaceLater(Face f){/* faces only show on the resting frame; a fall shows the sprite's own pose */}
    void EndFloat(bool gentle){
        motion.Stop();
        if(floatKind==FloatKind.Meditate){
            footY=floatBase;move=Move.Rest;ClearFace();Layout();
            if(gentle){Say(Pick("Tâm tịnh rồi~","Thư giãn ghê"),2,false);PlaySpecial(3,1);}
            ScheduleRest(3,6);
        }else{
            balloonArt.Visibility=Visibility.Collapsed;move=Move.Rest;StartFall(0,0);
        }
    }
    void OpenParachute(){
        parachute=true;chuteArt.Visibility=Visibility.Visible;Layout();
        Say(Pick("Mở dù!","Nhảy dù nè~","Hạ cánh an toàn!"),2.2,true);
        if(!calm){
            var a=new DoubleAnimation(-7,7,TimeSpan.FromSeconds(0.9)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase()};
            petRoot.RenderTransformOrigin=new Point(0.5,0.2);
            fxRotate.BeginAnimation(RotateTransform.AngleProperty,a);
        }
    }
    void Skydive(){
        Rect w=Work();
        footY=w.Top+PetH+4;petLeft=Math.Max(w.Left,Math.Min(w.Right-PetW,petLeft+(random.NextDouble()-0.5)*300));
        Layout();StartFall((random.NextDouble()-0.5)*200*KS,0);OpenParachute();
    }
    void Bubbles(){
        SetFace(Face.Happy,3.2,false,false,"o");
        Emote("○",Blue,12,6,46,2.6);
        if(random.Next(2)==0)Say("Bong bóng xà phòng~",2.5,false);
    }
    void Whistle(){
        Rect w=Work();
        whistle=true;StartRun(w.Left+random.NextDouble()*(w.Width-PetW),60*KS);
    }
    void IdleFace(){
        if(random.Next(2)==0){
            Pose(Sketches[random.Next(Sketches.Length)].Last,2.3);
            return;
        }
        switch(random.Next(6)){
            case 0:SetFace(Face.Wink,1.4,false,false,"smile");Emote("✦",Gold,10,1,16,1);break;
            case 1:SetFace(Face.Smug,2,false,false,"smirk");break;
            case 2:SetFace(Face.Happy,2,true,false,"smile");Emote("♥",Heart,11,1,20,1.4);break;
            case 3:SetFace(Face.Surprised,1.2,false,false,"o");Emote("?",Ink(Dark),13,1,16,1.2);Tilt(12,0.4);break;
            case 4:SetFace(Face.Star,1.6,true,false,"open");break;
            default:SetFace(Face.Closed,1.8,true,false,"smile");Emote("♪",Ink(Dark),11,2,24,1.6);break;
        }
    }

    // ============================================================ toys
    public void StartBall(){
        Rect w=Work();
        if(ballWin!=null)CloseBall();
        ballR=Math.Round(6+8*K);
        var g=new Grid{Width=ballR*2+2,Height=ballR*2+2};
        g.Children.Add(new Ellipse{Fill=Blue,Stroke=Ink(Dark),StrokeThickness=1.6});
        g.Children.Add(new Ellipse{Width=ballR*0.9,Height=ballR*0.55,Fill=White,Opacity=0.75,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(ballR*0.35,ballR*0.3,0,0)});
        ballWin=new PropWindow(g,ballR*2+2,ballR*2+2);
        bx=Math.Max(w.Left+ballR,Math.Min(w.Right-ballR,petLeft+PetW/2+(random.Next(2)==0?-1:1)*120*KS));
        by=w.Top+40;bvx=(random.NextDouble()-0.5)*200;bvy=0;
        ballUntil=Now+22+random.NextDouble()*12;
        PlaceBall();
        if(!testing){ballWin.Show();toyTimer.Start();}
        Say(Pick("A, quả bóng!","Chơi bóng hông?","Sút nè!"),2.2,true);
        SetFace(Face.Star,1.2,false,false,"open");
    }
    void PlaceBall(){if(ballWin!=null){ballWin.Left=bx-ballR-1;ballWin.Top=by-ballR-1;}}
    void CloseBall(){if(ballWin!=null){try{ballWin.Close();}catch(Exception){}ballWin=null;}}
    public void StepBall(double dt){
        if(ballWin==null)return;
        Rect w=Work();
        bvy+=1900*dt;bx+=bvx*dt;by+=bvy*dt;
        double floor=w.Bottom-ballR;
        if(by>floor){by=floor;if(Math.Abs(bvy)>120)bvy=-bvy*0.55;else bvy=0;bvx*=0.88;}
        if(by>=floor-0.5)bvx*=Math.Pow(0.35,dt);
        if(bx<w.Left+ballR){bx=w.Left+ballR;bvx=Math.Abs(bvx)*0.7;}
        if(bx>w.Right-ballR){bx=w.Right-ballR;bvx=-Math.Abs(bvx)*0.7;}
        if(by<w.Top+ballR){by=w.Top+ballR;bvy=Math.Abs(bvy)*0.5;}
        PlaceBall();
        // Cam kicks the ball when it is at its feet
        double c=petLeft+PetW/2;
        bool near=Math.Abs(c-bx)<PetW/2+ballR && Math.Abs(footY-(by+ballR))<PetH*0.6;
        if(near && Now-kickAt>0.6 && wall==Wall.Floor && (move==Move.Rest||move==Move.Run) && !open){
            kickAt=Now;
            double dir=bx>=c?1:-1;
            bvx=dir*(320+random.NextDouble()*420)*KS;bvy=-(260+random.NextDouble()*420);
            Pulse(1.1,0.9,0.1);
            if(random.Next(3)==0)Say(Pick("Sút!","Vô!!","Hây!"),1.2,true);
            if(move==Move.Rest){SetFace(Face.Laugh,0.8,false,false,"open");}
        }
    }
    void BallTurn(){
        // during ball play Cam keeps chasing the ball
        if(ballWin==null)return;
        if(Now>=ballUntil){
            var p=new Point(bx,by);CloseBall();
            Say(Pick("Hết giờ chơi rồi~","Bóng đi đâu mất rồi?"),2,true);
            return;
        }
        if(move==Move.Rest && !Busy() && Math.Abs(petLeft+PetW/2-bx)>PetW/2+ballR-2){
            chaseKind=Chase.Ball;chasing=true;StartRun(bx-PetW/2,(150+random.NextDouble()*60)*KS);
        }
    }
    public void StartFood(){
        Rect w=Work();
        if(foodWin!=null){try{foodWin.Close();}catch(Exception){}foodWin=null;}
        double r=Math.Round(5+7*K);
        var g=new Grid{Width=r*2+2,Height=r*2+2};
        g.Children.Add(new Ellipse{Fill=Frozen("#C9874A"),Stroke=Ink(Dark),StrokeThickness=1.5});
        foreach(var d in new[]{new[]{0.55,0.6},new[]{1.2,0.55},new[]{0.9,1.2},new[]{1.4,1.15}}){
            var chip=new Ellipse{Width=r*0.32,Height=r*0.32,Fill=Ink(Dark),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(r*d[0],r*d[1],0,0)};
            g.Children.Add(chip);
        }
        foodWin=new PropWindow(g,r*2+2,r*2+2);
        double away=(random.Next(2)==0?-1:1)*(160+random.NextDouble()*260)*KS;
        foodX=Math.Max(w.Left+r+4,Math.Min(w.Right-r-4,petLeft+PetW/2+away));foodY=w.Bottom-r;
        foodWin.Left=foodX-r-1;foodWin.Top=foodY-r-1;
        foodOut=true;
        if(!testing)foodWin.Show();
        SetFace(Face.Love,1.4,true,false,"open");
        Say(Pick("Ơ, bánh quy!","Có đồ ăn kìa!","Măm măm~"),2,true);
        RunScript(At(1.2,()=>{chaseKind=Chase.Food;chasing=true;StartRun(foodX-PetW/2,150*KS);}));
    }
    void Eat(){
        Layout();
        SetFace(Face.Happy,0,true,false,"open");
        Say(Pick("Măm măm…","Ngon quá!","Bánh ngon ghê!"),2.5,true);
        RunScript(
            At(0.1,()=>{Pulse(1.08,0.9,0.15);Emote("•",Frozen("#C9874A"),9,3,14,0.6);}),
            At(0.5,()=>{Pulse(1.08,0.9,0.15);Emote("•",Frozen("#C9874A"),9,3,14,0.6);if(foodWin!=null)foodWin.Opacity=0.5;}),
            At(0.5,()=>{Pulse(1.08,0.9,0.15);if(foodWin!=null){try{foodWin.Close();}catch(Exception){}foodWin=null;}foodOut=false;}),
            At(0.5,()=>{ClearFace();SetFace(Face.Love,1.8,true,false,"smile");Emote("♥",Heart,12,3,28,1.6);energy=Math.Min(1,energy+0.3);happiness=Math.Min(1,happiness+0.12);ScheduleRest(3,6);}));
    }
    void StepToys(){
        if(closed){toyTimer.Stop();return;}
        StepBall(0.033);
        BallTurn();
        if(ballWin==null && !foodOut)toyTimer.Stop();
    }
    void CloseToys(){toyTimer.Stop();CloseBall();if(foodWin!=null){try{foodWin.Close();}catch(Exception){}foodWin=null;}foodOut=false;}

    // ============================================================ choosing
    bool ChooseActivity(Rect work){
        double now=Now;
        int hour=DateTime.Now.Hour;
        bool late=hour>=23||hour<5, morning=hour>=6&&hour<10, workday=hour>=8&&hour<17, evening=hour>=18&&hour<23;
        bool sulking=now<sulkUntil;
        bool cursorNear=now-lastCurMove<4 && curY>work.Top && curY<work.Bottom;
        if(ballWin!=null){BallTurn();if(move==Move.Rest)ScheduleRest(0.8,1.6);return true;}
        var names=new List<string>();var weights=new List<double>();
        Action<string,double> add=(n,w)=>{if(w>0){names.Add(n);weights.Add(w);}};
        double e=energy, fun=happiness;
        add("walk",24*(0.5+e));
        add("hop",7*e);
        add("flip",6*e*fun);
        add("roll",5*e);
        add("zoomies",e>0.55?5*fun:0);
        add("moonwalk",3*fun);
        if(settings.Chase && cursorNear && !sulking){double dx=Math.Abs(curX-(petLeft+PetW/2));if(dx>100&&dx<900)add("chase",11*e);}
        if(settings.Climb && e>0.35)add("climb",11*e*(evening?1.4:1));
        if(settings.Windows && e>0.3)add("window",9*e);
        add("peek",4);add("hide",3);
        if(fun>0.45)add("dance",(evening?8:4)*fun);
        add("stretch",morning?8:1.5);
        add("yawn",e<0.35||late?10:1);
        add("sneeze",1.2);
        add("type",workday?10:4);
        add("look",5);
        add("face",9);
        add("bubbles",3);
        add("whistle",4);
        add("pushups",morning||evening?4:1.5);
        add("meditate",late||e<0.4?4:1.5);
        add("balloon",4*e);
        add("skydive",settings.Gravity?2.5*e:0);
        add("ball",6*e*fun);
        add("snack",e<0.5?7:2.5);
        if(settings.Talk)add("talk",6);
        if(boredom>0.6 && cursorNear && !sulking)add("attention",12*boredom);
        if(e<0.25)add("nap",14);
        double total=0;foreach(var w in weights)total+=w;
        double r=random.NextDouble()*total;string pick="walk";
        for(int i=0;i<names.Count;i++){r-=weights[i];if(r<=0){pick=names[i];break;}}
        switch(pick){
            case "hop":StartJump(random.Next(2)==0?-1:1,false);return true;
            case "flip":Flip();return true;
            case "roll":Roll();return true;
            case "zoomies":Zoomies();return true;
            case "moonwalk":Moonwalk();return true;
            case "chase":chaseKind=Chase.Cursor;chasing=true;StartRun(curX-PetW/2,170*KS);return true;
            case "climb":climbAfter=true;StartRun(petLeft+PetW/2>work.Left+work.Width/2?work.Right:work.Left-PetW,120*KS);return true;
            case "window":return TryJumpOnWindow();
            case "peek":StartPeek(false);return true;
            case "hide":StartPeek(true);return true;
            case "dance":Dance();ScheduleRest(6,9);return true;
            case "stretch":DoStretch();ScheduleRest(4,7);return true;
            case "yawn":Yawn();ScheduleRest(4,7);return true;
            case "sneeze":Sneeze();ScheduleRest(4,7);return true;
            case "type":Play(7,random.Next(4,9));if(random.Next(3)==0)Say(Pick("Cam gõ phụ nè ⌨","Code chạy chưa ta?","Bug ơi đi đâu rồi…"),3,false);ScheduleRest(7,12);return true;
            case "look":Play(9,1);special=true;if(random.Next(3)==0){Emote("?",Ink(Dark),13,1,16,1.2);Tilt(12,0.4);}ScheduleRest(4,8);return true;
            case "face":IdleFace();ScheduleRest(3,6);return true;
            case "bubbles":Bubbles();ScheduleRest(4,7);return true;
            case "whistle":Whistle();return true;
            case "pushups":PushUps();ScheduleRest(6,9);return true;
            case "meditate":Meditate();return true;
            case "balloon":BalloonRide();return true;
            case "skydive":Skydive();return true;
            case "ball":StartBall();ScheduleRest(1.5,2.5);return true;
            case "snack":StartFood();ScheduleRest(8,12);return true;
            case "talk":Say(Chatter(hour),3.5,false);PlaySpecial(3,1);ScheduleRest(4,8);return true;
            case "attention":SeekAttention();return true;
            case "nap":CatNap();return true;
        }
        if(random.Next(4)==0){whistle=true;}
        return false;
    }
    // ============================================================ reactions
    void OnLanded(double impact){
        double now=Now;
        Pulse(1.16,0.82,0.11);
        if(impact>1500){
            throwsAt.Add(now);throwsAt.RemoveAll(t=>now-t>30);
            happiness=Math.Max(0,happiness-0.12);
            Play(0,1);SetFace(Face.Dizzy,2.2,false,false,"wobble");Emote("★",Gold,11,4,20,1.4);
            if(throwsAt.Count>=3){sulkUntil=now+60;RunScript(At(2.3,()=>{SetFace(Face.Angry,3,false,false,"flat");Say("Hứ! Giận rồi đó.",3.5,true);Emote("☁",Grey,16,1,10,3);}));}
            else Say(Pick("Ui da!","Choáng quá…","@_@","Nhẹ tay thôi mà!"),2.5,true);
        }else if(impact>450){
            PlaySpecial(5,1);
            if(random.Next(4)==0)Say(Pick("Hạ cánh!","Bịch!"),1.5,true);
        }else{Play(0,1);if(impact==0 && random.Next(2)==0){RunScript(At(0.3,()=>{SetFace(Face.Happy,1.5,false,false,"smile");}));}}
        ScheduleRest(2.5,6);
    }
    void OnTickled(){
        happiness=Math.Min(1,happiness+0.15);boredom=0;
        SetFace(Face.Laugh,2,true,false,"open");Emote("♥",Heart,12,3,26,1.5);
        Say(Pick("Hihi nhột quá!","Đừng mà~ ♥","Hehe ♥"),2,true);Shiver(0.3);
    }
    void OnStartled(){SetFace(Face.Surprised,1.2,false,true,"o");Emote("!",Heart,15,1,14,1);Say(Pick("Á!","Hết hồn!"),1.5,true);Shiver(0.25);}
    void OnPetHover(){boredom*=0.3;}

    void SenseLife(double now,double idle){
        Breathe();
        TickFace();
        double dt=0.1;
        bool active=idle<30;
        if(move==Move.Sleep)energy=Math.Min(1,energy+dt/1200);
        else energy=Math.Max(0.05,energy-dt/9000*(move==Move.Run||move==Move.Climb?3:1));
        int hour=DateTime.Now.Hour;
        if((hour>=23||hour<5) && energy>0.5)energy-=dt/600;
        if(active && !hovering && !open)boredom=Math.Min(1,boredom+dt/700);
        happiness+=(0.62-happiness)*dt/1800;

        if(move==Move.Sleep){
            if(now-zAt>1.5){zAt=now;Emote("Z",Ink(Dark),9+random.Next(5),1,26,2);}
            if(napUntil>0 && now>=napUntil){napUntil=-1;WakeUp();}
        }

        if(idlePrev>90 && idle<1 && move!=Move.Sleep && !open){
            Say(Pick("A, em về rồi!","Nhớ em ghê~","Em đi đâu lâu vậy?"),3,true);
            if(move==Move.Rest){SetFace(Face.Love,2.4,true,false,"open");Emote("♥",Heart,12,3,28,1.6);}
        }
        idlePrev=idle;

        string today=DateTime.Now.ToString("yyyyMMdd",CultureInfo.InvariantCulture);
        if(hour>=6 && hour<11 && idle<5 && morningDay!=today && move==Move.Rest){morningDay=today;Say("Chào buổi sáng! ☀",3,true);SetFace(Face.Happy,2.5,true,false,"open");}

        // the clock strikes
        if(DateTime.Now.Minute==0 && hour!=lastHourSaid && move==Move.Rest && idle<60){lastHourSaid=hour;Say(hour+" giờ rồi nè!",3,true);PlaySpecial(3,1);}

        bool available=move==Move.Rest && wall==Wall.Floor && !focus.Active && !open && !menuOpen &&
            !pressing && memoryWindow==null && !calm && !foodOut && ballWin==null && script.Count==0;
        if(hovering && available){
            if(hoverSince<0){hoverSince=now;hoverSaid=false;}
            if(!hoverSaid && now-hoverSince>=2 && bubble.Visibility!=Visibility.Visible){
                hoverSaid=true;
                Cheer();
            }
        }else hoverSince=-1;

        if(available && !hovering && active && now-lastTalk>=15 && face==Face.None &&
            !special && bubble.Visibility!=Visibility.Visible){
            if(now>=nextSketch && settings.Roam){
                StartSketch();
                return;
            }
            if(now>=nextCheer){
                Cheer();
                return;
            }
        }
        // Leave a scripted punchline or trick time to finish.
        if(script.Count>0 || face!=Face.None)return;

        // poke the pointer when it rests near Cam
        double dx=curX-(petLeft+PetW/2), dy=curY-(footY-PetH/2);
        if(!calm && move==Move.Rest && wall==Wall.Floor && !open && !hovering && now-lastCurMove>1.5 && now-lastCurMove<8 &&
           Math.Abs(dx)<90*KS+30 && dy<0 && dy>-200*KJ && now-pokeAt>25 && now>=sulkUntil && random.NextDouble()<0.02){
            pokeAt=now;
            Say(Pick("Chọc!","Bắt nè!","Hihi"),1.5,true);
            Rect w=Work();
            StartJumpTo(Math.Max(w.Left,Math.Min(w.Right-PetW,curX-PetW/2)),footY,Math.Min(140*KJ,-dy+10));
        }
        if(available && !hovering && boredom>0.95 && active && random.NextDouble()<0.01){
            boredom=0.7;
            SetFace(Face.Wink,2,true,false,"smile");
            Emote("♥",Heart,11,2,22,1.5);
        }
    }
}
}
