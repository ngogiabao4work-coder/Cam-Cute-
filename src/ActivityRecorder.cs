using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace CamWidget {
internal class MemoryOptions {
    public bool Asked, Enabled, Paused, Titles;
    public int Days=30,Idle=5;
    public string Allow="",Exclude="";
    public bool Recording {get{return Enabled && !Paused;}}
    public MemoryOptions Copy(){return (MemoryOptions)MemberwiseClone();}
    public static MemoryOptions Load(Map map){
        var o=new MemoryOptions();
        var m=Store.Val(map,"memory") as Map;
        if(m==null)return o;
        o.Asked=true;
        o.Enabled=true.Equals(Store.Val(m,"enabled"));
        o.Paused=true.Equals(Store.Val(m,"paused"));
        o.Titles=true.Equals(Store.Val(m,"titles"));
        o.Allow=Store.Val(m,"allow") as string??"";
        o.Exclude=Store.Val(m,"exclude") as string??"";
        int n;
        if(int.TryParse(Convert.ToString(Store.Val(m,"days")),out n) && (n==7||n==30||n==90))o.Days=n;
        if(int.TryParse(Convert.ToString(Store.Val(m,"idle")),out n) && n>=1 && n<=120)o.Idle=n;
        return o;
    }
    public void Write(Map map){
        if(Asked)map["memory"]=new Map{{"enabled",Enabled},{"paused",Paused},{"titles",Titles},
            {"allow",Allow},{"exclude",Exclude},{"days",Days},{"idle",Idle}};
    }
    public static string Key(string name){
        string s=name.Trim().ToLowerInvariant();
        return s.EndsWith(".exe")?s.Substring(0,s.Length-4):s;
    }
    public bool Listed(string list,string process,string app){
        return list.Split(',', ';','\n').Any(x=>Key(x)==process || Key(x)==Key(app));
    }
    public DateTime Cutoff {get{return Clock.UtcNow.ToLocalTime().Date.AddDays(1-Days).ToUniversalTime();}}
}
internal sealed class Sample {
    public string App="",Title="";
    public double Idle;
    public static readonly Dictionary<string,string> Names=new Dictionary<string,string>{
        {"winword","Word"},{"excel","Excel"},{"powerpnt","PowerPoint"},{"code","VS Code"},{"msedge","Edge"},
        {"chrome","Chrome"},{"firefox","Firefox"},{"acrord32","Adobe Reader"},{"explorer","File Explorer"},
        {"notepad","Notepad"},{"devenv","Visual Studio"},{"msedgewebview2","WebView2"},{"brave","Brave"}
    };
    // Positive list prevents even unknown browsers from becoming title sources.
    public const string Editors="winword,excel,powerpnt,code,notepad,notepad++,devenv,acrord32,acrobat,soffice.bin,wordpad,mspaint";
    static readonly string[] blocked={"keepass","1password","bitwarden","lastpass","dashlane","enpass","nordpass","protonpass",
        "roboform","keeper","password","authenticator","logonui","credentialui","credentials","lockapp","winlogon","consent",
        "accountshost","accountscontrol","securityhealth","cam-usage","camwidget","shellexperiencehost","startmenuexperiencehost","textinputhost","keyguard","passbolt","buttercup","psafe","safeincloud","authui"};
    public static Sample Filter(string process,MemoryOptions options,double idle,Func<string> title){
        if(string.IsNullOrWhiteSpace(process) || idle<0 || !options.Recording)return null;
        string key=MemoryOptions.Key(process),app;
        if(blocked.Any(key.Contains))return null;
        if(!Names.TryGetValue(key,out app))app=process;
        if(options.Listed(options.Exclude,key,app))return null;
        var result=new Sample{App=app,Idle=idle};
        if(options.Titles && idle<60*options.Idle && Editors.Split(',').Contains(key) && options.Listed(options.Allow,key,app)){
            string value=(title()??"").Trim();
            string norm=MemoryQuery.Fold(value);
            if(new[]{"sign in","sign-in","login","log in","dang nhap","password","mat khau","xac thuc","credential","verify your identity"}.Any(norm.Contains))return null;
            result.Title=value;
        }
        return result;
    }
}
static partial class Desk {
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder sb,int max);
    [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr h,int n,StringBuilder data,int size,out int needed);
    internal static bool NormalDesktop(){
        var desktop=OpenInputDesktop(0,false,1);
        if(desktop==IntPtr.Zero)return false;
        try{
            int need;var name=new StringBuilder(128);
            return GetUserObjectInformation(desktop,2,name,name.Capacity*2,out need) && string.Equals(name.ToString(),"Default",StringComparison.OrdinalIgnoreCase);
        }finally{CloseDesktop(desktop);}
    }
    static readonly uint processId=(uint)Process.GetCurrentProcess().Id;
    internal static IntPtr ExternalWindow(){
        var h=GetForegroundWindow();uint pid;
        return h!=IntPtr.Zero && GetWindowThreadProcessId(h,out pid)!=0 && pid!=processId?h:IntPtr.Zero;
    }
    internal static Sample Foreground(MemoryOptions options){
        try{
            if(!NormalDesktop())return null;
            double idle;uint pid;
            var h=ExternalWindow();
            if(h==IntPtr.Zero || GetWindowThreadProcessId(h,out pid)==0 || !TryIdle(out idle))return null;
            var cls=new StringBuilder(128);
            if(GetClassName(h,cls,128)==0 || Array.IndexOf(SkipClasses,cls.ToString())>=0 || cls.ToString()=="#32770")return null;
            using(var p=Process.GetProcessById((int)pid)){
                var sample=Sample.Filter(p.ProcessName,options,idle,delegate{
                    var title=new StringBuilder(513);
                    if(h==GetForegroundWindow())GetWindowText(h,title,title.Capacity);
                    return title.ToString();
                });
                uint current;
                return h==GetForegroundWindow() && GetWindowThreadProcessId(h,out current)!=0 && current==pid?sample:null;
            }
        }catch(Exception){return null;}
    }
}

