using System;

namespace CamWidget {
internal sealed class FocusClock {
    public enum Mode{Off,Work,Break}
    public Mode Phase { get; private set; }
    public bool Paused { get; private set; }
    public bool Quiet { get{return Phase==Mode.Work && !Paused;} }
    public bool Active { get{return Phase!=Mode.Off;} }
    public int Minutes {get;private set;}
    public string SessionId {get;private set;}
    public DateTime Deadline {get{return end;}}
    DateTime end;
    TimeSpan left;
    public void Start(int minutes,DateTime now){
        SessionId=Guid.NewGuid().ToString("N");
        Minutes=minutes;Phase=Mode.Work;Paused=false;end=now.AddMinutes(minutes);
    }
    public void Stop(){Phase=Mode.Off;Paused=false;}
    public void Toggle(DateTime now){
        if(!Active)return;
        if(Paused)end=now+left;
        else left=end-now;
        Paused=!Paused;
    }
    public string Time(DateTime now){
        int secs=Math.Max(0,(int)Math.Ceiling((Paused?left:end-now).TotalSeconds));
        return (secs/60).ToString("00")+":"+(secs%60).ToString("00");
    }
    public bool Advance(DateTime now){
        if(!Active||Paused||now<end)return false;
        if(Phase==Mode.Work && now<end.AddMinutes(5)){Phase=Mode.Break;end=end.AddMinutes(5);}
        else Stop();
        return true;
    }
}
}
