using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;

namespace CamWidget {
public sealed partial class Cam {
    // Pixel details share the sprite's 192 x 208 coordinates and scale with Cam.
    void ComedyFace(Face expression){
        const double left=75,right=119;
        switch(expression){
            case Face.Shades:
                Px(47,109,100,6,EyeInk);
                foreach(double x in new[]{left,right}){
                    Px(x-19,114,38,18,EyeInk);
                    Px(x-14,132,28,6,EyeInk);
                    Px(x-12,116,6,6,White);
                    Px(x-6,122,6,6,White);
                }
                break;
            case Face.Professor:
                Px(93,119,8,5,EyeInk);
                foreach(double x in new[]{left,right}){
                    Ring(x,123,38,32,EyeInk);
                    Px(x-4,116,9,16,EyeInk);
                    Px(x+8,113,5,5,White);
                }
                break;
            case Face.Cat:
                Chevron(left,124,true,EyeInk);Chevron(right,124,true,EyeInk);
                foreach(double x in new[]{42.0,131.0}){
                    Px(x,134,20,4,EyeInk);Px(x,143,17,4,EyeInk);
                }
                Px(92,136,10,5,EyeInk);
                Px(95,141,4,7,EyeInk);
                Px(84,147,11,4,EyeInk);Px(99,147,11,4,EyeInk);
                Px(80,142,5,6,EyeInk);Px(109,142,5,6,EyeInk);
                break;
            case Face.Tongue:
                Arrow(left,124,1,EyeInk);
                Px(112,109,14,28,EyeInk);
                Px(81,145,32,6,EyeInk);
                Px(93,151,14,10,Heart);Px(96,161,8,4,Heart);
                Px(96,152,3,7,Pink);
                break;
            case Face.Detective:
                Px(67,114,14,21,EyeInk);
                Ring(right,123,38,36,EyeInk);Px(115,115,9,16,EyeInk);
                Px(130,139,6,6,Gold);Px(136,145,6,9,Gold);
                Px(78,146,16,7,EyeInk);Px(100,146,16,7,EyeInk);
                Px(72,141,7,9,EyeInk);Px(115,141,7,9,EyeInk);
                break;
            case Face.SideEye:
                foreach(double x in new[]{left,right}){
                    Px(x-14,116,29,20,White);
                    Px(x-14,111,29,6,EyeInk);
                    Px(x+3,116,12,20,EyeInk);
                }
                Px(111,99,21,5,EyeInk);
                break;
            case Face.Sparkle:
                foreach(double x in new[]{left,right}){
                    Px(x-13,109,26,30,EyeInk);
                    Px(x-10,112,10,11,White);
                    Px(x+3,128,7,7,Gold);
                }
                break;
            case Face.Swirl:
                foreach(double x in new[]{left,right}){
                    Px(x-14,109,29,5,EyeInk);Px(x+10,113,5,24,EyeInk);
                    Px(x-14,133,24,5,EyeInk);Px(x-14,118,5,18,EyeInk);
                    Px(x-9,118,14,5,EyeInk);Px(x,123,5,6,EyeInk);
                }
                break;
            case Face.Bot:
                Px(54,109,86,28,EyeInk);
                Px(66,116,15,13,Blue);Px(113,116,15,13,Blue);
                for(int x=81;x<114;x+=9)Px(x,146,5,10,EyeInk);
                break;
            case Face.Puff:
                Brows(true);
                Px(67,121,16,7,EyeInk);Px(111,121,16,7,EyeInk);
                Px(50,133,24,15,Pink);Px(120,133,24,15,Pink);
                Px(90,141,14,5,EyeInk);Px(93,146,8,4,EyeInk);
                break;
        }
    }

    sealed class Sketch {
        public readonly string Setup,Reply;
        public readonly Face First,Last;
        public Sketch(string setup,Face first,string reply,Face last){
            Setup=setup;First=first;Reply=reply;Last=last;
        }
    }
    static readonly Sketch[] Sketches={
        new Sketch("Em thấy kính Cam đâu hông?",Face.Swirl,"À. Trên mặt Cam.",Face.Professor),
        new Sketch("Cam học được tiếng mèo rồi!",Face.Sparkle,"Meo… cho Cam miếng cá.",Face.Cat),
        new Sketch("Cam vừa bắt được một con bug!",Face.Detective,"Nó xin ở lại làm tính năng.",Face.Shades),
        new Sketch("Ai ăn vụng bánh của em ta?",Face.SideEye,"Cam chỉ giữ hộ trong má…",Face.Puff),
        new Sketch("Cam có chiêu tàng hình nè.",Face.Shades,"Cam nhắm mắt là hết thấy em!",Face.Closed),
        new Sketch("Đang tải sự nghiêm túc…",Face.Bot,"Lỗi. Cam chỉ biết lè lưỡi.",Face.Tongue),
        new Sketch("Cam có sáu múi đó nha!",Face.Smug,"Tại Cam là trái cam mà.",Face.Laugh),
        new Sketch("Em đoán Cam cao bao nhiêu?",Face.Professor,"Đủ cao để chạm con trỏ!",Face.Star),
        new Sketch("Cam đang tập làm mặt lạnh.",Face.Shades,"Em nhìn cái là tan liền ♥",Face.Love),
        new Sketch("Hôm nay Cam quyết tâm ăn ít.",Face.Puff,"Ít nhất là hai cái bánh.",Face.Tongue),
        new Sketch("Cam tìm ra phím tắt để vui!",Face.Detective,"Chạm nhẹ vô đầu Cam nè.",Face.Wink),
        new Sketch("Cam thử xoay chuyển tình thế.",Face.Professor,"Giờ tình thế đứng yên. Cam quay.",Face.Swirl),
        new Sketch("Suỵt! Cam đang rình chuột.",Face.Cat,"Ủa… em cầm nó hả?",Face.SideEye),
        new Sketch("Em ơi, Cam bị đứng máy.",Face.Bot,"À, tại Cam quên ngồi.",Face.Laugh),
        new Sketch("Một, hai, ba… chụp hình!",Face.Sparkle,"Khoan, Cam chớp mắt rồi!",Face.Closed),
        new Sketch("Cam có một bí mật rất lớn.",Face.SideEye,"Cam là fan cứng của em ♥",Face.Sparkle),
        new Sketch("Mời em xem màn ảo thuật!",Face.Shades,"Úm ba la… Cam mọc ria!",Face.Detective),
        new Sketch("Cam vừa họp với cái bụng.",Face.Professor,"Hai bên nhất trí ăn chè.",Face.Puff),
        new Sketch("Cam xin ứng tuyển làm trợ lý.",Face.Bot,"Lương một cái xoa đầu mỗi ngày.",Face.Cat),
        new Sketch("Đố em ai đang cười trước?",Face.Puff,"Thôi, Cam thua rồi!",Face.Laugh)
    };
    readonly Rotation sketchOrder=new Rotation(Sketches.Length);
    double nextSketch=45;

