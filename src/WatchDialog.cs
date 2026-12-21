using System;
using System.Linq;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Input;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using PixelFormat=System.Drawing.Imaging.PixelFormat;
using Forms=System.Windows.Forms;

namespace CamWidget {
internal sealed partial class WatchDialog : Window {
    readonly WatchSource source;
    readonly StackPanel body=new StackPanel();
    readonly StackPanel fields=new StackPanel();
    readonly TextBlock summary=Label("");
    readonly TextBlock status=Label("");
    readonly Image preview=new Image{Stretch=Stretch.Uniform,MaxHeight=168};
    readonly ComboBox mode=Choice("Yên sau khi có thay đổi","Hình ảnh thay đổi","Chữ xuất hiện hoặc biến mất","Chuyển sang màu đích","Số qua ngưỡng");
    readonly ComboBox period=Choice("1 giây","2 giây","3 giây");
    readonly ComboBox sensitivity=Choice("Nhạy · 2%","Vừa · 5%","Ít nhạy · 10%");
    readonly ComboBox textMode=Choice("Xuất hiện","Biến mất");
    readonly ComboBox direction=Choice("Tăng đến","Giảm đến");
    readonly ComboBox separator=Choice("Tự nhận · bỏ số mơ hồ","Thập phân bằng dấu phẩy","Thập phân bằng dấu chấm");
    readonly TextBox phrase=Field(100),anchor=Field(80),seconds=Field(4),color=Field(7),number=Field(22),unit=Field(8);
    readonly Border swatch=new Border{Height=20,Margin=new Thickness(3)};
    readonly CheckBox whole=new CheckBox{Content="Khớp trọn dòng",Margin=new Thickness(3,6,3,4)};
    readonly Button start=ButtonFor("Bắt đầu",true);
    readonly Button read=ButtonFor("Xem và đọc thử",false);
    readonly CancellationTokenSource cancel=new CancellationTokenSource();
    readonly string missing=WatchPixels.Missing();
    int[] reference;
    byte[] raw;
    bool closed;
    public bool Reselect {get;private set;}
    public WatchRule Selected {get;private set;}
    static Brush Paint(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
    static TextBlock Label(string text){
        return new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(3,5,3,5),Foreground=Paint("#49332A")};
    }
    static ComboBox Choice(params string[] labels){
        var box=new ComboBox{Padding=new Thickness(6),Margin=new Thickness(3)};
        foreach(var label in labels)box.Items.Add(new ComboBoxItem{Content=label});
        box.SelectedIndex=0;return box;
    }
    static TextBox Field(int length){
        return new TextBox{MaxLength=length,Padding=new Thickness(6),Margin=new Thickness(3),IsUndoEnabled=false};
    }
    static Button ButtonFor(string title,bool primary){
        return new Button{Content=title,Padding=new Thickness(10,7,10,7),Margin=new Thickness(3),
            FontWeight=FontWeights.SemiBold,BorderThickness=new Thickness(0),Cursor=Cursors.Hand,
            Background=Paint(primary?"#166451":"#F2E7D9"),Foreground=primary?Brushes.White:Paint("#38251F")};
    }
    internal WatchDialog(WatchSource source,WatchRule previous){
        this.source=source;
        Title="Cam · Canh màn hình";Width=375;SizeToContent=SizeToContent.Height;
        Background=Paint("#FFF9EF");FontFamily=new FontFamily("Segoe UI");FontSize=14;
        ResizeMode=ResizeMode.NoResize;Topmost=true;ShowInTaskbar=false;
        Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(13)};
        var a=source.Area;
        var title=Label("Canh vùng "+a.Width+" × "+a.Height+" px");
        title.FontSize=19;title.FontWeight=FontWeights.SemiBold;
        body.Children.Add(title);body.Children.Add(mode);body.Children.Add(fields);
        body.Children.Add(Label("Kiểm tra mỗi"));body.Children.Add(period);
        body.Children.Add(summary);body.Children.Add(Label("Giữ vùng hiện trên màn hình. Nếu bị che, Cam sẽ tạm dừng."));
        var retry=ButtonFor("Chọn lại vùng",false);
        var line=new WrapPanel();
        line.Children.Add(read);line.Children.Add(retry);body.Children.Add(line);
        body.Children.Add(preview);body.Children.Add(status);
        var actions=new WrapPanel();
        actions.Children.Add(start);
        var stop=ButtonFor("Hủy",false);actions.Children.Add(stop);body.Children.Add(actions);
        seconds.Text=previous.Silence.ToString();color.Text="#"+previous.Color.ToString("X6");
        phrase.Text=previous.Phrase;anchor.Text=previous.Anchor;whole.IsChecked=previous.Whole;
        unit.Text=previous.Unit;number.Text=previous.Threshold.ToString(CultureInfo.InvariantCulture);
        separator.SelectedIndex=previous.Separator==","?1:previous.Separator=="."?2:0;
        if(separator.SelectedIndex==1)number.Text=number.Text.Replace('.',',');
        textMode.SelectedIndex=direction.SelectedIndex=previous.Reverse?1:0;
        period.SelectedIndex=previous.Period-1;
        sensitivity.SelectedIndex=previous.Sensitivity==2?0:previous.Sensitivity==10?2:1;
        if(missing!=""){
            foreach(int i in new[]{2,4})((ComboBoxItem)mode.Items[i]).IsEnabled=false;
            body.Children.Add(Label(missing));
        }
        mode.SelectedIndex=previous.UsesOcr && missing!=""?0:(int)previous.Kind;
        mode.SelectionChanged+=(o,e)=>LayoutFields();
        foreach(var input in new[]{seconds,color,phrase,anchor,unit,number})input.TextChanged+=(o,e)=>RefreshSummary();
        foreach(var box in new[]{period,sensitivity,textMode,direction,separator})box.SelectionChanged+=(o,e)=>RefreshSummary();
        LayoutFields();
        preview.MouseLeftButtonDown+=(o,e)=>{
            if(mode.SelectedIndex!=3 || raw==null)return;
            var point=e.GetPosition(preview);
            int x=(int)(point.X*a.Width/preview.ActualWidth),y=(int)(point.Y*a.Height/preview.ActualHeight);
            if(x<0 || x>=a.Width || y<0 || y>=a.Height)return;
            color.Text="#"+(BitConverter.ToInt32(raw,4*(y*a.Width+x))&0xffffff).ToString("X6");
        };
        read.Click+=(o,e)=>ReadOnce();
        retry.Click+=(o,e)=>{Reselect=true;Close();};
        start.Click+=(o,e)=>{
            var rule=Parse(true);
            if(rule==null)return;
            Selected=rule;Close();
        };
        stop.Click+=(o,e)=>Close();
        KeyDown+=(o,e)=>{if(e.Key==Key.Escape)Close();};
        Closed+=(o,e)=>{closed=true;cancel.Cancel();cancel.Dispose();ClearPreview();phrase.Clear();anchor.Clear();color.Clear();status.Text="";};
        Loaded+=(o,e)=>Position();
    }
    void Position(){
        using(new PixelScope()){
            var area=source.Area;
            var work=Forms.Screen.FromRectangle(area).WorkingArea;
            var matrix=PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice;
            MaxHeight=Math.Min(765,(work.Height-24)/matrix.M22);
            int width=(int)(ActualWidth*matrix.M11);
            int left=area.Right+width+14<work.Right?area.Right+10:Math.Max(work.Left,area.Left-width-10);
            int top=Math.Max(work.Top,Math.Min(area.Top,work.Bottom-(int)(MaxHeight*matrix.M22)));
            SetWindowPos(new WindowInteropHelper(this).Handle,IntPtr.Zero,left,top,0,0,0x15);
        }
    }
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
    void LayoutFields(){
        ClearPreview();status.Text="";fields.Children.Clear();
        Action<string,Control> add=(text,control)=>{fields.Children.Add(Label(text));fields.Children.Add(control);};
        switch((WatchKind)mode.SelectedIndex){
            case WatchKind.Quiet:add("Yên bao nhiêu giây? Tránh đồng hồ và con trỏ nhấp nháy.",seconds);break;
            case WatchKind.Image:add("Diện tích đổi tối thiểu",sensitivity);break;
            case WatchKind.Color:
                add("Nhập mã màu hoặc bấm lên ảnh đọc thử",color);
                fields.Children.Add(swatch);break;
            case WatchKind.Text:
                add("Khi chữ",textMode);add("Cụm từ · giữ dấu tiếng Việt",phrase);
                fields.Children.Add(whole);add("Nhãn cố định trong vùng (tùy chọn)",anchor);
                fields.Children.Add(Label("Nếu vùng sẽ trống hẳn, hãy chọn Hình ảnh thay đổi."));break;
            case WatchKind.Number:
                add("Chỉ khoanh một số và đơn vị",direction);add("Ngưỡng",number);add("Đơn vị hoặc để trống",unit);
                add("Định dạng",separator);break;
        }
        RefreshSummary();
    }
    WatchRule Parse(bool strict){
        var rule=new WatchRule{Kind=(WatchKind)mode.SelectedIndex,Period=period.SelectedIndex+1};
        string error="";
        if(rule.Kind==WatchKind.Quiet){
            if(!int.TryParse(seconds.Text,out rule.Silence) || rule.Silence<2*rule.Period || rule.Silence>3600)
                error="Nhập từ "+(2*rule.Period)+" đến 3600 giây.";
        }else if(rule.Kind==WatchKind.Image)rule.Sensitivity=new[]{2,5,10}[sensitivity.SelectedIndex];
        else if(rule.Kind==WatchKind.Color){
            if(!Regex.IsMatch(color.Text,"^#[0-9A-Fa-f]{6}$"))error="Nhập màu như #22C55E.";
            else{rule.Color=Convert.ToInt32(color.Text.Substring(1),16);swatch.Background=Paint(color.Text);}
        }else if(rule.Kind==WatchKind.Text){
            rule.Phrase=phrase.Text.Trim();rule.Anchor=anchor.Text.Trim();
            rule.Reverse=textMode.SelectedIndex==1;rule.Whole=whole.IsChecked==true;
            if(strict && rule.Phrase=="")error="Nhập cụm từ muốn canh.";
            else if(rule.Anchor!="" && rule.Phrase!="" && WatchRule.Normalize(rule.Phrase)==WatchRule.Normalize(rule.Anchor))error="Chọn nhãn mốc khác với cụm từ cần canh.";
        }else{
            rule.Reverse=direction.SelectedIndex==1;
            rule.Unit=unit.Text.Trim();rule.Separator=new[]{"",",","."}[separator.SelectedIndex];
            if(!Regex.IsMatch(rule.Unit,@"^(%|[\p{L}°/]{0,8})$") || !rule.ParseNumber(number.Text.Trim()+rule.Unit,out rule.Threshold))
                error="Kiểm tra số, đơn vị và dấu thập phân. Phần trăm từ 0 đến 100.";
        }
        if(error=="")return rule;
        summary.Text=error;return null;
    }
    void RefreshSummary(){
        var r=Parse(true);
        start.IsEnabled=r!=null;
        if(mode.SelectedIndex==(int)WatchKind.Color && reference!=null)
            status.Text=r==null?"":WatchDetector.Coverage(reference,r.Color).ToString("0.#")+"% khớp màu.";
        if(r!=null)summary.Text=r.Name+" · Mỗi "+r.Period+" giây · Báo một lần";
    }
    void ClearPreview(){
        preview.Source=null;
        if(raw!=null)Array.Clear(raw,0,raw.Length);
        raw=null;reference=null;
    }
    async void ReadOnce(){
        var rule=Parse(false);
        if(rule==null || !WatchSession.Processor.Wait(0)){status.Text="Kiểm tra lựa chọn hoặc đợi lượt trước.";return;}
        var token=cancel.Token;
        byte[] bytes=null;
        try{
            Hide();
            await Task.Delay(220,token);
            var a=source.Area;
            var result=await Task.Run(()=>{
                WatchSource.DwmFlush();
                string error;
                using(var image=source.Capture(token,out error)){
                    if(image==null)return new WatchSample{Error=error};
                    bytes=new byte[4*a.Width*a.Height];
                    var bits=image.LockBits(new System.Drawing.Rectangle(0,0,a.Width,a.Height),System.Drawing.Imaging.ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
                    try{Marshal.Copy(bits.Scan0,bytes,0,bytes.Length);}finally{image.UnlockBits(bits);}
                    return WatchPixels.Measure(image,rule,token);
                }
            },token);
            if(closed)return;
            string permission=source.Check();
            if(permission!=""){ClearPreview();status.Text=permission;return;}
            var baseline=reference;
            ClearPreview();
            if(bytes!=null){
                raw=bytes;bytes=null;
                var frame=BitmapSource.Create(a.Width,a.Height,96,96,PixelFormats.Bgr32,null,raw,a.Width*4);
                frame.Freeze();preview.Source=frame;
            }
            if(result.Error!=null){status.Text=result.Error;return;}
            if(rule.Anchor!="" && !WatchRule.Contains(result.Text,rule.Anchor,false)){
                status.Text="Chưa thấy nhãn mốc · "+result.Text;
                return;
            }
            if(rule.UsesOcr){
                decimal n;
                status.Text=rule.Kind==WatchKind.Text?"Đọc được · "+result.Text:
                    rule.ParseNumber(result.Text,out n)?"Đọc được · "+n+rule.Unit:"Số chưa rõ · "+result.Text;
            }else if(rule.Kind==WatchKind.Color){
                reference=result.Pixels;
                RefreshSummary();
            }else{
                reference=result.Pixels;
                status.Text=baseline==null?"Đã lấy mốc thử. Đọc lần nữa để so.":WatchDetector.Difference(baseline,reference).ToString("0.#")+"% thay đổi.";
            }
        }catch(Exception){if(!closed)status.Text="Chưa đo được. Kiểm tra vùng và bộ đọc.";}
        finally{
            if(bytes!=null)Array.Clear(bytes,0,bytes.Length);
            WatchSession.Processor.Release();
            if(!closed)Show();
        }
    }
}
}
