using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace CamWidget {
/// <summary>Single source of "now" so --check can run with a fake clock.</summary>
static class Clock {
    public static Func<DateTime> UtcNowSource=delegate{return DateTime.UtcNow;};
    public static DateTime UtcNow{get{return UtcNowSource();}}
    public static DateTime FromUnix(long seconds){return new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(seconds);}
    public static long ToUnix(DateTime utc){return (long)(utc-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;}
}

sealed class WindowUsage {
    /// <summary>Percent used, 0–100, unrounded.</summary>
    public double Used;
    public int Minutes;
    /// <summary>UTC reset time, or MinValue when unknown.</summary>
    public DateTime ResetUtc=DateTime.MinValue;
    public bool HasReset{get{return ResetUtc!=DateTime.MinValue;}}
    public bool Expired { get { return HasReset && Clock.UtcNow>=ResetUtc; } }
    public double Remaining{get{return 100-Used;}}
    public int Shown(bool remaining){return (int)Math.Round(remaining?Remaining:Used,MidpointRounding.AwayFromZero);}
    public string When {
        get {
            if (!HasReset) return "Chưa rõ";
            return ResetUtc.ToLocalTime().ToString("HH:mm  dd/MM",CultureInfo.InvariantCulture);
        }
    }
    public string WhenShort {
        get {
            if (!HasReset) return "";
            var local=ResetUtc.ToLocalTime();
            return local.Date==Clock.UtcNow.ToLocalTime().Date?local.ToString("HH:mm",CultureInfo.InvariantCulture):local.ToString("HH:mm dd/MM",CultureInfo.InvariantCulture);
        }
    }
    public string Duration {
        get {
            if (Minutes==10080) return "Tuần";
            if (Minutes==1440) return "Ngày";
            if (Minutes>0 && Minutes%60==0) return (Minutes/60)+" giờ";
            if (Minutes>0) return Minutes+" ph";
            return "Phiên";
        }
    }
    public static bool TryPercent(object raw,out double value){
        value=0;
        if(raw==null)return false;
        if(!double.TryParse(Convert.ToString(raw,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out value))return false;
        if(double.IsNaN(value)||double.IsInfinity(value))return false;
        value=Math.Max(0,Math.Min(100,value));
        return true;
    }
    public static DateTime ParseUnix(object raw){
        long t;
        if(raw!=null && long.TryParse(Convert.ToString(raw,CultureInfo.InvariantCulture),NumberStyles.Integer,CultureInfo.InvariantCulture,out t) && t>0 && t<253402200000L)
            return Clock.FromUnix(t);
        double d;
        if(raw!=null && double.TryParse(Convert.ToString(raw,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out d) && d>0 && d<253402200000.0)
            return Clock.FromUnix((long)d);
        return DateTime.MinValue;
    }
}

sealed class Usage {
    public WindowUsage Short,Long;
    public DateTime AtUtc=Clock.UtcNow;
    static object Val(Map m, string key) {
        object v;
        return m!=null && m.TryGetValue(key,out v)?v:null;
    }
    static WindowUsage ParseWindow(Map m) {
        double u;
        if (m==null || !WindowUsage.TryPercent(Val(m,"usedPercent"),out u)) return null;
        int minutes; int.TryParse(Convert.ToString(Val(m,"windowDurationMins"),CultureInfo.InvariantCulture),out minutes);
        return new WindowUsage{Used=u,Minutes=minutes,ResetUtc=WindowUsage.ParseUnix(Val(m,"resetsAt"))};
    }
    public static Usage Parse(Map response) {
        var byId=Val(response,"rateLimitsByLimitId") as Map;
        var bucket=Val(byId,"codex") as Map;
        if(bucket==null) {
            bucket=Val(response,"rateLimits") as Map;
            var id=Convert.ToString(Val(bucket,"limitId"));
            if(id!="" && id!="codex") return null;
        }
        WindowUsage a=ParseWindow(Val(bucket,"primary") as Map), b=ParseWindow(Val(bucket,"secondary") as Map);
        if(a==null && b==null) return null;
        if((a!=null && a.Minutes>=10080 && (b==null || b.Minutes<a.Minutes)) || (a==null && b!=null && b.Minutes==300)){
            var tmp=a; a=b; b=tmp;
        }
        return new Usage{Short=a,Long=b};
    }
    static string FindCli() {
        string installed=@"__CODEX_EXE__";
        if(installed.IndexOf("__CODEX",StringComparison.Ordinal)<0 && File.Exists(installed))return installed;
        var npm=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"npm\node_modules\@openai\codex\node_modules\@openai\codex-win32-x64\vendor\x86_64-pc-windows-msvc\bin\codex.exe");
        if(File.Exists(npm))return npm;
        foreach(var dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')) {
            if(dir.Length==0)continue;
            try{
                if(dir.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps","OpenAI.Codex_"),StringComparison.OrdinalIgnoreCase)||File.Exists(Path.Combine(dir,"codex.exe"))){
                    var path=Path.Combine(dir,"codex.exe");
                    if(File.Exists(path))return path;
                }
            }catch(ArgumentException){}
        }
        return null;
    }
    /// <summary>Test hook: replaces the live Codex read (null = use codex.exe).</summary>
    public static Func<Usage> Override;
    public static Usage Read() {
        if(Override!=null)return Override();
        var exe=FindCli();
        if(exe==null)throw new FileNotFoundException();
        var ps=new ProcessStartInfo(exe,"app-server --listen stdio://");
        ps.CreateNoWindow=true; ps.UseShellExecute=false; ps.WorkingDirectory=Path.GetDirectoryName(exe);
        ps.RedirectStandardInput=true; ps.RedirectStandardOutput=true; ps.RedirectStandardError=true;
        ps.StandardOutputEncoding=Encoding.UTF8;
        using(var p=new Process{StartInfo=ps}){
            p.ErrorDataReceived+=(o,e)=>{};
            p.Start();
            p.BeginErrorReadLine();
            using(var timeout=new System.Threading.Timer(delegate(object unused){try{if(!p.HasExited)p.Kill();}catch{}},null,18000,Timeout.Infinite)) {
                try {
                    var parser=new JavaScriptSerializer();
                    var input=p.StandardInput;
                    input.AutoFlush=true;
                    input.WriteLine(@"{""id"":1,""method"":""initialize"",""params"":{""clientInfo"":{""name"":""cam_usage"",""title"":""Cam Usage"",""version"":""2.0.0""}}}");
                    string line;
                    while((line=p.StandardOutput.ReadLine())!=null) {
                        if (line.Length==0 || line[0]!='{')continue;
                        Map msg;
                        try{msg=parser.DeserializeObject(line) as Map;}catch(ArgumentException){continue;}
                        string id=Convert.ToString(Val(msg,"id"));
                        if(id!="1" && id!="2")continue;
                        if(Val(msg,"error")!=null) return null;
                        if(id=="1") {
                            input.WriteLine(@"{""method"":""initialized"",""params"":{}}");
                            input.WriteLine(@"{""id"":2,""method"":""account/rateLimits/read"",""params"":{}}");
                        } else return Parse(Val(msg,"result") as Map);
                    }
                    return null;
                } finally {
                    try{p.StandardInput.Close();if(!p.WaitForExit(2000) && !p.HasExited)p.Kill();}catch{}
                }
            }
        }
    }
}
}
