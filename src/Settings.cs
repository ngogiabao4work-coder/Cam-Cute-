using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace CamWidget {

/// <summary>Where Cam keeps its own small files. Overridable for --check.</summary>
static class Store {
    public static string DataDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CamUsage");
    public static string AlertsFile{get{return Path.Combine(DataDir,"alerts.json");}}
    public static string SettingsFile{get{return Path.Combine(DataDir,"cam-settings.json");}}
    static readonly Encoding Utf8=new UTF8Encoding(false);

    public static object Val(Map m,string key){object v;return m!=null && m.TryGetValue(key,out v)?v:null;}

    public static string ReadText(string path){
        var text=File.ReadAllText(path,Encoding.UTF8);
        return text.Length>0 && text[0]=='\uFEFF'?text.Substring(1):text;
    }

    /// <summary>Writes a unique temp file next to the target, then swaps it in. Safe with several writers.</summary>
    public static void WriteAtomic(string path,string content){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp=path+"."+Process.GetCurrentProcess().Id+"."+Guid.NewGuid().ToString("N").Substring(0,8)+".tmp";
        File.WriteAllText(tmp,content,Utf8);
        for(int attempt=0;;attempt++){
            try{
                if(File.Exists(path))File.Replace(tmp,path,null,true);
                else File.Move(tmp,path);
                return;
            }catch(IOException){
                if(attempt>=8){try{File.Delete(tmp);}catch{}throw;}
                Thread.Sleep(15+attempt*20);
            }catch(UnauthorizedAccessException){
                if(attempt>=8){try{File.Delete(tmp);}catch{}throw;}
                Thread.Sleep(15+attempt*20);
            }
        }
    }

    public static Map ReadJson(string path){
        if(!File.Exists(path))return null;
        var text=ReadText(path);
        if(text.Trim().Length==0)return new Map();
        var o=new JavaScriptSerializer().DeserializeObject(text) as Map;
        if(o==null)throw new FormatException("not an object");
        return o;
    }

    // ---- pretty JSON writer (JavaScriptSerializer only writes one line) ----
    public static string Json(object value){var sb=new StringBuilder();WriteJson(sb,value,0);sb.Append('\n');return sb.ToString();}
    static void Indent(StringBuilder sb,int n){sb.Append('\n');sb.Append(' ',n*2);}
    static void WriteJson(StringBuilder sb,object v,int depth){
        if(v==null){sb.Append("null");return;}
        var s=v as string; if(s!=null){WriteString(sb,s);return;}
        if(v is bool){sb.Append((bool)v?"true":"false");return;}
        var dict=v as IDictionary<string,object>;
        if(dict!=null){
            if(dict.Count==0){sb.Append("{}");return;}
            sb.Append('{');bool first=true;
            foreach(var kv in dict){
                if(!first)sb.Append(',');first=false;
                Indent(sb,depth+1);WriteString(sb,kv.Key);sb.Append(": ");WriteJson(sb,kv.Value,depth+1);
            }
            Indent(sb,depth);sb.Append('}');return;
        }
        var list=v as IEnumerable;
        if(list!=null){
            var items=new List<object>();foreach(var x in list)items.Add(x);
            if(items.Count==0){sb.Append("[]");return;}
            sb.Append('[');
            for(int i=0;i<items.Count;i++){if(i>0)sb.Append(',');Indent(sb,depth+1);WriteJson(sb,items[i],depth+1);}
            Indent(sb,depth);sb.Append(']');return;
        }
        if(v is double||v is float){
            double d=Convert.ToDouble(v,CultureInfo.InvariantCulture);
            sb.Append(double.IsNaN(d)||double.IsInfinity(d)?"null":d.ToString("R",CultureInfo.InvariantCulture));return;
        }
        if(v is decimal){sb.Append(((decimal)v).ToString(CultureInfo.InvariantCulture));return;}
        if(v is int||v is long||v is short||v is byte||v is uint||v is ulong){sb.Append(Convert.ToString(v,CultureInfo.InvariantCulture));return;}
        if(v is DateTime){WriteString(sb,((DateTime)v).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ",CultureInfo.InvariantCulture));return;}
        WriteString(sb,Convert.ToString(v,CultureInfo.InvariantCulture));
    }
    static void WriteString(StringBuilder sb,string s){
        sb.Append('"');
        foreach(char c in s){
            switch(c){
                case '"':sb.Append("\\\"");break;
                case '\\':sb.Append("\\\\");break;
                case '\n':sb.Append("\\n");break;
                case '\r':sb.Append("\\r");break;
                case '\t':sb.Append("\\t");break;
                case '\b':sb.Append("\\b");break;
                case '\f':sb.Append("\\f");break;
                default:
                    if(c<0x20)sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
    }
}

sealed class Alerts {
    readonly string path;
    readonly List<string> fired=new List<string>();
    readonly HashSet<string> armed=new HashSet<string>();
    public Action<string,string> Notify;
    public Alerts(string path){
        this.path=path;
        try{
            var m=Store.ReadJson(path);
            AddAll(fired,Store.Val(m,"fired"));
            var a=new List<string>();AddAll(a,Store.Val(m,"armed"));foreach(var x in a)armed.Add(x);
        }catch(Exception){}
    }
    static void AddAll(List<string> to,object raw){var list=raw as IEnumerable;if(list==null||raw is string)return;foreach(var x in list)if(x is string)to.Add((string)x);}
    void Save(){
        try{
            while(fired.Count>300)fired.RemoveAt(0);
            var m=new Map();m["fired"]=fired.ToArray();var a=new List<string>(armed);m["armed"]=a.ToArray();
            Store.WriteAtomic(path,Store.Json(m));
        }catch(Exception){}
    }
    /// <summary>Feed one fresh observation. Returns the message when a warning fires.</summary>
    public string Observe(string service,string window,WindowUsage w,int threshold){
        if(threshold<=0 || w==null || w.Expired)return null;
        string key=service+"|"+window+"|"+threshold;
        double remaining=w.Remaining;
        bool below=remaining<=threshold;
        string message=null;
        if(w.HasReset){
            string period=key+"|"+Clock.ToUnix(w.ResetUtc)/60;
            if(below && !fired.Contains(period)){fired.Add(period);message=Text(service,window,w);}
        }else{
            if(!below){if(!armed.Contains(key)){armed.Add(key);Save();}return null;}
            if(armed.Contains(key)){armed.Remove(key);message=Text(service,window,w);}
        }
        if(message!=null){Save();if(Notify!=null)Notify(service,message);}
        return message;
    }
    static string Text(string service,string window,WindowUsage w){
        string s=service+" · "+window+" còn "+w.Shown(true)+"%";
        if(w.HasReset)s+=" · Đặt lại lúc "+w.WhenShort;
        return s;
    }
}

/// <summary>Cam's own preferences.</summary>
sealed class CamSettings {
    public bool Roam=true, Remaining=true, Topmost=true, Gravity=true, Windows=true, Chase=true, Nap=true, Climb=true, Talk=true;
    public int Threshold=10, SizePct=50;
    public bool Finder=false,SettingsInvalid;
    public string WatchKey="";
    public MemoryOptions Memory=new MemoryOptions();
    public static CamSettings Load(){
        var s=new CamSettings();
        try{
            var m=Store.ReadJson(Store.SettingsFile);
            if(m==null)return s;
            s.Memory=MemoryOptions.Load(m);
            string key=Store.Val(m,"watchHotkey") as string;
            if(key!=null && key.Length==1 && "SWJKUY".Contains(key))s.WatchKey=key;
            object v;
            if(m.TryGetValue("roam",out v)&&v is bool)s.Roam=(bool)v;
            if(m.TryGetValue("remaining",out v)&&v is bool)s.Remaining=(bool)v;
            if(m.TryGetValue("topmost",out v)&&v is bool)s.Topmost=(bool)v;
            if(m.TryGetValue("gravity",out v)&&v is bool)s.Gravity=(bool)v;
            if(m.TryGetValue("windows",out v)&&v is bool)s.Windows=(bool)v;
            if(m.TryGetValue("chase",out v)&&v is bool)s.Chase=(bool)v;
            if(m.TryGetValue("nap",out v)&&v is bool)s.Nap=(bool)v;
            if(m.TryGetValue("climb",out v)&&v is bool)s.Climb=(bool)v;
            if(m.TryGetValue("talk",out v)&&v is bool)s.Talk=(bool)v;
            if(m.TryGetValue("finder",out v) && v is bool)s.Finder=(bool)v;
            if(m.TryGetValue("size",out v)){int z;if(int.TryParse(Convert.ToString(v,CultureInfo.InvariantCulture),out z))s.SizePct=Math.Max(30,Math.Min(120,z));}
            if(m.TryGetValue("threshold",out v)){int t;if(int.TryParse(Convert.ToString(v,CultureInfo.InvariantCulture),out t))s.Threshold=Math.Max(0,Math.Min(50,t));}
        }catch(Exception){s.SettingsInvalid=true;}
        return s;
    }
    public void Save(){
        try{SaveChecked();}catch(Exception){}
    }
    readonly object writer=new object();
    public void SaveChecked(){
        lock(writer){
            var m=Store.ReadJson(Store.SettingsFile)??new Map();
            if(WatchKey!="")m["watchHotkey"]=WatchKey;else m.Remove("watchHotkey");
            m["roam"]=Roam;m["remaining"]=Remaining;m["topmost"]=Topmost;m["threshold"]=Threshold;
            m["gravity"]=Gravity;m["windows"]=Windows;m["chase"]=Chase;m["nap"]=Nap;m["climb"]=Climb;m["talk"]=Talk;m["size"]=SizePct;
            m["finder"]=Finder;
            Memory.Write(m);
            Store.WriteAtomic(Store.SettingsFile,Store.Json(m));
        }
    }
}
}
