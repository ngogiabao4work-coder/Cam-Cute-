using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace CamWidget {
// This executable is a passive hook. Only the event and a short correlation key cross into Cam.
internal static class CodexHook {
    [DataContract]
    sealed class Input {
        [DataMember(Name="hook_event_name")]public string Event {get;set;}
        [DataMember(Name="turn_id")]public string Turn {get;set;}
        [DataMember(Name="session_id")]public string Session {get;set;}
        [DataMember(Name="agent_id")]public string Agent {get;set;}
    }

    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string className,string title);
    [DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr hwnd,int message,IntPtr kind,IntPtr turn);

    static void Relay(){
        var hwnd=FindWindowEx(CodexSignal.MessageOnly,IntPtr.Zero,null,CodexSignal.WindowName(AppDomain.CurrentDomain.BaseDirectory));
        using(var stream=Console.OpenStandardInput()){
            // Drain stdin even when Cam is closed so the host can finish a large write.
            if(hwnd==IntPtr.Zero){stream.CopyTo(Stream.Null);return;}
            var serializer=new DataContractJsonSerializer(typeof(Input));
            var input=serializer.ReadObject(stream) as Input;
            if(input==null || !String.IsNullOrEmpty(input.Agent) ||
               String.IsNullOrWhiteSpace(input.Turn) || input.Turn.Length>256 ||
               String.IsNullOrWhiteSpace(input.Session) || input.Session.Length>256)return;
            CodexEvent kind;
            switch(input.Event){
                case "UserPromptSubmit":kind=CodexEvent.Started;break;
                case "PermissionRequest":kind=CodexEvent.Permission;break;
                case "Stop":kind=CodexEvent.Replied;break;
                case "Interrupt":kind=CodexEvent.Interrupted;break;
                default:return;
            }
            long key=CodexSignal.Key(input.Session.Length+":"+input.Session+input.Turn);
            PostMessage(hwnd,CodexSignal.Message,new IntPtr((int)kind),new IntPtr(key));
        }
    }

    static int Main(string[] args){
        if(args.Length!=1 || args[0]!=CodexSignal.Switch)return 1;
        try{Relay();}catch(Exception){ /* A broken notification must not block a Codex turn. */ }
        try{
            using(var output=new StreamWriter(Console.OpenStandardOutput()))output.WriteLine("{}");
        }catch(IOException){}
        return 0;
    }
}
}
