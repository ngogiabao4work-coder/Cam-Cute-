using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace CamWidget {
public sealed partial class Cam {
    WatchSession watcher;
    WatchPicker picker;
    WatchDialog watchDialog;
    bool editingWatch,privateWatch;
    int editSerial,queuedGeneration;
    double expires;
    string pendingWatch,watchNotice="";
    HwndSource hotkeyWindow;
    string watchKey="";
    const int WatchKeyId=0x4357;
    [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr hwnd,int id);

    void InitWatch(){
        watcher=new WatchSession(NotifyWatch);
        SourceInitialized+=(o,e)=>{
            if(testing)return;
            hotkeyWindow=HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            hotkeyWindow.AddHook(WatchHook);
            if(settings.WatchKey!="")SetWatchKey(settings.WatchKey);
            SystemEvents.SessionSwitch+=WatchLock;
            SystemEvents.PowerModeChanged+=WatchPower;
            SystemEvents.DisplaySettingsChanged+=WatchDisplay;
        };
        senses.Tick+=(o,e)=>{if(pendingWatch!=null)DeliverWatch();};
    }
    void EndWatch(){
        StopWatch();
        if(hotkeyWindow==null)return;
        SystemEvents.SessionSwitch-=WatchLock;
        SystemEvents.PowerModeChanged-=WatchPower;
        SystemEvents.DisplaySettingsChanged-=WatchDisplay;
        if(!hotkeyWindow.IsDisposed){
            UnregisterHotKey(hotkeyWindow.Handle,WatchKeyId);
            hotkeyWindow.RemoveHook(WatchHook);
        }
        hotkeyWindow=null;
    }
    void WatchDisplay(object sender,EventArgs e){LoseWatch("Màn hình đã đổi. Chọn lại vùng.",true);}
    void WatchPower(object sender,PowerModeChangedEventArgs e){
        if(e.Mode!=PowerModes.StatusChange)LoseWatch("Máy ngủ hoặc vừa bật lại.",false);
    }
    void WatchLock(object sender,SessionSwitchEventArgs e){LoseWatch("Phiên Windows thay đổi.",false);}
    void LoseWatch(string reason,bool display){
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Send,new Action(()=>{
            if(closed)return;
            if(editingWatch || (display && watcher.Phase!=WatchPhase.Off)){StopWatch();watchNotice=reason;return;}
            pendingWatch=null;watcher.Pause(reason);
        }));
    }
    IntPtr WatchHook(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled){
        if(msg==0x312 && wParam.ToInt32()==WatchKeyId && watchKey!=""){
            handled=true;
            if(!editingWatch && !privateWatch && !closed)SelectWatch(false);
        }
        return IntPtr.Zero;
    }
    void SetWatchKey(string next){
        if(hotkeyWindow==null)return;
        if(next==watchKey){
            if(next=="" && settings.WatchKey!=""){settings.WatchKey="";settings.Save();}
            return;
        }
        if(watchKey!="")UnregisterHotKey(hotkeyWindow.Handle,WatchKeyId);
        if(next!="" && !RegisterHotKey(hotkeyWindow.Handle,WatchKeyId,0x4006,next[0])){
            if(watchKey!="" && !RegisterHotKey(hotkeyWindow.Handle,WatchKeyId,0x4006,watchKey[0]))watchKey="";
            watchNotice="Phím đã dùng. Hãy chọn tổ hợp khác.";
            MessageBox.Show(this,watchNotice,"Cam · Phím tắt");return;
        }
        watchNotice="";watchKey=next;
        if(settings.WatchKey!=next){settings.WatchKey=next;settings.Save();}
    }
    void NotifyWatch(string message){
        if(!settings.Talk || calm || closed || privateWatch)return;
        pendingWatch=message;
        queuedGeneration=watcher.Generation;
        expires=Now+15;
        DeliverWatch();
    }
    void DeliverWatch(){
        if(!settings.Talk || calm || closed || privateWatch || queuedGeneration!=watcher.Generation || Now>=expires){
            pendingWatch=null;return;
        }
        if(open || menuOpen || pressing || wall!=Wall.Floor || bubble.Visibility==Visibility.Visible || script.Count>0)return;
        var message=pendingWatch;
        pendingWatch=null;
        Say(message,5,true);
    }
    void AddWatchMenu(){
        var menu=new MenuItem{Header="Canh màn hình"};
        ContextMenu.Items.Add(menu);
        var phase=watcher.Phase;
        Action<string> note=s=>menu.Items.Add(new MenuItem{Header=s,IsEnabled=false});
        if(watchNotice!="")note(watchNotice);
        if(!privateWatch){
            MenuLine(menu,phase==WatchPhase.Off?"Chọn vùng…":"Chọn lại…",()=>SelectWatch(false)).IsEnabled=!editingWatch;
            if(watcher.Rule!=null){
                note(watcher.Rule.Name+" · "+watcher.Rule.Period+" giây/lần");
                if(watcher.LastGood.HasValue)note("Mẫu hợp lệ · "+watcher.LastGood.Value.ToString("HH:mm:ss"));
            }
            note(editingWatch?"Đang chọn vùng":watcher.Status);
            if(!editingWatch){
                if(phase==WatchPhase.Running)MenuLine(menu,"Tạm dừng",()=>watcher.Pause("Em đã tạm dừng."));
                if(phase==WatchPhase.Paused)MenuLine(menu,"Tiếp tục",ResumeWatch);
                if(phase==WatchPhase.Reported)MenuLine(menu,"Canh lại",()=>SelectWatch(true));
            }
            if(phase!=WatchPhase.Off || editingWatch)MenuLine(menu,phase==WatchPhase.Reported?"Đóng":"Dừng",StopWatch);
        }
        var hot=new MenuItem{Header="Phím tắt · "+(watchKey==""?"Tắt":"Ctrl+Shift+"+watchKey)};
        MenuLine(hot,"Tắt",()=>SetWatchKey(""));
        foreach(string key in new[]{"S","W","J","K","U","Y"}){
            var chosen=key;
            MenuLine(hot,"Ctrl+Shift+"+key,()=>SetWatchKey(chosen));
        }
        menu.Items.Add(hot);
        var privacy=MenuLine(menu,"Riêng tư · khóa canh màn hình",()=>{
            privateWatch=!privateWatch;
            if(privateWatch)StopWatch();
        });
        privacy.IsCheckable=true;privacy.IsChecked=privateWatch;
    }
    void ClearWatchBubble(){
        if(watcher.Phase==WatchPhase.Reported && bubbleText.Text==watcher.Status){
            HideBubble();
            bubbleText.Text="";
        }
    }
    void StopWatch(){
        editSerial++;
        pendingWatch=null;editingWatch=false;watchNotice="";
        ClearWatchBubble();
        watcher.Stop();
        if(picker!=null)picker.Close();
        if(watchDialog!=null)watchDialog.Close();
        picker=null;watchDialog=null;
    }
    void ResumeWatch(){
        if(watcher.Phase!=WatchPhase.Paused || editingWatch || privateWatch)return;
        watcher.Start(watcher.Source,watcher.Rule);
    }
    async void SelectWatch(bool reuse){
        if(editingWatch || privateWatch || closed)return;
        editingWatch=true;
        bool resume=watcher.Phase==WatchPhase.Running;
        ClearWatchBubble();
        watcher.Pause("Đang sửa");pendingWatch=null;
        int serial=++editSerial;
        watchNotice="";
        try{
            await Task.Delay(180);
            if(serial!=editSerial)return;
            if(reuse)SetupWatch(watcher.Source,serial,resume);
            else ShowSelector(serial,resume);
        }catch(Exception){SelectionError(serial,resume);}
    }
    void SelectionError(int serial,bool resume){
        if(serial!=editSerial)return;
        watchNotice="Chọn trong một cửa sổ và một màn hình. Dời Cam ra ngoài.";
        if(picker!=null){var p=picker;picker=null;p.Close();}
        editingWatch=false;
        if(resume)ResumeWatch();
        MessageBox.Show(this,watchNotice,"Cam · Chưa chọn được vùng");
    }
    void ShowSelector(int serial,bool resume){
        var overlay=picker=new WatchPicker(()=>settings);
        overlay.Closed+=async (o,e)=>{
            if(serial!=editSerial || picker!=overlay)return;
            picker=null;
            if(overlay.Target==null){
                editingWatch=false;if(resume)ResumeWatch();return;
            }
            try{
                await Task.Delay(230);
                if(serial!=editSerial)return;
                WatchSource.DwmFlush();
                SetupWatch(overlay.Target,serial,resume);
            }catch(Exception){SelectionError(serial,resume);}
        };
        overlay.Show();
    }
    void SetupWatch(WatchSource source,int serial,bool resume){
        string error=source.Check();
        if(error!=""){
            editingWatch=false;
            if(resume)ResumeWatch();
            MessageBox.Show(this,error,"Cam · Chưa thể canh");return;
        }
        var panel=watchDialog=new WatchDialog(source,watcher.Rule??new WatchRule());
        panel.Closed+=(o,e)=>{
            if(serial!=editSerial)return;
            watchDialog=null;
            if(panel.Reselect){
                try{ShowSelector(serial,resume);}catch(Exception){SelectionError(serial,resume);}
                return;
            }
            editingWatch=false;
            if(panel.Selected!=null){
                watcher.Start(source,panel.Selected);
                if(settings.Talk && !calm && bubble.Visibility!=Visibility.Visible)Say("Cam đang canh nè!",2,true);
            }else if(resume)ResumeWatch();
        };
        panel.Show();
    }
}
}