// All intervals are half-open. The last observed point is the safe end on gaps.
internal sealed class Timeline {
    public Activity Current;
    public DateTime Last=DateTime.MinValue;
    public string Block=Guid.NewGuid().ToString("N"), Session="",Phase="";
    public readonly List<Activity> Pending=new List<Activity>();
    public void Finish(DateTime at,bool boundary){
        if(Current!=null){
            if(at>=Last && at-Last<=TimeSpan.FromSeconds(6))Current.End=at;
            if(Current.End>Current.Start)Pending.Add(Current);
            Current=null;
        }
        if(at>Last)Last=at;
        if(boundary)Block=Guid.NewGuid().ToString("N");
    }
    public void Accept(DateTime at,Sample sample,int idleMinutes){
        if(at<Last){Finish(Last,true);return;}
        if(Current!=null && (at-Last).TotalSeconds>6)Finish(Last,true);
        if(sample==null){Finish(at,false);return;}
        bool away=sample.Idle>=idleMinutes*60;
        string app=away?"":sample.App,title=away?"":sample.Title;
        DateTime split=at;
        if(Current!=null && Current.Away!=away){
            double elapsed=away?sample.Idle-idleMinutes*60:sample.Idle;
            split=at.AddSeconds(-Math.Min(elapsed,(at-Last).TotalSeconds));
        }
        if(Current!=null && (Current.App!=app || Current.Title!=title || Current.Away!=away || Current.Phase!=Phase || Current.Session!=Session))Finish(split,false);
        if(Current==null)Current=new Activity{App=app,Title=title,Away=away,Start=split,Session=Session,Phase=Phase,Block=Block};
        Current.End=Last=at;
    }
}

