using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace CamWidget {
public sealed partial class Cam {
    sealed class CodexNotice {
        internal long Turn;
        internal CodexEvent Kind;
        internal double Expires;
        internal string Text;
    }
    readonly CodexTurns codexTurns=new CodexTurns();
    readonly List<CodexNotice> codexQueue=new List<CodexNotice>();
    HwndSource codexWindow;
    string codexStatus="",codexError="",codexBubble="";
    long codexBubbleTurn;
    int codexInstalled;
    bool codexPaused;

    void InitCodex(){
        SourceInitialized+=(o,e)=>{
            if(!testing)LoadCodex();
        };
        senses.Tick+=(o,e)=>{if(codexQueue.Count!=0)DeliverCodex();};
    }

    void LoadCodex(){
        try{
            codexInstalled=CodexRegistration.Local().Installed();
            codexError="";
            if(codexInstalled==CodexRegistration.Events.Length && !codexPaused)ListenCodex();
            else EndCodex();
        }catch(Exception){
            EndCodex();
            codexError="Chưa đọc được cấu hình. Kiểm tra hooks.json.";
        }
    }

    void ListenCodex(string directory=null){
        if(codexWindow!=null)return;
        var options=new HwndSourceParameters(CodexSignal.WindowName(directory??AppDomain.CurrentDomain.BaseDirectory)){
            ParentWindow=CodexSignal.MessageOnly,WindowStyle=0,Width=0,Height=0};
        codexWindow=new HwndSource(options);
        codexWindow.AddHook(ReceiveCodex);
    }

    void EndCodex(){
        if(codexWindow!=null){
            codexWindow.RemoveHook(ReceiveCodex);
            codexWindow.Dispose();
            codexWindow=null;
        }
        codexTurns.Clear();
        codexQueue.Clear();
        if(codexBubble!="" && bubbleText.Text==codexBubble)HideBubble();
        codexBubbleTurn=0;
        codexStatus=codexBubble="";
    }

    IntPtr ReceiveCodex(IntPtr hwnd,int message,IntPtr first,IntPtr second,ref bool handled){
        if(message!=CodexSignal.Message || closed || codexPaused || codexWindow==null)return IntPtr.Zero;
        handled=true;
        long value=first.ToInt64();
        if(value>=1 && value<=4)OnCodex((CodexEvent)value,second.ToInt64());
        return IntPtr.Zero;
    }

    void OnCodex(CodexEvent kind,long id){
        if(!codexTurns.Accept(kind,id,Now))return;
        string text;
        switch(kind){
            case CodexEvent.Started:text="Codex đang xử lý";break;
            case CodexEvent.Permission:text="Codex cần em xác nhận.";break;
            case CodexEvent.Interrupted:text="Lượt Codex vừa bị ngắt.";break;
            default:text="Codex trả lời rồi nè!";break;
        }
        codexStatus=DateTime.Now.ToString("HH:mm:ss")+" · "+text;
        codexQueue.RemoveAll(item=>item.Turn==id || item.Expires<=Now);
        if(kind==CodexEvent.Interrupted || kind==CodexEvent.Replied){
            if(codexBubble=="Codex cần em xác nhận." && codexBubbleTurn==id && bubbleText.Text==codexBubble)
                HideBubble();
        }
        if(!settings.Talk || calm || closed)return;
        if(kind==CodexEvent.Started){
            if(move==Move.Rest && !Busy() && script.Count==0 && bubble.Visibility!=Visibility.Visible)
                SetFace(Face.Smug,1.8,false,false,"flat");
            return;
        }
        if(codexQueue.Count>=8)codexQueue.RemoveAt(0);
        codexQueue.Add(new CodexNotice{Kind=kind,Turn=id,Text=text,Expires=Now+30});
        DeliverCodex();
    }

    void DeliverCodex(){
        if(closed || !settings.Talk || calm || codexPaused){codexQueue.Clear();return;}
        codexQueue.RemoveAll(pending=>pending.Expires<=Now);
        if(codexQueue.Count==0 || pendingWatch!=null || editingWatch || open || menuOpen || pressing ||
           wall!=Wall.Floor || script.Count>0 || bubble.Visibility==Visibility.Visible)return;
        if(move==Move.Sleep)WakeUp();
        if(move!=Move.Rest)return;
        var item=codexQueue[0];
        codexQueue.RemoveAt(0);
        codexBubbleTurn=item.Turn;
        codexBubble=item.Text;
        Say(item.Text,5,true);
        if(item.Kind==CodexEvent.Replied){
            if(!hovering && footY-Work().Top>PetH+55)StartJumpTo(petLeft,footY,24*KJ);
            SetFace(Face.Star,2.6,true,false,"smile");
            Emote("✦",Gold,12,3,24,1.5);
        }else if(item.Kind==CodexEvent.Permission){
            PlaySpecial(3,1);
            SetFace(Face.Surprised,2.5,false,false,"o");
            Emote("?",Gold,16,1,20,1.5);
        }else SetFace(Face.Worried,2.6,false,false,"flat");
    }

    void ConfigureCodex(bool enabled){
        try{
            CodexRegistration.Local().Configure(enabled);
            codexPaused=false;
            LoadCodex();
            if(enabled && codexWindow!=null)
                MessageBox.Show(this,"Trong Codex, mở Settings → Hooks và kiểm tra bốn mục CamCodexHook.exe. Sau khi duyệt, gửi một yêu cầu mới.","Cam · Canh Codex chạy nền");
        }catch(Exception){
            MessageBox.Show(this,"Kiểm tra hooks.json và CamCodexHook.exe rồi thử lại.","Cam · Chưa đổi được cài đặt");
        }
    }

    void AddCodexMenu(){
        var menu=new MenuItem{Header="Canh Codex chạy nền"};
        ContextMenu.Items.Add(menu);
        Action<string> note=text=>menu.Items.Add(new MenuItem{Header=text,IsEnabled=false});
        if(codexError!="")note(codexError);
        if(codexWindow!=null){
            int count=codexTurns.Active(Now);
            note(count>0?"Đang theo dõi "+count+" lượt":"Đang chờ lượt mới");
            note(codexStatus==""?"Chưa có tín hiệu · xem Settings → Hooks":codexStatus);
            MenuLine(menu,"Tạm dừng",()=>{codexPaused=true;EndCodex();});
        }else if(codexPaused){
            note("Đã tạm dừng");
            MenuLine(menu,"Tiếp tục",()=>{codexPaused=false;LoadCodex();});
        }else{
            note(codexInstalled==0?"Đang tắt":"Thiếu kết nối Codex");
            MenuLine(menu,"Bật và kết nối Codex…",()=>ConfigureCodex(true));
        }
        if(codexInstalled>0)MenuLine(menu,"Tắt và gỡ hook của Cam",()=>ConfigureCodex(false));
        MenuLine(menu,"Đọc lại cấu hình",LoadCodex);
    }
}
}
