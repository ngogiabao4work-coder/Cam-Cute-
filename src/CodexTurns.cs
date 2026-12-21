using System;
using System.Collections.Generic;
using System.Linq;

namespace CamWidget {
internal sealed class CodexTurns {
    sealed class Turn {
        internal CodexEvent Kind;
        internal double At;
        internal bool Terminal {get{return Kind==CodexEvent.Replied || Kind==CodexEvent.Interrupted;}}
    }
    readonly Dictionary<long,Turn> turns=new Dictionary<long,Turn>();

    void Trim(double now){
        var expired=turns.Where(p=>now-p.Value.At>86400).Select(p=>p.Key).ToArray();
        foreach(long key in expired)turns.Remove(key);
    }
    internal int Active(double now){
        Trim(now);
        return turns.Values.Count(item=>!item.Terminal);
    }
    internal bool Accept(CodexEvent kind,long id,double now){
        if(kind<CodexEvent.Started || kind>CodexEvent.Interrupted || id==0)return false;
        Trim(now);
        Turn turn;
        if(turns.TryGetValue(id,out turn)){
            if(turn.Terminal || kind==CodexEvent.Started)return false;
            if(kind==CodexEvent.Permission && turn.Kind==kind && now-turn.At<3)return false;
        }else if(turns.Count>=256){
            var oldest=turns.OrderByDescending(p=>p.Value.Terminal).ThenBy(p=>p.Value.At).First();
            turns.Remove(oldest.Key);
        }
        // Cam may have been launched halfway through a turn.
        turns[id]=new Turn{Kind=kind,At=now};
        return true;
    }
    internal void Clear(){turns.Clear();}
}
}