internal sealed class ActivityRecorder : IDisposable {
    readonly CamSettings settings;
    readonly FocusClock focus;
    readonly System.Windows.Threading.DispatcherTimer timer=new System.Windows.Threading.DispatcherTimer();
    readonly BlockingCollection<Action> queue=new BlockingCollection<Action>();
    readonly Thread worker;
    readonly Timeline line=new Timeline();
    readonly List<MemoryEvent> events=new List<MemoryEvent>();
    readonly Func<MemoryOptions,Sample> capture;
    public volatile string Error="";
    public Action StatusChanged;
    volatile bool suspended,locked,closed;
    int sampling,version;
    DateTime checkpoint,pruned;
    bool initialized,subscribed;
    volatile bool reconcile;
    string timerId="",lastPhase="";
    int minutes;
    public MemoryOptions Options {get{return settings.Memory;}}
    public bool Recording {get{return Options.Recording && Error=="" && !suspended && !locked && !closed;}}
    public ActivityRecorder(CamSettings prefs,FocusClock clock,Func<MemoryOptions,Sample> source){
        settings=prefs;focus=clock;capture=source;
        worker=new Thread(delegate(){foreach(var action in queue.GetConsumingEnumerable())action();});
        worker.IsBackground=true;worker.Name="Cam.Memory";worker.Start();
        timer.Interval=TimeSpan.FromSeconds(2);
        timer.Tick+=(o,e)=>Pulse();
    }
    public void Start(){
        SystemEvents.SessionSwitch+=Session;
        SystemEvents.PowerModeChanged+=Power;
        subscribed=true;
        if(Options.Recording || MemoryStore.Exists)Run("khởi tạo",()=>{Prepare();return true;});
        if(Options.Recording){timer.Start();FocusChanged();Pulse();}
    }
    void Session(object sender,SessionSwitchEventArgs e){
        if(e.Reason==SessionSwitchReason.SessionLock || e.Reason==SessionSwitchReason.RemoteDisconnect || e.Reason==SessionSwitchReason.ConsoleDisconnect)SetLocked(true);
        else if(e.Reason==SessionSwitchReason.SessionUnlock || e.Reason==SessionSwitchReason.RemoteConnect || e.Reason==SessionSwitchReason.ConsoleConnect)SetLocked(false);
    }
    internal void SetLocked(bool value){
        locked=value;
        Boundary();
    }
    void Power(object sender,PowerModeChangedEventArgs e){
        if(e.Mode==PowerModes.StatusChange)return;
        suspended=e.Mode==PowerModes.Suspend;
        Boundary();
    }
    void Boundary(){
        if(closed || !Options.Recording)return;
        reconcile=true;
        Interlocked.Increment(ref version);
        var at=Clock.UtcNow;
        Run("ngắt phiên",()=>{line.Finish(at,true);Flush();return true;});
    }
    Task<T> Run<T>(string op,Func<T> task){
        var done=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if(closed){done.SetCanceled();return done.Task;}
        try{
            queue.Add(delegate{
                try{done.SetResult(task());}
                catch(Exception ex){
                    line.Finish(line.Last,true);
                    Error=op+" · "+ex.HResult.ToString("X8")+" · "+Clock.UtcNow.ToLocalTime().ToString("HH:mm");
                    done.SetResult(default(T));
                    var update=StatusChanged;if(update!=null)update();
                }
            });
        }catch(InvalidOperationException){done.SetCanceled();}
        return done.Task;
    }
    void Prepare(){
        DateTime cut=Options.Cutoff;
        if(initialized && cut==pruned)return;
        using(var store=new MemoryStore()){
            store.Commit(()=>store.Purge(cut));
            var last=store.Last();
            if(last>line.Last)line.Last=last;
        }
        initialized=true;pruned=cut;
    }
    void Flush(){
        if(line.Pending.Count==0 && events.Count==0 && line.Current==null)return;
        Prepare();
        using(var db=new MemoryStore()){
            db.Commit(delegate{
                foreach(var row in line.Pending){
                    if(row.Start<pruned)row.Start=pruned;
                    db.Save(row);
                }
                if(line.Current!=null){
                    if(line.Current.Start<pruned)line.Current.Start=pruned;
                    db.Save(line.Current);
                }
                foreach(var ev in events)if(ev.At>=pruned)db.Event(ev);
            });
        }
        line.Pending.Clear();events.Clear();checkpoint=line.Last;
    }
    public void Pulse(){
        if(!Recording)return;
        if(reconcile){
            reconcile=false;
            FocusChanged();
        }
        if(Interlocked.Exchange(ref sampling,1)!=0)return;
        int token=version;
        var options=Options;
        var deadline=focus.Active && !focus.Paused?focus.Deadline:DateTime.MaxValue;
        Run("ghi",delegate{
            try{
                if(!Recording || token!=version)return false;
                Prepare();
                var sample=capture(options);
                var time=Clock.UtcNow;
                if(!Recording || token!=version)return false;
                if(time>=deadline){line.Finish(deadline,false);Flush();return true;}
                line.Accept(time,sample,options.Idle);
                if(line.Pending.Count>0 || (time-checkpoint).TotalSeconds>=30)Flush();
                return true;
            }finally{Interlocked.Exchange(ref sampling,0);}
        });
    }
    void Phase(string id,string phase,string action,int duration,DateTime time){
        Run("hẹn giờ",delegate{
            if(Error!="")return false;
            line.Finish(time,false);
            line.Session=phase==""?"":id;line.Phase=phase;
            if(id!="")events.Add(new MemoryEvent{At=time,Session=id,Action=action,Minutes=duration});
            Flush();return true;
        });
    }
    public void FocusChanged(){
        if(!Recording)return;
        string next=!focus.Active?"":focus.Paused?"Paused":focus.Phase.ToString();
        if(next==lastPhase && (next=="" || focus.SessionId==timerId))return;
        if(focus.Active && timerId!=focus.SessionId){
            timerId=focus.SessionId;minutes=focus.Minutes;lastPhase="";
        }
        string action=next==""?"Kết thúc":next=="Paused"?"Tạm dừng":lastPhase=="Paused"?"Tiếp tục":next=="Break"?"Nghỉ":"Bắt đầu";
        DateTime time=Clock.UtcNow;
        if(next=="Break" && lastPhase=="Work")time=focus.Deadline.AddMinutes(-5);
        Phase(timerId,next,action,minutes,time);
        if(next=="")timerId="";
        lastPhase=next;
        Pulse();
    }
    public void PanelOpened(){
        if(!Recording)return;
        var at=Clock.UtcNow;
        Run("chốt lượt",()=>{line.Finish(at,false);Flush();return true;});
    }
    public async Task<bool> Configure(MemoryOptions next){
        timer.Stop();Interlocked.Increment(ref version);
        DateTime at=Clock.UtcNow;
        bool previous=Options.Recording;
        next.Asked=true;
        settings.Memory=next;
        bool ok=await Run("lưu tùy chọn",delegate{
            line.Finish(at,true);
            settings.SaveChecked();
            Flush();
            if(next.Recording || MemoryStore.Exists)Prepare();
            Error="";return true;
        });
        if(!ok && !previous && next.Recording)next.Paused=true;
        if(!closed && Options.Recording && Error==""){
            // A timer can end while the user explicitly suspends history.
            if(!focus.Active && timerId!=""){
                timerId="";lastPhase="";
                Phase("","","",0,Clock.UtcNow);
            }
            timer.Start();FocusChanged();Pulse();
        }
        return ok;
    }
    public Task<History> Read(DateTime from,DateTime to,bool pins){
        return Run("đọc",delegate{
            if(Error=="" && (line.Pending.Count>0 || events.Count>0 || line.Last>checkpoint))Flush();
            if(!MemoryStore.Exists)return new History();
            if(Error=="")Prepare();
            using(var db=new MemoryStore())return db.Read(from,to,pins);
        });
    }
    public Task<bool> Change(Action<MemoryStore> change,bool deleting){
        if(deleting)Interlocked.Increment(ref version);
        var at=Clock.UtcNow;
        return Run(deleting?"xóa":"lưu mốc",delegate{
            if(deleting)line.Finish(at,true);
            Flush();
            Prepare();
            using(var db=new MemoryStore())db.Commit(()=>change(db));
            return true;
        });
    }
    public void Dispose(){
        if(closed)return;
        timer.Stop();
        if(subscribed){SystemEvents.SessionSwitch-=Session;SystemEvents.PowerModeChanged-=Power;}
        Interlocked.Increment(ref version);
        if(Recording && timerId!="")Phase(timerId,"","Kết thúc",minutes,Clock.UtcNow);
        DateTime end=Clock.UtcNow;
        Run("đóng",delegate{line.Finish(end,true);Flush();return true;});
        closed=true;queue.CompleteAdding();worker.Join();
    }
}
}
