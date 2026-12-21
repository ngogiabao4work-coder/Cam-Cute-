using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using System.Windows.Threading;

namespace CamWidget {
public sealed partial class Cam {
    internal static void Pump(Func<bool> ready) {
        var clock = Stopwatch.StartNew();
        while (!ready()) {
            if (clock.ElapsedMilliseconds > 8000) throw new TimeoutException();
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,
                new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            Thread.Sleep(1);
        }
    }
}

internal static class WatchChecks {
    static int[] Patch(int changed,int value=0xffffff){
        var pixels=new int[1000];
        for(int i=0;i<changed;i++)pixels[i]=value;
        return pixels;
    }
    static WatchSample Frame(object value){
        if(value is int)return new WatchSample{Pixels=Patch((int)value)};
        if(value is string)return new WatchSample{Text=(string)value};
        if(value is int[])return new WatchSample{Pixels=(int[])value};
        return new WatchSample{Error="Unknown"};
    }
    static void Sequence(TextWriter log,string id,WatchRule rule,int due,params object[] values){
        var detector=new WatchDetector(rule);
        int count=0;
        int first=-1;
        for(int i=0;i<values.Length+10;i++){
            var sample=Frame(values[Math.Min(i,values.Length-1)]);
            sample.At=i*2;
            if(detector.Accept(sample)){
                if(count++==0)first=i*2;
            }
        }
        bool ok=first==due && count==(due<0?0:1);
        log.WriteLine("{0} {1} expected={2} first={3} alerts={4}",ok?"PASS":"FAIL",id,due,first,count);
        if(!ok)throw new InvalidDataException(id);
    }
    static void Require(TextWriter log,bool ok,string name){
        log.WriteLine((ok?"PASS ":"FAIL ")+name);
        if(!ok)throw new InvalidDataException(name);
    }
    public static void Run(string directory){
        using(var log=new StreamWriter(Path.Combine(directory,"watch-checks.txt"),false,Encoding.UTF8)){
            var image=new WatchRule{Kind=WatchKind.Image};
            var quiet=new WatchRule();
            var text=new WatchRule{Kind=WatchKind.Text,Phrase="Đã xong"};
            var color=new WatchRule{Kind=WatchKind.Color,Color=0xffffff};
            var number=new WatchRule{Kind=WatchKind.Number};
            Sequence(log,"A01",image,10,0,0,200,0,200,200);
            Sequence(log,"A02",image,14,0,0,2,15,30,49,50,51);
            Sequence(log,"A03 noise",image,-1,0,0,Patch(1000,0x171717),0,0);
            Sequence(log,"Y01",quiet,-1,Enumerable.Repeat<object>(0,61).ToArray());
            Sequence(log,"Y02",quiet,48,Enumerable.Range(0,26).Select(i=>(object)(i<2?0:i<9?100:300)).ToArray());
            Sequence(log,"Y03",quiet,-1,Enumerable.Range(0,44).Select(i=>i==17?null:(object)(i<2?0:100)).ToArray());
            var gap=new WatchDetector(quiet);
            bool any=false;
            foreach(int t in Enumerable.Range(0,17).Select(i=>2*i).Concat(Enumerable.Range(0,30).Select(i=>332+2*i))){
                var frame=Frame(t<4?0:120);frame.At=t;any|=gap.Accept(frame);
            }
            Require(log,!any,"Y04 300s gap, monotonic clock");
            Sequence(log,"Y05 flash",quiet,-1,Enumerable.Range(0,32).Select(i=>(object)(i==2?100:0)).ToArray());
            Sequence(log,"Y06 drift during silence",new WatchRule{Silence=6},14,0,0,100,106,112,112,112,112);
            Sequence(log,"T01",text,10,"Đã xong","Đã xong","Chờ","Chờ","Đã xong".Normalize(NormalizationForm.FormD),"ĐÃ XONG");
            text.Reverse=true;text.Anchor="Trạng thái";text.Phrase="Đang chạy";text.Whole=false;
            const string active="Trạng thái Đang chạy";
            Sequence(log,"T02",text,-1,active,active,null,"","Chờ");
            Sequence(log,"T03",text,6,active,active,"Trạng thái Chờ","Trạng thái Chờ");
            text=new WatchRule{Kind=WatchKind.Text,Phrase="Done"};
            Sequence(log,"T04",text,6,"Undone","Not done","Done","Done");
            Sequence(log,"M01",color,10,100,120,610,450,650,700);
            Sequence(log,"M02",color,-1,900,950);
            Sequence(log,"S01",number,6,"98%","99,5 %","100%","100%");
            number.Reverse=true;number.Threshold=20;
            Sequence(log,"S02",number,6,"31%","23%","19%","18%");
            number.Reverse=false;number.Threshold=100;
            Sequence(log,"S03",number,-1,"100%",null,"2/5 · 80%","50 MB","101%","1O0%","1.000%","100%");
            Sequence(log,"S05 loss resets crossing",number,-1,"90%","92%","100%",null,"100%","100%");
            Sequence(log,"S06 explicit decimal",new WatchRule{Kind=WatchKind.Number,Separator=",",Unit="MB",Threshold=1.501m},6,"1,498 MB","1,500 MB","1,501 MB","1,502 MB");
            decimal n;
            Require(log,number.ParseNumber("99.5%",out n) && n==99.5m && !number.ParseNumber("99",out n),"S04 decimal, missing unit");
            Require(log,WatchPicker.Normalize(new Point(-50,-20),new Point(-450,-180))==new Rectangle(-450,-180,400,160),"P03 negative reverse selection");
            using(var green=new Bitmap(400,160)){
                using(var surface=Graphics.FromImage(green))surface.Clear(Color.FromArgb(34,197,94));
                Require(log,WatchDetector.Coverage(WatchPixels.Grid(green),0x22c55e)==100,"M03 solid color at edges");
            }
            int alerts=0,calls=0;
            using(var entered=new ManualResetEventSlim())
            using(var gate=new ManualResetEventSlim())
            using(var session=new WatchSession(s=>alerts++,null,(r,token)=>{
                calls++;
                entered.Set();gate.Wait(2000);
                var sample=Frame(500);sample.At=calls*2;
                return sample;
            })){
                session.Start(null,image);session.Tick();
                if(!entered.Wait(1500))throw new TimeoutException();
                session.Tick();session.Stop();session.Start(null,image);
                gate.Set();Cam.Pump(()=>!session.Busy);
                Require(log,calls==1 && session.LastGood==null && alerts==0,"P01 delayed worker and no overlap");
                session.Pause("manual");session.Tick();
                Require(log,calls==1 && session.Phase==WatchPhase.Paused,"P02 paused ignores ticks");
                var ms=new List<double>();
                for(int i=0;i<100;i++){
                    session.Start(null,image);session.Tick();
                    var watch=Stopwatch.StartNew();
                    session.Stop();
                    ms.Add(watch.Elapsed.TotalMilliseconds);
                    Cam.Pump(()=>!session.Busy);
                }
                ms.Sort();
                Require(log,alerts==0 && ms[94]<200 && session.Rule==null && session.Source==null,
                    "P04 stop x100 p95="+ms[94].ToString("F3")+"ms, no stale alert");
            }
            Sequence(log,"P06 rearm",image,-1,400,400,400,400);
        }
    }
}
}