    void Pose(Face expression,double duration){
        string mouth=null;
        switch(expression){
            case Face.Shades:case Face.SideEye:mouth="smirk";break;
            case Face.Swirl:mouth="wobble";break;
            case Face.Laugh:case Face.Star:mouth="open";break;
            case Face.Sparkle:case Face.Love:case Face.Closed:case Face.Wink:
            case Face.Professor:case Face.Smug:mouth="smile";break;
        }
        bool blush=expression==Face.Love || expression==Face.Sparkle ||
            expression==Face.Tongue || expression==Face.Wink || expression==Face.Laugh;
        SetFace(expression,duration,blush,false,mouth);
        switch(expression){
            case Face.Swirl:case Face.Laugh:Shiver(0.45);break;
            case Face.Puff:Pulse(1.19,0.9,0.38);break;
            case Face.Closed:Pulse(1.1,0.78,0.35);break;
            case Face.Bot:Tilt(-12,0.22);break;
            case Face.Star:case Face.Sparkle:case Face.Love:Pulse(1.12,1.12,0.3);break;
            default:Tilt(random.Next(2)==0?14:-14,0.42);break;
        }
    }
    void StartSketch(){
        if(calm || focus.Active || move!=Move.Rest || wall!=Wall.Floor || memoryWindow!=null)return;
        if(open)SetOpen(false);
        var sketch=Sketches[sketchOrder.Next(random)];
        nextSketch=Now+random.Next(180,361);
        nextCheer=Math.Max(nextCheer,Now+60);
        boredom=0.1;
        if(settings.Talk)Say(sketch.Setup,2.7,true);
        Pose(sketch.First,2.9);
        RunScript(At(2.45,()=>{
            if(closed || calm || focus.Active || Busy() || move!=Move.Rest || wall!=Wall.Floor)return;
            if(settings.Talk)Say(sketch.Reply,3.8,true);
            else Emote("♪",Gold,12,2,20,1.4);
            Pose(sketch.Last,3.4);
        }));
        ScheduleRest(7,9);
    }

    void CheckComedy(string dir,DateTime fake){
        var order=new Rotation(Cheers.Length);
        var unique=new HashSet<string>();
        int last=-1;
        for(int i=0;i<Cheers.Length;i++){
            last=order.Next(random);
            unique.Add(Cheers[last]);
        }
        Assert(unique.Count==Cheers.Length && order.Next(random)!=last,"Xáo lại sau khi dùng hết câu cổ vũ");
        unique.Clear();
        var replies=new HashSet<string>();
        foreach(var sketch in Sketches)replies.Add(sketch.Reply);
        bool complete=true;
        for(int i=0;i<Sketches.Length;i++){
            StartSketch();
            unique.Add(bubbleText.Text);
            if(face==Face.Shades && bubbleText.Text=="Cam đang tập làm mặt lạnh.")
                SaveView(Path.Combine(dir,"preview-comedy.png"));
            beatDue=0;RunBeats();
            complete &= script.Count==0 && replies.Remove(bubbleText.Text) && faceLayer.Children.Count>2;
            if(face==Face.Cat && bubbleText.Text=="Lương một cái xoa đầu mỗi ngày.")
                SaveView(Path.Combine(dir,"preview-cat.png"));
        }
        Assert(complete && replies.Count==0 && unique.Count==Sketches.Length,"Tất cả tiểu phẩm đủ hai câu và có biểu cảm");
        HideBubble();ClearFace();Play(0,1);
        lastTalk=Now-20;nextSketch=Now-1;
        SenseLife(Now,120);
        Assert(script.Count==0,"Đợi người dùng quay lại");
        SenseLife(Now,10);
        Assert(script.Count==1 && nextSketch>Now+175,"Tự diễn đúng lúc và có khoảng nghỉ");
        Interrupt();
        Assert(script.Count==0,"Ngắt tiểu phẩm khi người dùng tương tác");
        HideBubble();ClearFace();settings.Talk=false;
        StartSketch();beatDue=0;RunBeats();
        Assert(face!=Face.None && bubble.Visibility==Visibility.Collapsed,"Tắt lời thoại vẫn diễn bằng nét mặt");
        settings.Talk=true;ClearFace();
        focus.Start(25,fake);StartSketch();
        Assert(script.Count==0 && face==Face.None,"Tiểu phẩm nhường phiên tập trung");
        focus.Stop();Play(0,1);
    }
}
}
