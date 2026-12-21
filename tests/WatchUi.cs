using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Text;

namespace CamWidget {
internal static class WatchUi {
    internal static readonly string canary="Cam"+Guid.NewGuid().ToString("N").Substring(0,6);
    internal static IntPtr target;
    static Process child;
    static StreamWriter commands;
    public static void Show(string s){
        commands.WriteLine(s);
        commands.Flush();
        var line=child.StandardOutput.ReadLine();
        if(line==null || !line.StartsWith("ok "))throw new InvalidOperationException();
        if(long.Parse(line.Split(' ')[1])!=target.ToInt64())throw new InvalidOperationException();
        Thread.Sleep(110);
        WatchSource.DwmFlush();
    }
    public static void Check(bool ok,string name){
        Console.WriteLine((ok?"PASS ":"FAIL ")+name);
        if(!ok)throw new Exception(name);
    }
    [STAThread]static int Main(){
        Console.OutputEncoding=new UTF8Encoding(false);
        Store.DataDir=Path.Combine(Path.GetTempPath(),"CamWatchUI-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Store.DataDir);
        Environment.SetEnvironmentVariable("CODEX_HOME",Store.DataDir);
        Usage.Override=delegate{throw new FileNotFoundException();};
        Desk.Override=()=>new System.Collections.Generic.List<Surface>();
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var dir=AppDomain.CurrentDomain.BaseDirectory;
        try{
            int left;
            using(new PixelScope()){
                System.Drawing.Point pointer;
                if(!WatchSource.GetPhysicalCursorPos(out pointer))throw new InvalidOperationException();
                int width=System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width;
                left=pointer.X<width/2?width*2/3-200:width/3-200;
            }
            child=Process.Start(new ProcessStartInfo(Path.Combine(dir,"WatchTarget.exe"),left.ToString()){
                CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true});
            target=new IntPtr(long.Parse(child.StandardOutput.ReadLine()));
            commands=new StreamWriter(child.StandardInput.BaseStream,new UTF8Encoding(false));
            Show("Loading");
            var prefs=new CamSettings{SizePct=35};
            prefs.Memory.Asked=true;
            prefs.Memory.Enabled=false;
            prefs.SaveChecked();
            prefs=CamSettings.Load();
            Check(prefs.WatchKey=="" && !prefs.Memory.Enabled,"old config default off");
            prefs.WatchKey="J";
            prefs.Save();
            prefs=CamSettings.Load();
            Check(prefs.WatchKey=="J" && prefs.SizePct==35 && !prefs.Memory.Enabled,"setting preserves size and recording off");
            prefs.WatchKey="";
            prefs.Save();
            Check(CamSettings.Load().WatchKey=="","clear binding");
            WatchSource source=null;
            for(int i=0;i<8;i++){
                Show("restore");
                try{
                    source=new WatchSource(new Rectangle(left,100,400,160),()=>prefs);
                    if(source.Matches(target))break;
                }catch(InvalidOperationException){}
                Thread.Sleep(300);
            }
            if(source==null)throw new Exception("target blocked");
            Check(source.Check()=="","source valid");
            Check(source.Matches(target),"G1 synthetic hwnd");
            string error;
            using(var b=source.Capture(CancellationToken.None,out error)){
                if(b==null)throw new Exception(error);
                Check(b.GetPixel(200,0).R==255 && b.GetPixel(200,0).B==0 && b.GetPixel(200,159).B==255 &&
                     b.GetPixel(0,80).G==255 && b.GetPixel(399,80).R==0,"G1 four edges");
            }
            var inner=new WatchSource(new Rectangle(left+8,108,384,144),()=>prefs);
            Check(inner.Matches(target),"inner source");
            foreach(var s in new[]{"Loading","Done","Đang chạy","Chờ","98%","100%","31%","18%"}){
                Show(s);
                using(var b=inner.Capture(CancellationToken.None,out error)){
                    if(b==null)throw new Exception(error);
                    var answer=WatchPixels.Read(b,CancellationToken.None);
                    Check(WatchRule.Normalize(answer)==WatchRule.Normalize(s),"OCR fixture");
                }
            }
            var cover=new Window{Width=70,Height=70,Left=source.Area.Right-25,Top=source.Area.Bottom-25,
                WindowStyle=WindowStyle.None,Topmost=true,ShowInTaskbar=false};
            cover.Show();WatchSource.DwmFlush();
            Check(source.Check()!="","P03 corner overlay");
            cover.Left=left>500?left-120:source.Area.Right+120;WatchSource.DwmFlush();
            Check(source.Check()=="","P03 different focused window beside");
            cover.Close();
            prefs.Memory.Exclude="WatchTarget";
            Check(source.Check()!="","exclusion");
            prefs.Memory.Exclude="";
            Show("move");Check(source.Check()!="","move");
            Show("min");Check(source.Check()!="","minimized");
            Show("restore");
            Check(source.Check()=="","restore");
            var pet=new Cam();
            try{pet.RunMenuChecks(inner);}finally{pet.Close();}
            var reopened=new Cam();
            try{reopened.VerifyWatchOff();}finally{reopened.Close();}
            var files=Directory.EnumerateFiles(Store.DataDir,"*",SearchOption.AllDirectories).ToList();
            bool found=files.Any(f=>Encoding.UTF8.GetString(File.ReadAllBytes(f)).Contains(canary) ||
                Encoding.Unicode.GetString(File.ReadAllBytes(f)).Contains(canary));
            Check(!found && !MemoryStore.Exists && !files.Any(f=>f.EndsWith(".png")),"profile sentinel absent, no timeline or images");
            return 0;
        }catch(Exception ex){Console.WriteLine(ex.GetType().Name+" "+ex.Message+" "+ex.StackTrace);return 1;}
        finally{
            if(child!=null){
                child.StandardInput.Close();
                if(!child.WaitForExit(1500))child.Kill();
                child.Dispose();
            }
            app.Shutdown();
            Directory.Delete(Store.DataDir,true);
        }
    }
}
}
namespace CamWidget {
internal sealed partial class WatchPicker {
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr handle,out NativeRect box);
    struct NativeRect { public int left,top,right,bottom; }
    internal bool CoversDesktop(){
        using(new PixelScope()){
            NativeRect actual;
            return GetWindowRect(new System.Windows.Interop.WindowInteropHelper(this).Handle,out actual)
                && Rectangle.FromLTRB(actual.left,actual.top,actual.right,actual.bottom)==desktop;
        }
    }
}
internal sealed partial class WatchDialog {
    internal bool Matches(IntPtr hwnd){return source.Matches(hwnd);}
    internal void TryPreview(){
        mode.SelectedIndex=2;
        phrase.Text=WatchUi.canary;
        read.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Cam.Pump(()=>IsVisible && WatchSession.Processor.CurrentCount==1);
        WatchUi.Check(preview.Source!=null,"preview on request");
    }
    internal void Choose(WatchKind kind,bool reverse,string phraseToMatch){
        mode.SelectedIndex=(int)kind;
        period.SelectedIndex=0;
        seconds.Text="2";
        phrase.Text=phraseToMatch;
        textMode.SelectedIndex=direction.SelectedIndex=reverse?1:0;
        number.Text=reverse?"20":"100";
        WatchUi.Check(start.IsEnabled,"valid configuration "+kind);
        start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
}
public sealed partial class Cam {
    internal void VerifyWatchOff(){
        WatchUi.Check(watcher.Phase==WatchPhase.Off && watcher.Rule==null && !settings.Memory.Enabled,"P06 reopened off, recording off");
    }
    void InvokeWatch(string action){
        BuildMenu();
        var sub=ContextMenu.Items.OfType<MenuItem>().Single(x=>x.Header.ToString()=="Canh màn hình");
        var item=sub.Items.OfType<MenuItem>().Single(x=>x.Header.ToString()==action);
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }
    sealed class ObstructedFixture : Exception {}
    void Until(int count){
        Pump(()=>watcher.Phase!=WatchPhase.Running || (watcher.Samples>=count && !watcher.Busy));
        if(watcher.Phase!=WatchPhase.Paused)return;
        if(watcher.Status.Contains("Đưa con trỏ") || watcher.Status.Contains("Vùng bị che"))throw new ObstructedFixture();
        throw new Exception(watcher.Status);
    }
    internal void RunMenuChecks(WatchSource source){
        settings.Gravity=settings.Roam=settings.Chase=settings.Climb=false;
        settings.Talk=true;
        Show();
        if(memoryWindow!=null)memoryWindow.Close();
        WatchUi.Show("Loading");
        WatchUi.Check(source.Check()=="","visible beside pet");
        foreach(var pair in new[]{"Image","Quiet","Color","Text","Disappear","Number","Down"}){
            for(int attempt=0;;attempt++){
                try{
                    CheckCondition(source,pair);
                    break;
                }catch(ObstructedFixture){
                    StopWatch();
                    if(attempt>=3)throw;
                    Console.WriteLine("Retry after obstructed fixture "+pair);
                    Pump(()=>{
                        System.Drawing.Point cursor;
                        return WatchSource.GetPhysicalCursorPos(out cursor) && !source.Area.Contains(cursor) && source.Check()=="";
                    });
                }
            }
        }
        CheckWatchLifecycle(source);
    }
    void CheckCondition(WatchSource source,string pair){
        bool reverse=pair=="Disappear" || pair=="Down";
        var kind=pair=="Disappear"?WatchKind.Text:pair=="Down"?WatchKind.Number:(WatchKind)Enum.Parse(typeof(WatchKind),pair);
        string first=kind==WatchKind.Number?(reverse?"31%":"98%"):pair=="Disappear"?"Đang chạy":"Loading";
        string next=kind==WatchKind.Number?(reverse?"18%":"100%"):kind==WatchKind.Text?(reverse?"Chờ":"Done"):kind==WatchKind.Color?"green":"dark";
        WatchUi.Show(first);
        InvokeWatch("Chọn vùng…");
        Pump(()=>picker!=null && picker.IsVisible);
        Pump(()=>picker.IsLoaded && picker.ActualWidth>0);
        WatchUi.Check(picker.CoversDesktop(),"physical overlay bounds");
        picker.Finish(source.Area);
        Pump(()=>watchDialog!=null && watchDialog.IsVisible);
        WatchUi.Check(picker==null && watchDialog.Matches(WatchUi.target),"selector closed and bound");
        if(pair=="Image"){
            WatchUi.Show(WatchUi.canary);
            watchDialog.TryPreview();
            WatchUi.Show(first);
        }
        watchDialog.Choose(kind,reverse,reverse?"Đang chạy":"Done");
        WatchUi.Check(watcher.Source.Matches(WatchUi.target),"target verified "+pair);
        Until(3);
        WatchUi.Check(watcher.Phase==WatchPhase.Running && watcher.LastGood.HasValue,"quiet control "+pair);
        WatchUi.Show(next);
        Until(4);
        double changed=watcher.SampleTime;
        WatchUi.Check(watcher.Phase==WatchPhase.Running,"no early alert "+pair);
        Until(5);
        if(kind==WatchKind.Quiet){
            Until(6);
            var elapsed=watcher.SampleTime-changed;
            Console.WriteLine("quiet at sample 6 = "+elapsed.ToString("F6")+"s");
            if(elapsed<2){
                WatchUi.Check(watcher.Phase==WatchPhase.Running,"wait full two seconds");
                Until(7);
            }
            WatchUi.Check(watcher.SampleTime-changed>=2,"quiet duration");
        }
        if(watcher.Phase!=WatchPhase.Reported)Console.WriteLine(watcher.Status);
        WatchUi.Check(watcher.Phase==WatchPhase.Reported,"positive "+pair+" sample="+watcher.Samples);
        Pump(()=>bubbleText.Text==watcher.Status && bubble.Visibility==Visibility.Visible);
        int reported=watcher.Samples;
        for(int i=0;i<10;i++)watcher.Tick();
        WatchUi.Check(watcher.Samples==reported && !watcher.Busy && pendingWatch==null,"no repeated capture or notification "+pair);
        if(pair=="Down"){
            InvokeWatch("Canh lại");
            Pump(()=>watchDialog!=null && watchDialog.IsVisible);
            watchDialog.Choose(kind,reverse,"Done");
            Until(3);
            WatchUi.Check(watcher.Phase==WatchPhase.Running,"rearm still matched");
            InvokeWatch("Tạm dừng");
            InvokeWatch("Chọn lại…");
            Pump(()=>picker!=null && picker.IsVisible);
            var original=picker;
            SelectWatch(false);
            WatchUi.Check(original==picker,"P02 single selector");
            picker.Close();
            WatchUi.Check(picker==null && watcher.Phase==WatchPhase.Paused,"P02 cancel while paused");
            InvokeWatch("Dừng");
        }else InvokeWatch("Đóng");
        HideBubble();
        WatchUi.Check(watcher.Phase==WatchPhase.Off,"off "+pair);
    }
    void CheckWatchLifecycle(WatchSource source){
        foreach(int minutes in new[]{15,25,50}){
            BuildMenu();
            var timer=ContextMenu.Items.OfType<MenuItem>().Single(i=>i.Header.ToString()=="Hẹn giờ tập trung");
            var item=timer.Items.OfType<MenuItem>().Single(i=>i.Header.ToString().StartsWith(minutes+" phút"));
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            NotifyWatch("Watch test");
            WatchUi.Check(focus.Quiet && pendingWatch==null && focus.Minutes==minutes,"P05 quiet during "+minutes);
            var deadline=focus.Deadline;
            WatchUi.Check(focus.Advance(deadline) && focus.Time(deadline)=="05:00","P05 five minute break");
            focus.Stop();SyncFocus();
        }
        Say("Pomodoro",4,true);
        NotifyWatch("Watch test");
        WatchUi.Check(bubbleText.Text=="Pomodoro" && pendingWatch!=null,"P05 queue behind timer");
        settings.Talk=false;
        DeliverWatch();settings.Talk=true;
        WatchUi.Check(pendingWatch==null && bubbleText.Text=="Pomodoro","P05 mute and no replay");
        HideBubble();
        WatchUi.Show("Loading");
        var ready=new ManualResetEventSlim();
        WatchPixels.ObserveHelper=child=>ready.Set();
        watcher.Start(source,new WatchRule{Kind=WatchKind.Text,Phrase="Done"});
        Pump(()=>ready.IsSet);
        var watch=Stopwatch.StartNew();
        InvokeWatch("Dừng");
        double ms=watch.Elapsed.TotalMilliseconds;
        Pump(()=>!watcher.Busy);
        WatchPixels.ObserveHelper=null;
        ready.Dispose();
        WatchUi.Check(ms<200 && watcher.Phase==WatchPhase.Off && pendingWatch==null,"P04 real OCR cancelled in "+ms.ToString("F2")+"ms");
        watcher.Start(source,new WatchRule());
        LoseWatch("Test lock",false);
        Pump(()=>watcher.Phase==WatchPhase.Paused);
        WatchUi.Check(!watcher.Busy && watcher.LastGood==null,"lock callback pauses");
        InvokeWatch("Tiếp tục");
        WatchUi.Check(watcher.Phase==WatchPhase.Running && watcher.Samples==0,"fresh baseline on resume");
        InvokeWatch("Riêng tư · khóa canh màn hình");
        WatchUi.Check(watcher.Rule==null && watcher.Source==null && privateWatch,"private clears active session");
    }
}
}
