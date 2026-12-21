using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Collections.Generic;

namespace CamWidget {
internal class Activity {
    public string Id=Guid.NewGuid().ToString("N"), App="", Title="", Session="", Phase="", Block="";
    public DateTime Start,End;
    public bool Away;
    public Activity Copy(){return (Activity)MemberwiseClone();}
    public double Seconds {get{return (End-Start).TotalSeconds;}}
    public string Caption {get{return Away?"Vắng":App+(Title==""?"":" · "+Title);}}
}
internal class Marker {
    public string Id=Guid.NewGuid().ToString("N"), Kind="", Label="", Target="", Visit="", Session="";
    public bool Pinned;
    public DateTime At;
    public Marker Copy(){return (Marker)MemberwiseClone();}
}
internal class MemoryEvent {
    public string Session, Action;
    public int Minutes;
    public DateTime At;
}
internal class History {
    public List<Activity> Rows=new List<Activity>();
    public List<Marker> Marks=new List<Marker>();
    public List<MemoryEvent> Events=new List<MemoryEvent>();
}

// One connection per operation, exclusively on the memory worker.
// All data values are bound, and every multi-record change commits atomically.
internal sealed class MemoryStore : IDisposable {
    const string Native="winsqlite3.dll";
    [DllImport(Native)] static extern int sqlite3_open16([MarshalAs(UnmanagedType.LPWStr)]string file,out IntPtr db);
    [DllImport(Native)] static extern int sqlite3_close(IntPtr db);
    [DllImport(Native)] static extern int sqlite3_prepare16_v2(IntPtr db,[MarshalAs(UnmanagedType.LPWStr)]string sql,int length,out IntPtr statement,IntPtr tail);
    [DllImport(Native)] static extern int sqlite3_bind_text16(IntPtr s,int n,[MarshalAs(UnmanagedType.LPWStr)]string value,int length,IntPtr lifetime);
    [DllImport(Native)] static extern int sqlite3_bind_int64(IntPtr s,int n,long value);
    [DllImport(Native)] static extern int sqlite3_step(IntPtr s);
    [DllImport(Native)] static extern IntPtr sqlite3_column_text16(IntPtr s,int i);
    [DllImport(Native)] static extern long sqlite3_column_int64(IntPtr s,int i);
    [DllImport(Native)] static extern int sqlite3_finalize(IntPtr s);
    [DllImport(Native)] static extern int sqlite3_busy_timeout(IntPtr db,int ms);
    IntPtr db;
    public static string Folder {get{return Path.Combine(Store.DataDir,"Memory");}}
    public static string FileName {get{return Path.Combine(Folder,"timeline.db");}}
    public static bool Exists {get{return File.Exists(FileName);}}
    public MemoryStore(){
        Directory.CreateDirectory(Folder);
        try{
            Check(sqlite3_open16(FileName,out db));
            Check(sqlite3_busy_timeout(db,1200));
            Execute("PRAGMA secure_delete=ON");
            Execute("CREATE TABLE IF NOT EXISTS spans(id TEXT PRIMARY KEY,a INTEGER,b INTEGER,away INTEGER,app TEXT,title TEXT,session TEXT,phase TEXT,block TEXT)");
            Execute("CREATE INDEX IF NOT EXISTS span_end ON spans(b)");
            Execute("CREATE INDEX IF NOT EXISTS span_start ON spans(a)");
            Execute("CREATE TABLE IF NOT EXISTS marks(id TEXT PRIMARY KEY,t INTEGER,kind TEXT,label TEXT,target TEXT,visit TEXT,session TEXT,pin INTEGER)");
            Execute("CREATE INDEX IF NOT EXISTS mark_time ON marks(t)");
            Execute("CREATE TABLE IF NOT EXISTS events(t INTEGER,session TEXT,action TEXT,minutes INTEGER,PRIMARY KEY(t,session,action))");
        }catch{Dispose();throw;}
    }
    public void Dispose(){if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}}
    static void Check(int code){if(code!=0)throw new IOException("SQLite "+code,code);}
    void Run(string sql,Action<IntPtr> read,params object[] args){
        IntPtr s;
        Check(sqlite3_prepare16_v2(db,sql,-1,out s,IntPtr.Zero));
        try{
            for(int i=0;i<args.Length;i++){
                object value=args[i];
                if(value is DateTime)value=((DateTime)value).Ticks;
                if(value is string || value==null)
                    Check(sqlite3_bind_text16(s,i+1,(string)value??"",-1,new IntPtr(-1)));
                else Check(sqlite3_bind_int64(s,i+1,Convert.ToInt64(value)));
            }
            int result;
            while((result=sqlite3_step(s))==100)if(read!=null)read(s);
            if(result!=101)Check(result);
        }finally{sqlite3_finalize(s);}
    }
    void Execute(string sql,params object[] args){Run(sql,null,args);}
    static string Str(IntPtr s,int i){return Marshal.PtrToStringUni(sqlite3_column_text16(s,i))??"";}
    static DateTime Date(IntPtr s,int i){return new DateTime(sqlite3_column_int64(s,i),DateTimeKind.Utc);}
    public void Commit(Action action){
        Execute("BEGIN IMMEDIATE");
        try{action();Execute("COMMIT");}
        catch{try{Execute("ROLLBACK");}catch(IOException){}throw;}
    }
    public void Save(Activity row){
        if(row.End<=row.Start)return;
        Execute("INSERT OR REPLACE INTO spans VALUES(?,?,?,?,?,?,?,?,?)",row.Id,row.Start,row.End,row.Away,row.App,row.Title,row.Session,row.Phase,row.Block);
    }
    public void Save(Marker m){
        Execute("INSERT OR REPLACE INTO marks VALUES(?,?,?,?,?,?,?,?)",m.Id,m.At,m.Kind,m.Label,m.Target,m.Visit,m.Session,m.Pinned);
    }
    public void Event(MemoryEvent ev){
        Execute("INSERT OR IGNORE INTO events VALUES(?,?,?,?)",ev.At,ev.Session,ev.Action,ev.Minutes);
    }
    public DateTime Last(){
        DateTime last=DateTime.MinValue;
        Run("SELECT max(b) FROM spans",s=>last=Date(s,0));
        return last;
    }
    public void ForgetMark(string id){Execute("DELETE FROM marks WHERE id=?",id);}
    public void ForgetVisit(string id){
        Execute("DELETE FROM marks WHERE visit=?",id);
        Execute("DELETE FROM spans WHERE id=?",id);
    }
    public void Purge(DateTime cutoff){
        Execute("DELETE FROM marks WHERE t<? AND pin=0",cutoff);
        Execute("UPDATE marks SET visit='',session='' WHERE visit IN (SELECT id FROM spans WHERE b<=?) OR (pin=1 AND t<? AND (visit<>'' OR session<>''))",cutoff,cutoff);
        Execute("DELETE FROM spans WHERE b<=?",cutoff);
        Execute("UPDATE spans SET a=? WHERE a<?",cutoff,cutoff);
        Execute("DELETE FROM events WHERE t<?",cutoff);
    }
    // A range may cut through one long visit. Keep both outside fragments.
    public void Erase(DateTime from,DateTime to){
        if(from>=to)throw new ArgumentException();
        Execute("DELETE FROM marks WHERE (t>=? AND t<?) OR visit IN (SELECT id FROM spans WHERE a>=? AND b<=?)",from,to,from,to);
        Execute("DELETE FROM events WHERE t>=? AND t<?",from,to);
        var crossing=new List<Activity>();
        Run("SELECT * FROM spans WHERE a<? AND b>?",s=>crossing.Add(Row(s)),from,to);
        foreach(var r in crossing){
            string old=r.Id;
            r.Start=to;r.Id=Guid.NewGuid().ToString("N");
            Save(r);
            Execute("UPDATE marks SET visit=? WHERE visit=? AND t>=?",r.Id,old,to);
        }
        Execute("DELETE FROM spans WHERE a>=? AND b<=?",from,to);
        Execute("UPDATE spans SET b=? WHERE a<? AND b>?",from,from,from);
        Execute("UPDATE spans SET a=? WHERE a>=? AND a<? AND b>?",to,from,to,to);
    }
    static Activity Row(IntPtr s){
        return new Activity{Id=Str(s,0),Start=Date(s,1),End=Date(s,2),Away=sqlite3_column_int64(s,3)!=0,
            App=Str(s,4),Title=Str(s,5),Session=Str(s,6),Phase=Str(s,7),Block=Str(s,8)};
    }
    public History Read(DateTime from,DateTime to,bool pins){
        var h=new History();
        Run("SELECT * FROM spans WHERE b>? AND a<? ORDER BY a",s=>h.Rows.Add(Row(s)),from,to);
        Run("SELECT * FROM marks WHERE (t>=? AND t<?) OR visit IN (SELECT id FROM spans WHERE b>? AND a<?) "+
            (pins?" OR pin=1":"")+" ORDER BY pin DESC,t DESC",s=>{
            h.Marks.Add(new Marker{Id=Str(s,0),At=Date(s,1),Kind=Str(s,2),Label=Str(s,3),
                Target=Str(s,4),Visit=Str(s,5),Session=Str(s,6),Pinned=sqlite3_column_int64(s,7)!=0});
        },from,to,from,to);
        Run("SELECT * FROM events WHERE t>=? AND t<? ORDER BY t",s=>{
            h.Events.Add(new MemoryEvent{At=Date(s,0),Session=Str(s,1),Action=Str(s,2),Minutes=(int)sqlite3_column_int64(s,3)});
        },from,to);
        return h;
    }
}
}
