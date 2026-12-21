using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace CamWidget {
public sealed partial class Cam {
    static void SendFixture(string helper,string kind,string turn){
        var start=new ProcessStartInfo(helper,CodexSignal.Switch){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true
        };
        using(var p=Process.Start(start)){
            p.StandardInput.WriteLine("{\"hook_event_name\":\""+kind+"\",\"turn_id\":\""+turn+"\",\"session_id\":\"test-session\","+
                "\"prompt\":\"test-only-canary\",\"last_assistant_message\":\"test-only-canary\",\"tool_input\":{\"nested\":[1,2]}}");
            p.StandardInput.Close();
            if(!p.WaitForExit(3500)){p.Kill();throw new TimeoutException("CamCodexHook");}
            if(p.ExitCode!=0 || p.StandardOutput.ReadToEnd().Trim()!="{}")throw new InvalidDataException("Unexpected hook output");
        }
    }

    void CheckCodexWatch(string output,string profile){
        string folder=Path.Combine(profile,"Hook test");
        Directory.CreateDirectory(folder);
        string helper=Path.Combine(folder,"CamCodexHook.exe");
        File.Copy(Path.Combine(output,"CamCodexHook.exe"),helper);
        string file=Path.Combine(folder,"hooks.json");
        var registration=new CodexRegistration(file,helper);
        using(var log=new StreamWriter(Path.Combine(output,"codex-checks.txt"),false,Encoding.UTF8)){
            Action<bool,string> check=(ok,label)=>{
                log.WriteLine((ok?"PASS ":"FAIL ")+label);
                if(!ok)throw new InvalidDataException(label);
            };
            const string original="{\"hooks\":{\"Stop\":[{\"hooks\":[{\"type\":\"command\",\"command\":\"existing\"}]}]}}";
            File.WriteAllText(file,original);
            registration.Configure(true);
            string installed=File.ReadAllText(file);
            registration.Configure(true);
            check(registration.Installed()==4 && File.ReadAllText(file)==installed && installed.Contains("existing"),"add once alongside other hooks");
            check(File.ReadAllText(file+".before-cam")==original,"backup");
            registration.Configure(false);
            check(registration.Installed()==0 && Store.Json(Store.ReadJson(file))==Store.Json(J(original)),"remove only Cam");
            File.WriteAllText(file,"{broken");
            bool failed=false;
            try{registration.Configure(true);}catch(Exception){failed=true;}
            check(failed && File.ReadAllText(file)=="{broken","invalid configuration unchanged");

            var turns=new CodexTurns();
            turns.Accept(CodexEvent.Started,1,1);
            turns.Accept(CodexEvent.Started,2,2);
            turns.Accept(CodexEvent.Replied,1,3);
            check(turns.Active(3)==1 && !turns.Accept(CodexEvent.Replied,1,4) && !turns.Accept(CodexEvent.Started,1,5),"concurrency and terminal dedup");
            check(turns.Accept(CodexEvent.Permission,2,6) && !turns.Accept(CodexEvent.Permission,2,7) &&
                turns.Accept(CodexEvent.Permission,2,10),"permission burst");
            check(turns.Accept(CodexEvent.Interrupted,2,11) && !turns.Accept(CodexEvent.Replied,2,12) &&
                turns.Active(12)==0,"interrupt wins over late reply");
            check(turns.Accept(CodexEvent.Replied,3,13) && turns.Active(90000)==0,"mid-turn startup and expiry");

            settings.Talk=true;pausedMovement=false;open=false;hovering=false;focus.Stop();
            move=Move.Rest;SetWall(Wall.Floor);CancelScript();HideBubble();
            ListenCodex(folder);
            try{
                BuildMenu();
                var names=ContextMenu.Items.OfType<MenuItem>().Select(i=>i.Header.ToString()).ToList();
                check(names.Contains("Canh màn hình") && names.Contains("Canh Codex chạy nền"),"both menus");
                SendFixture(helper,"UserPromptSubmit","A");
                Pump(()=>codexTurns.Active(Now)==1);
                check(codexStatus.Contains("đang xử lý") && bubble.Visibility!=Visibility.Visible,"real relay start");
                SendFixture(helper,"PermissionRequest","A");
                Pump(()=>codexStatus.Contains("xác nhận"));
                check(bubble.Visibility==Visibility.Visible && bubbleText.Text.Contains("xác nhận"),"real relay permission");
                move=Move.Rest;
                SendFixture(helper,"Stop","A");
                Pump(()=>codexTurns.Active(Now)==0);
                check(bubble.Visibility==Visibility.Visible && bubbleText.Text.Contains("trả lời"),"real relay stop and WPF bubble");
                HideBubble();move=Move.Rest;
                SendFixture(helper,"Stop","A");
                SendFixture(helper,"Interrupt","B");
                Pump(()=>codexStatus.Contains("bị ngắt"));
                check(bubbleText.Text.Contains("bị ngắt") && codexQueue.Count==0,"duplicate ignored and interrupt delivered");
                HideBubble();
                settings.Talk=false;
                OnCodex(CodexEvent.Replied,5);
                settings.Talk=true;
                check(codexQueue.Count==0 && bubble.Visibility!=Visibility.Visible,"mute");
                focus.Start(15,Clock.UtcNow);
                OnCodex(CodexEvent.Replied,6);
                focus.Stop();
                check(codexQueue.Count==0 && bubble.Visibility!=Visibility.Visible,"quiet during focus");
                pendingWatch="fixture";
                OnCodex(CodexEvent.Replied,7);
                check(codexQueue.Count==1 && pendingWatch=="fixture","screen reminder keeps priority");
                pendingWatch=null;
                check(!codexStatus.Contains("test-only-canary") && !bubbleText.Text.Contains("test-only-canary"),"payload absent from UI");
            }finally{EndCodex();}
            check(codexWindow==null && codexQueue.Count==0 && codexStatus=="" && codexTurns.Active(Now)==0,"stop clears state");
        }
    }
}
}
