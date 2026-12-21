using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Collections.Generic;
using System.Diagnostics;
using Forms=System.Windows.Forms;

namespace CamWidget {
internal sealed partial class MemoryWindow {
    void Options(bool first){
        Clear();Back();Heading("Em muốn Cam nhớ những gì?");
        var options=recorder.Options.Copy();
        var mode=new ComboBox{ItemsSource=new[]{"Tắt ghi tự động","Chỉ ghi thời gian dùng ứng dụng","Cho phép thêm tiêu đề ở ứng dụng đã chọn"},
            SelectedIndex=first?2:!options.Enabled?0:options.Titles?2:1,Padding=new Thickness(7)};
        Add(mode);
        Note("Cho phép tiêu đề · tích riêng từng ứng dụng. Trình duyệt chỉ lưu tên.");
        var editors=new Dictionary<string,CheckBox>();
        var chips=new WrapPanel();
        foreach(var key in Sample.Editors.Split(',')){
            string label;
            if(!Sample.Names.TryGetValue(key,out label))label=key;
            var cb=new CheckBox{Content=label,Margin=new Thickness(5),IsChecked=options.Listed(options.Allow,key,label)};
            editors[key]=cb;chips.Children.Add(cb);
        }
        mode.SelectionChanged+=(o,e)=>chips.IsEnabled=mode.SelectedIndex==2;
        chips.IsEnabled=mode.SelectedIndex==2;
        Add(chips);
        Note("Bỏ qua hoàn toàn · nhập tên tiến trình cách nhau bằng dấu phẩy, ví dụ msedge, winword.exe");
        var exclude=Input(options.Exclude,2048);Add(exclude);
        var idle=Input(options.Idle.ToString(),3);idle.Width=56;
        var days=new ComboBox{ItemsSource=new[]{7,30,90},SelectedItem=options.Days,Width=69,VerticalAlignment=VerticalAlignment.Center};
        Add(Line(LabelText("Vắng sau"),idle,LabelText("phút     Giữ"),days,LabelText("ngày")));
        Note("Mốc ghim được giữ sau khi lịch sử hết hạn. Cam đo thời gian ứng dụng phía trước và lưu trên máy này.");
        var message=LabelText("",13,true,Accent);
        Add(Btn("Lưu tùy chọn",async ()=>{
            int n;
            if(!int.TryParse(idle.Text,out n) || n<1 || n>120){message.Text="Chọn từ 1 đến 120 phút.";return;}
            if(mode.SelectedIndex==2 && !editors.Values.Any(x=>x.IsChecked==true)){message.Text="Chọn ít nhất một ứng dụng để lưu tiêu đề.";return;}
            if((int)days.SelectedItem<recorder.Options.Days && !Confirm("Rút ngắn lịch sử còn "+days.SelectedItem+" ngày? Các lượt và mốc ngoài hạn sẽ bị xóa. Mốc ghim được tách và giữ lại."))return;
            options.Idle=n;options.Days=(int)days.SelectedItem;options.Exclude=exclude.Text;
            options.Titles=mode.SelectedIndex==2;options.Enabled=mode.SelectedIndex>0;
            if(!options.Enabled || !recorder.Options.Enabled)options.Paused=false;
            options.Allow=string.Join(",",editors.Where(x=>x.Value.IsChecked==true).Select(x=>x.Key));
            if(await Configure(options))Home(0);
        },true));
        Add(message);
        Heading("Xóa lịch sử");
        var start=new DatePicker{SelectedDate=day,Width=134};
        var end=new DatePicker{SelectedDate=day,Width=134};
        var left=Input("00:00",5);left.Width=65;
        var right=Input("00:00",5);right.Width=65;
        end.SelectedDate=day.AddDays(1);
        Add(Line(LabelText("Từ"),start,left,LabelText("đến"),end,right));
        Add(Line(Btn("Xóa theo khoảng",()=>{
            TimeSpan a,b;
            if(!start.SelectedDate.HasValue || !end.SelectedDate.HasValue ||
                !TimeSpan.TryParseExact(left.Text,@"hh\:mm",null,out a) || !TimeSpan.TryParseExact(right.Text,@"hh\:mm",null,out b)
                || a.TotalHours>=24 || b.TotalHours>=24){message.Text="Chọn đủ ngày và giờ HH:mm.";return;}
            DateTime from=(start.SelectedDate.Value.Date+a).ToUniversalTime();
            DateTime to=(end.SelectedDate.Value.Date+b).ToUniversalTime();
            if(from>=to){message.Text="Giờ kết thúc phải sau giờ bắt đầu.";return;}
            Erase(from,to,false);
        }),Btn("Xóa tất cả",()=>Erase(DateTime.MinValue,DateTime.MaxValue,true))));
    }
    bool Confirm(string msg){
        return MessageBox.Show(this,msg,"Xác nhận · Cam nhớ gì?",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    }
    async void Change(Action<MemoryStore> update,bool deleting,int destination){
        layout.IsEnabled=false;version++;
        bool ok=await recorder.Change(update,deleting);
        if(disposed)return;
        layout.IsEnabled=true;
        if(!ok){UpdateState();Note("Thao tác chưa hoàn tất. Kiểm tra dung lượng và quyền ghi, rồi thử lại.");return;}
        data=new History();selected=null;
        if(deleting)search.Clear();
        Home(destination);
    }
    void Erase(DateTime from,DateTime to,bool all){
        string scope=all?"toàn bộ lịch sử":MemoryQuery.Range(from,to)+" (đến trước giờ kết thúc)";
        if(Confirm("Xóa "+scope+"?\nGồm thời gian, tiêu đề, sự kiện hẹn giờ, các mốc trong khoảng và mốc gắn với lượt bị xóa, kể cả mốc ghim.\nTệp gốc vẫn ở trên máy."))
            Change(db=>db.Erase(from,to),true,0);
    }
    void Forget(Activity visit){
        var original=data.Rows.FirstOrDefault(x=>x.Id==visit.Id)??visit;
        int count=data.Marks.Count(m=>m.Visit==visit.Id && m.Pinned);
        if(Confirm("Quên cả lượt "+original.App+" · "+MemoryQuery.Range(original.Start,original.End)+" và tất cả mốc gắn với lượt, gồm "+count+" mốc ghim?"))
            Change(db=>db.ForgetVisit(visit.Id),true,0);
    }
    void CopyText(string text){
        try{Clipboard.SetText(text);}catch(Exception){Note("Chưa sao chép được. Thử lại nhé.");}
    }
    static string Launch(Marker m){
        return SafeTarget.Open(m,path=>Process.Start(new ProcessStartInfo{FileName=path,UseShellExecute=true,Verb="open"}));
    }
    void MarkCard(Marker m,CheckBox choose=null){
        var card=new StackPanel();
        if(choose!=null)card.Children.Add(choose);
        card.Children.Add(LabelText((m.Pinned?"★  ":"")+m.Label,15,true,Teal));
        card.Children.Add(LabelText(m.Kind+" · "+MemoryQuery.Local(m.At),12));
        card.Children.Add(LabelText(m.Target,13));
        var buttons=new WrapPanel();
        var reply=LabelText("",12);
        if(m.Kind=="Ghi chú")buttons.Children.Add(Btn("Sao chép",()=>CopyText(m.Target)));
        else if(SafeTarget.Exists(m))buttons.Children.Add(Btn(m.Kind=="Web"?"Mở liên kết":m.Kind=="Tệp"?"Mở tệp":"Mở thư mục",()=>reply.Text=Launch(m),true));
        else if(m.Kind=="Tệp" || m.Kind=="Thư mục")buttons.Children.Add(Btn("Chọn lại vị trí",()=>Editor(m.Kind,m)));
        var row=data.Rows.FirstOrDefault(x=>x.Id==m.Visit);
        if(row!=null)buttons.Children.Add(Btn("Xem cả phiên",()=>SessionAt(row)));
        else if(m.Visit!="")buttons.Children.Add(Btn("Xem lượt",()=>{Clear();All(h=>{var v=h.Rows.FirstOrDefault(x=>x.Id==m.Visit);if(v!=null)Detail(v);else Home(2);});}));
        buttons.Children.Add(Btn(m.Pinned?"Bỏ ghim":"Ghim",()=>{
            var updated=m.Copy();updated.Pinned=!m.Pinned;
            Change(db=>{db.Save(updated);db.Purge(recorder.Options.Cutoff);},false,2);
        }));
        buttons.Children.Add(Btn("Đổi tên",()=>Editor(null,m)));
        buttons.Children.Add(Btn("Xóa",()=>{
            if(Confirm("Xóa "+(m.Pinned?"mốc ghim ":"mốc ")+m.Label+" khỏi Cam? Tệp gốc vẫn ở trên máy."))
                Change(db=>db.ForgetMark(m.Id),true,2);
        }));
        card.Children.Add(buttons);card.Children.Add(reply);Add(Card(card));
    }
    string PickPath(string type){
        if(type=="Thư mục"){
            using(var dlg=new Forms.FolderBrowserDialog{Description="Chọn thư mục để Cam nhớ",ShowNewFolderButton=false}){
                return dlg.ShowDialog()==Forms.DialogResult.OK?dlg.SelectedPath:null;
            }
        }
        var picker=new Microsoft.Win32.OpenFileDialog{CheckFileExists=true,Multiselect=false,DereferenceLinks=false,
            DefaultExt=".txt",Filter="Tài liệu và ảnh|*.docx;*.xlsx;*.pptx;*.pdf;*.txt;*.md;*.rtf;*.csv;*.tsv;*.odt;*.ods;*.odp;*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif;*.tif;*.tiff"};
        return picker.ShowDialog(this)==true?picker.FileName:null;
    }
    public void Editor(string initial,Marker source=null){
        Clear();Back();Heading(source==null?"Nhớ hộ mình":initial==null?"Đổi tên mốc":"Chọn lại vị trí");
        All(h=>{
            var item=source==null?new Marker():source.Copy();
            var visits=h.Rows.Where(r=>!r.Away).Reverse().ToList();
            var type=new ComboBox{ItemsSource=new[]{"Ghi chú","Web","Tệp","Thư mục"},SelectedItem=initial??(source==null?"Ghi chú":item.Kind),
                IsEnabled=source==null,Padding=new Thickness(8)};
            Add(type);
            var path=Input(item.Target,2048);path.TextWrapping=TextWrapping.Wrap;path.MaxHeight=94;
            path.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            var label=Input(item.Label,160);
            var help=LabelText("",13);
            var message=LabelText("",13,true,Accent);
            var pick=Btn("Chọn vị trí…",()=>{
                string value=PickPath((string)type.SelectedItem);
                if(value==null)return;
                path.Text=value;
                if(label.Text=="")label.Text=Path.GetFileName(value);
            });
            Action field=delegate{
                bool file=type.SelectedIndex>=2;
                help.Text=file?"Đích do em chọn":type.SelectedIndex==0?"Ghi chú ngắn":"Dán liên kết http hoặc https";
                pick.Visibility=file && (source==null || initial!=null)?Visibility.Visible:Visibility.Collapsed;
                path.IsReadOnly=file || source!=null;
            };
            type.SelectionChanged+=(o,e)=>{path.Clear();label.Clear();field();};field();
            Add(help);Add(path);Add(pick);Note("Tên hiển thị");Add(label);
            var target=new ComboBox{Padding=new Thickness(7),MaxDropDownHeight=240};
            target.ItemsPanel=new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
            VirtualizingStackPanel.SetIsVirtualizing(target,true);
            ScrollViewer.SetCanContentScroll(target,true);
            var choices=new List<string>{"Mốc độc lập · không gắn lượt"};
            var preferred=source!=null?source.Visit:selected==null?(visits.Count>0?visits[0].Id:""):selected.Id;
            int index=0;
            foreach(var r in visits){
                choices.Add(MemoryQuery.Local(r.Start)+"  ·  "+r.Caption);
                if(r.Id==preferred)index=choices.Count-1;
            }
            target.ItemsSource=choices;
            target.SelectedIndex=index;
            Note("Gắn vào lượt");Add(target);
            var pin=new CheckBox{Content="Ghim mốc này",IsChecked=item.Pinned,Margin=new Thickness(3,12,3,10)};Add(pin);
            Add(message);
            Add(Line(Btn("Lưu mốc",()=>{
                item.Kind=(string)type.SelectedItem;item.Target=path.Text.Trim();
                if(item.Target.Length==0){message.Text="Hãy thêm nội dung trước khi lưu.";return;}
                if(item.Kind!="Ghi chú" && (source==null || initial!=null) && !SafeTarget.Exists(item)){message.Text="Chọn tài liệu, thư mục có sẵn hoặc liên kết HTTP(S) hợp lệ.";return;}
                item.Label=label.Text.Trim();
                if(item.Label=="")item.Label=item.Target.Substring(0,Math.Min(64,item.Target.Length));
                item.Pinned=pin.IsChecked==true;
                if(source==null)item.At=Clock.UtcNow;
                var v=target.SelectedIndex>0?visits[target.SelectedIndex-1]:null;
                item.Visit=v==null?"":v.Id;item.Session=v==null?"":v.Session;
                Change(db=>db.Save(item),false,2);
            },true),Btn("Hủy",()=>Home(Math.Max(0,tab)))));
        });
    }
}
}
