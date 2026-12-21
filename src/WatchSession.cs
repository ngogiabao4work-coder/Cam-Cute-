using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.Drawing;

namespace CamWidget {
internal enum WatchPhase { Off, Running, Paused, Reported }
internal sealed class WatchSession : IDisposable {
    readonly DispatcherTimer pulse=new DispatcherTimer();
    readonly Action<string> notify;
    readonly Func<double> clock;
    readonly Func<WatchRule,CancellationToken,WatchSample> test;
    CancellationTokenSource work;
    WatchDetector detector;
    public WatchRule Rule {get;private set;}
    public WatchSource Source {get;private set;}
    public WatchPhase Phase {get;private set;}
    public int Generation {get;private set;}
    public bool Busy {get;private set;}
    public int Skipped {get;private set;}
    public string Status {get;private set;}
    public DateTime? LastGood {get;private set;}
    public static readonly SemaphoreSlim Processor=new SemaphoreSlim(1,1);
    int sequence;
    internal double SampleTime {get;private set;}
    internal int Samples {get{return sequence;}}
    public WatchSession(Action<string> notify,Func<double> clock=null,Func<WatchRule,CancellationToken,WatchSample> test=null){
        this.notify=notify;
        this.test=test;
        var elapsed=Stopwatch.StartNew();
        this.clock=clock??(()=>elapsed.Elapsed.TotalSeconds);
        pulse.Tick+=(o,e)=>Tick();
        Stop();
    }
    void Invalidate(){
        Generation++;
        pulse.Stop();
        if(work!=null){work.Cancel();work.Dispose();work=null;}
        detector=null;
    }
    public void Stop(){
        Invalidate();
        Phase=WatchPhase.Off;
        Source=null;Rule=null;LastGood=null;
        sequence=Skipped=0;
        SampleTime=0;
        Status="Đang tắt";
    }
    public void Pause(string reason){
        if(Phase!=WatchPhase.Running)return;
        Invalidate();
        Phase=WatchPhase.Paused;
        Status="Tạm dừng · "+reason;
    }
    public void Start(WatchSource source,WatchRule rule){
        Stop();
        Source=source;Rule=rule.Copy();
        detector=new WatchDetector(Rule);
        Phase=WatchPhase.Running;
        work=new CancellationTokenSource();
        Status=detector.Status;
        pulse.Interval=TimeSpan.FromMilliseconds(420);
        if(test==null)pulse.Start();
    }
    WatchSample Capture(WatchSource source,WatchRule rule,CancellationToken token){
        string error;
        using(var image=source.Capture(token,out error)){
            if(image==null)return new WatchSample{Lost=true,Error=error};
            double at=clock();
            var sample=WatchPixels.Measure(image,rule,token);
            sample.At=at;
            token.ThrowIfCancellationRequested();
            error=source.Check();
            if(error!=""){sample.Error=error;sample.Lost=true;}
            return sample;
        }
    }
    internal async void Tick(){
        if(Phase!=WatchPhase.Running)return;
        pulse.Interval=TimeSpan.FromSeconds(Rule.Period);
        if(Busy || !Processor.Wait(0)){Skipped++;return;}
        Busy=true;
        int generation=Generation;
        var token=work.Token;
        var source=Source;
        var rule=Rule;
        var id=++sequence;
        try{
            var sample=await Task.Run(()=>test!=null?test(rule,token):Capture(source,rule,token),token);
            if(token.IsCancellationRequested || generation!=Generation || Phase!=WatchPhase.Running)return;
            if(source!=null && !sample.Lost){
                string reason=source.Check();
                if(reason!=""){Pause(reason);return;}
            }
            SampleTime=sample.At;
            sample.Generation=generation;
            sample.Sequence=id;
            if(sample.Lost){Pause(sample.Error);return;}
            bool hit=detector.Accept(sample);
            if(detector.Valid)LastGood=DateTime.Now;
            Status=detector.Status;
            if(!hit)return;
            // All transitions and dispatch run on this window's Dispatcher.
            pulse.Stop();
            detector=null;
            Phase=WatchPhase.Reported;
            work.Dispose();work=null;
            if(generation==Generation)notify(rule.Message);
        }catch(OperationCanceledException){}
        catch(Exception){if(generation==Generation)Pause("Kiểm tra cửa sổ và quyền truy cập.");}
        finally{Busy=false;Processor.Release();}
    }
    public void Dispose(){Stop();}
}
}
