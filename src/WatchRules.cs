using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CamWidget {
internal enum WatchKind { Quiet, Image, Text, Color, Number }

internal sealed class WatchRule {
    public WatchKind Kind;
    public int Period=2, Silence=30, Sensitivity=5, Color=0x22C55E;
    public string Phrase="", Anchor="", Unit="%", Separator="";
    public decimal Threshold=100;
    public bool Reverse, Whole=true;
    public bool UsesOcr { get {return Kind==WatchKind.Text || Kind==WatchKind.Number;} }
    public WatchRule Copy(){return (WatchRule)MemberwiseClone();}
    public string Name {
        get {
            switch(Kind){
                case WatchKind.Image:return "Hình đổi ít nhất "+Sensitivity+"%";
                case WatchKind.Text:return Reverse?"Chữ biến mất":"Chữ xuất hiện";
                case WatchKind.Color:return "Chuyển sang màu đích";
                case WatchKind.Number:return (Reverse?"Giảm đến ":"Tăng đến ")+Threshold+Unit;
                default:return "Yên "+Silence+" giây sau khi thay đổi";
            }
        }
    }
    public string Message {
        get {
            switch(Kind){
                case WatchKind.Image:return "Vùng em khoanh vừa thay đổi.";
                case WatchKind.Text:return Reverse?"Dòng em chọn vừa biến mất.":"Cam thấy dòng em chờ rồi!";
                case WatchKind.Color:return "Vùng đã sang màu em chọn!";
                case WatchKind.Number:return "Cam thấy số đã "+Name.ToLowerInvariant()+".";
                default:return "Vùng đã yên "+Silence+" giây. Em xem nhé!";
            }
        }
    }
    public static string Normalize(string s){
        return Regex.Replace(s.Normalize(NormalizationForm.FormC).Trim(),@"\s+"," ").ToUpperInvariant();
    }
    public static bool Contains(string text,string phrase,bool whole){
        var expected=Normalize(phrase);
        if(expected=="")return false;
        if(whole)return text.Split('\n','\r').Any(line=>Normalize(line)==expected);
        return Regex.IsMatch(Normalize(text),@"(?<![\p{L}\p{M}\p{N}_])"+Regex.Escape(expected)+@"(?![\p{L}\p{M}\p{N}_])");
    }
    public bool ParseNumber(string raw,out decimal value){
        value=0;
        var text=Normalize(raw);
        var suffix=Normalize(Unit);
        var pattern=@"^([+-]?[0-9]{1,14})(?:([.,])([0-9]{1,8}))?\s*"+Regex.Escape(suffix)+"$";
        var m=Regex.Match(text,pattern);
        if(!m.Success)return false;
        if(m.Groups[2].Success){
            if(Separator!="" && m.Groups[2].Value!=Separator)return false;
            if(Separator=="" && m.Groups[3].Length==3)return false;
        }
        var canonical=m.Groups[1].Value+(m.Groups[2].Success?"."+m.Groups[3].Value:"");
        return decimal.TryParse(canonical,NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture,out value) && (Unit!="%" || (value>=0 && value<=100));
    }
}

internal sealed class WatchSample {
    public int[] Pixels;
    public string Text, Error;
    public double At;
    public int Generation, Sequence;
    public bool Lost;
}

internal sealed class WatchDetector {
    readonly WatchRule rule;
    int[] baseline, previous;
    int initial, confirmations;
    bool armed, moving;
    double last=-1, quietStart, firstMotion;
    int generation=-1, sequence;
    public string Status="Đang lập mốc";
    public bool Fired {get; private set;}
    public bool Valid {get; private set;}
    public WatchDetector(WatchRule rule){this.rule=rule;}
    void Reset(){
        initial=confirmations=0;
        moving=armed=false;
        baseline=previous=null;
        last=-1;
    }
    static int Delta(int a,int b){
        return Math.Max(Math.Abs((a&255)-(b&255)),Math.Max(Math.Abs(((a>>8)&255)-((b>>8)&255)),
            Math.Abs(((a>>16)&255)-((b>>16)&255))));
    }
    public static double Difference(int[] a,int[] b){
        int count=0;
        for(int i=0;i<a.Length;i++)if(Delta(a[i],b[i])>=24)count++;
        return count*100.0/a.Length;
    }
    public static double Coverage(int[] pixels,int color){
        int matching=0;
        foreach(int pixel in pixels)if(Delta(pixel,color)<=30)matching++;
        return matching*100.0/pixels.Length;
    }
    bool Unknown(string reason){
        Reset();Valid=false;Status=reason;
        return false;
    }
    bool Crossing(bool opposite,bool hit,string wait){
        if(!armed){
            initial=opposite?initial+1:0;
            armed=initial>=2;
            Status=armed?"Đang canh":opposite?"Đang xác nhận mốc ban đầu":wait;
            return false;
        }
        confirmations=hit?confirmations+1:0;
        Status=confirmations==1?"Đang xác nhận lần hai":"Đang canh";
        return confirmations>=2;
    }
    bool Visual(int[] pixels,double now){
        if(baseline==null){
            baseline=previous=pixels;
            Status="Chờ mốc ổn định";
            return false;
        }
        var diff=Difference(baseline,pixels);
        var prior=previous;
        var step=Difference(prior,pixels);
        previous=pixels;
        if(!armed){
            if(diff>=1){baseline=pixels;return false;}
            armed=true;
        }
        if(rule.Kind==WatchKind.Image){
            confirmations=diff>=rule.Sensitivity?confirmations+1:0;
            Status="Đã đổi "+diff.ToString("0.#")+"%"+(confirmations==1?" · Chờ xác nhận":"");
            return confirmations>=2;
        }
        if(!moving){
            Status="Đang chờ vùng chuyển động";
            if(diff<3){confirmations=0;return false;}
            if(confirmations++==0){firstMotion=now;return false;}
            moving=true;
            // The first changed frame starts the quiet interval if the next frame is steady.
            // Retain its pixels too, so several small changes accumulate against the same instant.
            quietStart=step>=1?now:firstMotion;
            baseline=step>=1?pixels:prior;
        }else if(step>=1 || diff>=1){
            baseline=pixels;
            quietStart=now;
        }
        Status="Đã yên "+(int)(now-quietStart)+"/"+rule.Silence+" giây";
        return now-quietStart>=rule.Silence;
    }
    public bool Accept(WatchSample sample){
        if(Fired)return false;
        if(sample.Sequence>0){
            if(generation!=-1 && (sample.Generation!=generation || sample.Sequence<=sequence))return false;
            generation=sample.Generation;
            sequence=sample.Sequence;
        }
        if(sample.Error!=null || sample.Lost)return Unknown(sample.Error??"Mất nguồn");
        if(last>=0 && (sample.At<=last || sample.At-last>rule.Period*2.5))Reset();
        last=sample.At;
        Valid=true;
        if(rule.UsesOcr){
            if(string.IsNullOrWhiteSpace(sample.Text))return Unknown("Chưa đọc được chữ · chọn vùng rõ hơn");
            if(rule.Anchor!="" && !WatchRule.Contains(sample.Text,rule.Anchor,false))return Unknown("Chưa thấy nhãn mốc");
            if(rule.Kind==WatchKind.Number){
                decimal number;
                if(!rule.ParseNumber(sample.Text,out number))return Unknown("Số chưa rõ · kiểm tra vùng và đơn vị");
                bool match=rule.Reverse?number<=rule.Threshold:number>=rule.Threshold;
                Fired=Crossing(!match,match,rule.Reverse?"Chờ số cao hơn ngưỡng":"Chờ số thấp hơn ngưỡng");
            }else{
                bool match=WatchRule.Contains(sample.Text,rule.Phrase,rule.Whole)!=rule.Reverse;
                Fired=Crossing(!match,match,rule.Reverse?"Chờ thấy chữ gốc":"Chờ vùng chưa có chữ đích");
            }
        }else{
            var pixels=sample.Pixels;
            if(pixels==null || pixels.Length==0 || (baseline!=null && pixels.Length!=baseline.Length))
                return Unknown("Chưa có ảnh hợp lệ");
            if(rule.Kind==WatchKind.Color){
                var percent=Coverage(pixels,rule.Color);
                Fired=Crossing(percent<30,percent>=60,"Chờ vùng rời màu đích");
            }else Fired=Visual(pixels,sample.At);
        }
        if(Fired){Status=rule.Message;baseline=previous=null;}
        return Fired;
    }
}
}
