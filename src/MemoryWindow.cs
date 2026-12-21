using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;
using Forms=System.Windows.Forms;

namespace CamWidget {
public sealed partial class Cam {
    ActivityRecorder memory;
    MemoryWindow memoryWindow;
    IntPtr previousApp;
    void StartMemory(){
        memory=new ActivityRecorder(settings,focus,Desk.Foreground);
        memory.Start();
    }
    void AddMemoryMenu(){
        MenuLine(ContextMenu,"Cam nhớ gì?",OpenMemory);
        MenuLine(ContextMenu,"Nhớ hộ mình",()=>{OpenMemory();if(memoryWindow!=null)memoryWindow.Editor(null);});
        if(settings.Memory.Enabled){
            MenuLine(ContextMenu,settings.Memory.Paused?"Tiếp tục ghi":"Tạm dừng ghi",async ()=>{
                if(memory==null)return;
                var options=settings.Memory.Copy();options.Paused=!options.Paused;
                bool ok=await memory.Configure(options);
                if(!ok)OpenMemory();
                if(memoryWindow!=null)memoryWindow.UpdateState();
            });
        }
        ContextMenu.Items.Add(new Separator());
    }
    void OpenMemory(){
        if(memory==null)return;
        if(memoryWindow!=null){
            memory.PanelOpened();
            memoryWindow.WindowState=WindowState.Normal;
            memoryWindow.Activate();
            return;
        }
        memory.PanelOpened();
        var panel=new MemoryWindow(memory,previousApp);
        memoryWindow=panel;
        panel.Closed+=(o,e)=>{memoryWindow=null;lastInteraction=DateTime.UtcNow;};
        var bounds=Work();
        panel.Width=Math.Min(640,bounds.Width-12);panel.Height=Math.Min(690,bounds.Height-16);
        double left=petLeft-panel.Width-10;
        if(left<bounds.Left)left=petLeft+PetW+10;
        panel.Left=Math.Max(bounds.Left,Math.Min(bounds.Right-panel.Width,left));
        panel.Top=Math.Max(bounds.Top,Math.Min(bounds.Bottom-panel.Height,footY-panel.Height));
        panel.Show();panel.Activate();
    }
    void CloseMemory(){
        if(memoryWindow!=null)memoryWindow.Close();
        if(memory!=null)memory.Dispose();
    }
}

internal sealed partial class MemoryWindow : Window {
    readonly ActivityRecorder recorder;
    readonly IntPtr previous;
    readonly DockPanel layout=new DockPanel();
    readonly StackPanel page=new StackPanel();
    readonly ScrollViewer viewport=new ScrollViewer();
    readonly TextBlock state=LabelText("",12,false);
    readonly WrapPanel nav=new WrapPanel();
    readonly TextBox search=Input("");
    readonly Button pause;
    History data=new History();
    Activity selected;
    DateTime day=Clock.UtcNow.ToLocalTime().Date;
    bool week,disposed;
    int version;
    int tab;
    const string InkColor="#38251F",Light="#FFF9EF",Accent="#9A4021",Teal="#166451",Soft="#F2E7D9";
    static Brush ColorOf(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
    static TextBlock LabelText(string text,double size=14,bool bold=false,string color=InkColor){
        return new TextBlock{Text=text,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            TextWrapping=TextWrapping.Wrap,Foreground=ColorOf(color),Margin=new Thickness(3,4,3,4),VerticalAlignment=VerticalAlignment.Center};
    }
    static Button Btn(string label,Action run,bool primary=false){
        var b=new Button{Content=label,Padding=new Thickness(10,6,10,6),Margin=new Thickness(2,3,2,3),
            Background=ColorOf(primary?Teal:Soft),Foreground=ColorOf(primary?"#FFFFFF":InkColor),
            BorderThickness=new Thickness(0),FontSize=13,Cursor=Cursors.Hand,FontWeight=FontWeights.SemiBold};
        b.Click+=(o,e)=>run();return b;
    }
    static TextBox Input(string text,int max=512){
        return new TextBox{Text=text,MaxLength=max,Margin=new Thickness(2,4,2,5),FontSize=14,Padding=new Thickness(7,6,7,6),
            BorderBrush=ColorOf("#CBB7A3"),Background=Brushes.White,Foreground=ColorOf(InkColor)};
    }
    static WrapPanel Line(params UIElement[] elements){
        var p=new WrapPanel();
        foreach(var element in elements)p.Children.Add(element);
        return p;
    }
    static Border Card(UIElement content){
        return new Border{Background=Brushes.White,BorderBrush=ColorOf("#EADBCD"),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(9),Padding=new Thickness(10,7,10,8),Margin=new Thickness(2,4,2,4),Child=content};
    }
    void Add(UIElement item){page.Children.Add(item);}
    void Heading(string title){Add(LabelText(title,18,true));}
    void Note(string s){Add(LabelText(s,13,false,"#704E3F"));}
    void Clear(){
        version++;page.Children.Clear();viewport.ScrollToTop();UpdateState();
    }
    public MemoryWindow(ActivityRecorder engine,IntPtr prior){
        recorder=engine;previous=prior;
        Title="Cam nhớ gì?";Background=ColorOf(Light);FontFamily=new FontFamily("Segoe UI");
        Width=640;Height=690;MinWidth=400;MinHeight=350;
        WindowStartupLocation=WindowStartupLocation.Manual;
        layout.Margin=new Thickness(15,10,15,12);Content=layout;
        var header=new StackPanel();
        var statusLine=new DockPanel();
        pause=Btn("",async ()=>{
            var o=recorder.Options.Copy();o.Paused=!o.Paused;
            if(await Configure(o))Home(Math.Max(0,tab));
        });
        DockPanel.SetDock(pause,Dock.Right);
        statusLine.Children.Add(pause);statusLine.Children.Add(state);header.Children.Add(statusLine);
        header.Children.Add(nav);
        header.Children.Add(new Border{Height=1,Background=ColorOf("#DBBFA8"),Margin=new Thickness(2,6,2,8)});
        DockPanel.SetDock(header,Dock.Top);layout.Children.Add(header);
        viewport.Content=page;viewport.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        viewport.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
        layout.Children.Add(viewport);
        search.MaxLength=200;
        search.IsUndoEnabled=false;
        search.KeyDown+=(o,e)=>{if(e.Key==Key.Enter){e.Handled=true;SearchNow();}};
        PreviewKeyDown+=(o,e)=>{
            if(e.Key==Key.Escape){
                e.Handled=true;Close();
                if(previous!=IntPtr.Zero)Desk.SetForegroundWindow(previous);
            }
        };
        recorder.StatusChanged=()=>Dispatcher.BeginInvoke(new Action(UpdateState));
        Closed+=(o,e)=>{disposed=true;version++;recorder.StatusChanged=null;};
        if(recorder.Options.Asked)Home(0);else Welcome();
    }
    public void UpdateState(){
        if(disposed)return;
        var o=recorder.Options;
        state.Text=recorder.Error!=""?"Đã dừng · "+recorder.Error:!o.Enabled?"Ghi tự động đang tắt":o.Paused?"Đã tạm dừng ghi":
            "●  Đang ghi · "+(o.Titles?"Ứng dụng và tiêu đề được chọn":"Chỉ tên ứng dụng")+" · "+o.Days+" ngày";
        state.Foreground=ColorOf(recorder.Error!=""?Accent:Teal);
        pause.Visibility=o.Enabled && recorder.Error==""?Visibility.Visible:Visibility.Collapsed;
        pause.Content=o.Paused?"Tiếp tục ghi":"Tạm dừng ghi";
        nav.Children.Clear();
        string[] labels={"Tìm lại","Hôm nay","Làm tiếp"};
        for(int i=0;i<labels.Length;i++){int index=i;nav.Children.Add(Btn(labels[i],()=>Home(index),tab==index));}
        nav.Children.Add(Btn("Nhớ hộ mình",()=>Editor(null)));
        nav.Children.Add(Btn("Cài đặt",()=>Options(false)));
        if(recorder.Error!="")nav.Children.Add(Btn("Thử lại",async ()=>{
            if(await Configure(recorder.Options.Copy()))Home(Math.Max(0,tab));
        }));
    }
    async Task<bool> Configure(MemoryOptions options){
        layout.IsEnabled=false;
        bool ok=await recorder.Configure(options);
        layout.IsEnabled=true;UpdateState();return ok;
    }
    void Welcome(){
        tab=-1;Clear();
        Heading("Em muốn Cam nhớ những gì?");
        Note("Lịch sử nằm trên máy này. Mặc định giữ 30 ngày. Em có thể lưu thủ công bất cứ lúc nào.");
        Add(Btn("Chỉ ghi thời gian dùng ứng dụng",async ()=>{
            var o=recorder.Options.Copy();o.Enabled=true;o.Titles=false;o.Paused=false;
            if(await Configure(o))Home(0);
        },true));
        Add(Btn("Cho phép thêm tiêu đề ở ứng dụng đã chọn",()=>Options(true)));
        Add(Btn("Để sau",async ()=>{if(await Configure(recorder.Options.Copy()))Home(0);}));
    }
    void Home(int index){
        if(disposed)return;
        tab=index;selected=null;Clear();
        if(tab==0){
            var form=new DockPanel();
            var find=Btn("Tìm",SearchNow,true);DockPanel.SetDock(find,Dock.Right);
            form.Children.Add(find);
            var parent=search.Parent as Panel;if(parent!=null)parent.Children.Remove(search);
            form.Children.Add(search);Add(form);
            Dispatcher.BeginInvoke(new Action(()=>{if(!disposed && search.IsVisible)search.Focus();}),DispatcherPriority.Input);
            SearchNow();
        }else if(tab==1)Today();
        else Resume();
    }
    async void Fetch(DateTime start,DateTime end,bool pins,Action<History> show){
        int request=++version;
        var wait=LabelText("Đang đọc…",12);Add(wait);
        var h=await recorder.Read(start,end,pins);
        if(disposed || request!=version)return;
        page.Children.Remove(wait);UpdateState();
        if(h==null){Note("Cam gặp lỗi đọc lịch sử. Chọn Thử lại.");return;}
        data=h;show(h);
    }
    void All(Action<History> show){Fetch(recorder.Options.Cutoff,Clock.UtcNow.AddDays(1),true,show);}
    void Paged<T>(IList<T> rows,Action<T> draw,int start=0){
        int last=Math.Min(start+35,rows.Count);
        for(int i=start;i<last;i++)draw(rows[i]);
        if(last<rows.Count){
            Button more=null;
            more=Btn("Xem thêm · còn "+(rows.Count-last),()=>{page.Children.Remove(more);Paged(rows,draw,last);});
            Add(more);
        }
    }
    void SearchNow(){
        if(tab!=0)return;
        while(page.Children.Count>1)page.Children.RemoveAt(1);
        var q=MemoryQuery.Parse(search.Text,Clock.UtcNow,recorder.Options.Days);
        if(q.Period!="")Add(Line(LabelText(q.Period.Trim(),13,true,Teal),Btn("Bỏ mốc thời gian",()=>{search.Text=q.Words;SearchNow();})));
        else if(search.Text==""){
            Note("Tìm theo tên, ứng dụng hoặc thời gian");
            var examples=new WrapPanel();
            foreach(var text in new[]{"dong co toi qua","Word hôm qua","14h–16h","tuần trước mình dùng VS Code bao lâu"}){
                string value=text;examples.Children.Add(Btn(text,()=>{search.Text=value;SearchNow();}));
            }
            Add(examples);
        }
        viewport.ScrollToTop();
        Fetch(q.From,q.ReadEnd,q.Period=="",h=>{
            var matches=q.Search(h);
            var rows=matches.Where(x=>x.Row!=null).Select(x=>x.Row).OrderBy(x=>x.Start).ToList();
            if(matches.Count==0){
                var slice=q.Slice(h.Rows).ToList();
                Note(slice.Count==0 && !h.Marks.Any(m=>q.Includes(m.At))?"Cam chưa ghi khoảng này":
                    slice.Any(v=>!v.Away) && slice.All(v=>v.Title=="") && q.Words!=""?"Cam chỉ ghi tên ứng dụng · Chưa tìm thấy từ khóa":"Chưa tìm thấy từ khóa");
                return;
            }
            if(rows.Count>0){
                Heading((q.Total?q.Words+" · ":"")+MemoryQuery.Duration(rows.Sum(v=>v.Seconds))+" trong "+rows.Count+" lượt");
                Note(MemoryQuery.Range(rows.First().Start,rows.Last().End));
            }
            if(q.Total)Bars(rows);
            Paged(matches,m=>{
                if(m.Row!=null)Visit(m.Row,m.Reason);
                else MarkCard(m.Mark);
            });
        });
    }
    void Today(){
        var d=new DatePicker{SelectedDate=day,Width=142,Margin=new Thickness(3,6,5,2)};
        d.SelectedDateChanged+=(o,e)=>{if(d.SelectedDate.HasValue){day=d.SelectedDate.Value.Date;Home(1);}};
        Add(Line(d,Btn("Ngày",()=>{week=false;Home(1);},!week),Btn("Tuần",()=>{week=true;Home(1);},week),
            Btn("Phiên hẹn giờ",TimerList),Btn("Về hôm nay",()=>{day=Clock.UtcNow.ToLocalTime().Date;week=false;Home(1);})));
        var start=week?MemoryQuery.Monday(day):day;
        var q=new MemoryQuery{From=start.ToUniversalTime(),To=start.AddDays(week?7:1).ToUniversalTime()};
        if(week)Note(start.ToString("dd/MM")+" – "+start.AddDays(6).ToString("dd/MM/yyyy"));
        Fetch(q.From,q.To,false,h=>{
            var list=q.Slice(h.Rows).ToList();
            Report(list,false);
            var visible=new HashSet<string>(list.Select(x=>x.Id));
            Paged(h.Marks.Where(x=>!visible.Contains(x.Visit)).ToList(),m=>MarkCard(m));
            TimelineView(list);
        });
    }
    void Report(List<Activity> list,bool timer){
        if(list.Count==0){Note("Cam chưa ghi khoảng này");return;}
        Heading((timer?"Dùng máy trong phiên · ":"Hoạt động · ")+MemoryQuery.Duration(timer?MemoryQuery.WorkSeconds(list):list.Where(v=>!v.Away).Sum(v=>v.Seconds)));
        var scope=timer?list.Where(x=>x.Phase=="Work").ToList():list;
        Note("Vắng "+MemoryQuery.Duration(scope.Where(v=>v.Away).Sum(v=>v.Seconds))+"   ·   "+MemoryQuery.Switches(scope)+" lần chuyển ứng dụng");
        Bars(scope);
    }
    void Bars(List<Activity> list){
        var groups=list.Where(r=>!r.Away).GroupBy(v=>v.App).OrderByDescending(g=>g.Sum(r=>r.Seconds)).ToList();
        if(groups.Count==0)return;
        var max=groups.First().Sum(r=>r.Seconds);
        foreach(var group in groups){
            var app=group.Key;
            var items=group.ToList();
            var seconds=items.Sum(v=>v.Seconds);
            var bar=new StackPanel();
            bar.Children.Add(LabelText(app+"  ·  "+MemoryQuery.Duration(seconds)+"  ·  "+items.Count+" lượt",13,true));
            bar.Children.Add(new Border{Height=6,Width=Math.Max(2,300*seconds/max),HorizontalAlignment=HorizontalAlignment.Left,
                Background=ColorOf(Teal),CornerRadius=new CornerRadius(3)});
            var button=Btn("",()=>{Clear();Back();Heading(app+" · "+MemoryQuery.Duration(seconds));TimelineView(items);});
            button.HorizontalContentAlignment=HorizontalAlignment.Left;button.Content=bar;Add(button);
        }
    }
    void Back(){Add(Line(Btn("‹ Quay lại",()=>Home(Math.Max(tab,0)))));}
    void TimelineView(List<Activity> list){
        if(list.Count==0)return;
        Heading("Dòng thời gian");
        Paged(list,r=>Visit(r,""));
    }
    void Visit(Activity r,string why){
        var stack=new StackPanel();
        var title=Btn("",()=>Detail(r));title.Background=Brushes.White;title.HorizontalContentAlignment=HorizontalAlignment.Left;
        title.Padding=new Thickness(0);title.Content=LabelText(r.Caption,14,true,Teal);
        stack.Children.Add(title);
        string phase=r.Phase=="Work"?" · Tập trung":r.Phase=="Break"?" · Nghỉ":r.Phase=="Paused"?" · Tạm dừng":"";
        stack.Children.Add(LabelText(MemoryQuery.Range(r.Start,r.End)+"  ·  "+MemoryQuery.Duration(r.Seconds)+phase+(why==""?"":"  ·  "+why),12));
        foreach(var mark in data.Marks.Where(m=>m.Visit==r.Id)){
            var item=mark;
            var attached=Btn("",()=>Detail(r));
            attached.HorizontalContentAlignment=HorizontalAlignment.Left;
            attached.Content=LabelText((item.Pinned?"★ ":"")+item.Label+" · "+item.Target,13);
            stack.Children.Add(attached);
        }
        var actions=Line(Btn("Xem cả phiên",()=>SessionAt(r)));
        if(!r.Away)actions.Children.Add(Btn("Gắn tệp",()=>{selected=r;Editor("Tệp");}));
        if(r.Title!="")actions.Children.Add(Btn("Sao chép tên",()=>CopyText(r.Title)));
        actions.Children.Add(Btn("Quên mục này",()=>Forget(r)));
        stack.Children.Add(actions);Add(Card(stack));
    }
    void Detail(Activity r){
        selected=r;Clear();Back();Heading(r.Caption);
        All(h=>{
            int i=h.Rows.FindIndex(x=>x.Id==r.Id);
            if(i<0){Note("Lượt đã hết hạn");return;}
            var actual=h.Rows[i];selected=actual;
            Visit(actual,"Đã chọn");
            foreach(var m in h.Marks.Where(x=>x.Visit==r.Id))MarkCard(m);
            if(i>0){Heading("Ngay trước");Visit(h.Rows[i-1],"");}
            if(i+1<h.Rows.Count){Heading("Ngay sau");Visit(h.Rows[i+1],"");}
        });
    }

    void TimerList(){
        Clear();Back();Heading("Phiên hẹn giờ");
        All(h=>{
            var bySession=h.Rows.Where(v=>v.Session!="").ToLookup(v=>v.Session);
            var events=h.Events.ToLookup(e=>e.Session);
            var ids=events.Select(g=>g.Key).Union(bySession.Select(g=>g.Key))
                .OrderByDescending(id=>events[id].Select(e=>e.At).Concat(bySession[id].Select(v=>v.Start)).Min()).ToList();
            if(ids.Count==0)Note("Chưa có phiên được ghi");
            Paged(ids,id=>{
                var rows=bySession[id].ToList();
                var ev=events[id].FirstOrDefault();
                var label=MemoryQuery.Local(ev==null?rows[0].Start:ev.At)+(ev==null?"":" · "+ev.Minutes+" phút");
                Add(Btn(label+" · Đã dùng "+MemoryQuery.Duration(MemoryQuery.WorkSeconds(rows)),()=>ShowSession(id,rows)));
            });
        });
    }
    void SessionAt(Activity anchor){
        Clear();
        All(h=>ShowSession(anchor.Session,MemoryQuery.SessionRows(h.Rows,anchor)));
    }
    internal static string EventLabel(MemoryEvent entry){
        string action=entry.Action=="Nghỉ"?"Nghỉ 5 phút":entry.Action;
        return entry.At.ToLocalTime().ToString("HH:mm")+" "+action;
    }
    void ShowSession(string id,List<Activity> rows){
        Clear();Back();
        var events=data.Events.Where(x=>x.Session==id).ToList();
        Heading(id==""?"Phiên tự do":"Phiên hẹn giờ"+(events.Count==0?"":" · "+events[0].Minutes+" phút"));
        if(rows.Count>0)Note(MemoryQuery.Range(rows.First().Start,rows.Last().End));
        if(events.Count>0)Note(string.Join("   ·   ",events.Select(EventLabel)));
        Report(rows,id!="");
        var visits=new HashSet<string>(rows.Select(v=>v.Id));
        var marks=data.Marks.Where(m=>visits.Contains(m.Visit) || (id!="" && m.Session==id)).ToList();
        if(marks.Count>0)SavedItems(marks);
        TimelineView(rows);
    }
    void Resume(){
        Heading("Làm tiếp");
        All(h=>{
            var last=h.Rows.LastOrDefault(v=>!v.Away);
            var top=Line(Btn("Chọn phiên hẹn giờ",TimerList));
            if(last!=null)top.Children.Insert(0,Btn("Phiên gần nhất · "+MemoryQuery.Local(last.Start),()=>SessionAt(last),true));
            Add(top);
            var groups=new List<Activity>();
            Activity next=null;
            foreach(var row in h.Rows.AsEnumerable().Reverse().Where(v=>!v.Away)){
                if(row.Session=="" && (next==null || next.Session!="" || next.Block!=row.Block || (next.Start-row.End).TotalMinutes>=15))groups.Add(row);
                next=row;
            }
            if(groups.Count>0){
                Add(Btn("Các phiên tự do · "+groups.Count,()=>{
                    Clear();Back();Paged(groups,r=>Add(Btn(MemoryQuery.Local(r.End)+" · "+r.App,()=>SessionAt(r))));
                }));
            }
            if(h.Marks.Count==0)Note("Chọn Nhớ hộ mình để lưu tài liệu, liên kết hoặc ghi chú.");
            else SavedItems(h.Marks);
        });
    }
    void SavedItems(List<Marker> items){
        Heading("Mốc đã lưu");
        var choices=new Dictionary<Marker,CheckBox>();
        var feedback=LabelText("",13);
        feedback.Visibility=Visibility.Collapsed;
        var go=Btn("Mở các mục đã chọn",()=>{
            var selectedMarks=choices.Where(x=>x.Value.IsChecked==true).Select(x=>x.Key).ToArray();
            var reports=new List<string>();
            foreach(var m in selectedMarks)reports.Add(m.Label+" · "+Launch(m));
            feedback.Visibility=Visibility.Visible;
            feedback.Text=reports.Count==0?"Hãy tích chọn từng mục muốn mở.":string.Join("\n",reports);
        });
        Add(Line(go));Add(feedback);
        Paged(items,m=>{
            CheckBox box=null;
            if(SafeTarget.Valid(m)){
                box=new CheckBox{Content="Chọn để mở",Margin=new Thickness(4,6,4,4)};
                choices[m]=box;
            }
            MarkCard(m,box);
        });
    }
}
}
