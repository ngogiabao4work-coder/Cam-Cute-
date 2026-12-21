using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Collections.Generic;
using System.Diagnostics;

namespace CamWidget {
internal class MemoryQuery {
    public DateTime From,To;
    public int HourFrom=-1,HourTo=-1;
    public string Words="",Period="";
    public bool Total;
    public static string Fold(string input){
        var b=new StringBuilder();
        string folded=(input??"").ToLowerInvariant().Replace('đ','d');
        try{folded=folded.Normalize(NormalizationForm.FormD);}
        catch(ArgumentException){return "";}
        foreach(char c in folded)
            if(CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark)b.Append(c);
        return Regex.Replace(b.ToString(),@"\s+"," ").Trim();
    }
    public static DateTime Monday(DateTime day){return day.Date.AddDays(-((int)day.DayOfWeek+6)%7);}
    public static string Duration(double seconds){
        int n=(int)Math.Round(seconds,MidpointRounding.AwayFromZero);
        if(n<60)return n+" giây";
        return (n>=3600?n/3600+" giờ ":"")+(n%3600/60)+" phút"+(n%60>0?" "+n%60+" giây":"");
    }
    public static string Local(DateTime d){return d.ToLocalTime().ToString("dd/MM/yyyy HH:mm");}
    public static string Range(DateTime a,DateTime b){
        return Local(a)+"–"+(a.ToLocalTime().Date==b.ToLocalTime().Date?b.ToLocalTime().ToString("HH:mm"):Local(b));
    }
    public static MemoryQuery Parse(string input,DateTime now,int days){
        DateTime today=now.ToLocalTime().Date, begin=today.AddDays(1-days),end=today.AddDays(1);
        var q=new MemoryQuery();
        string text=Fold(input);
        var when=Regex.Match(text,@"\b(hom nay|hom qua|toi qua|tuan truoc|tuan nay)\b");
        if(when.Success){
            text=text.Remove(when.Index,when.Length);
            if(when.Value.StartsWith("tuan")){
                begin=Monday(today).AddDays(when.Value=="tuan truoc"?-7:0);end=begin.AddDays(7);
            }else{
                begin=when.Value=="hom nay"?today:today.AddDays(-1);end=begin.AddDays(1);
                if(when.Value=="toi qua"){q.HourFrom=18*60;q.HourTo=1440;}
            }
        }
        var hour=Regex.Match(text,@"(?<!\w)(?:tu\s+|luc\s+)?([01]?\d|2[0-3])(?:h|:)([0-5]\d)?(?:\s*(?:-|–|den|toi)\s*([01]?\d|2[0-3]|24)(?:h|:)([0-5]\d)?)?(?!\w)");
        if(!hour.Success)hour=Regex.Match(text,@"\b([01]?\d|2[0-3])()\s*[-–]\s*([01]?\d|2[0-3]|24)h()\b");
        if(hour.Success){
            Func<int,int> num=i=>hour.Groups[i].Value==""?0:int.Parse(hour.Groups[i].Value);
            q.HourFrom=num(1)*60+num(2);
            q.HourTo=hour.Groups[3].Success?Math.Min(1440,num(3)*60+num(4)):q.HourFrom+(hour.Groups[2].Value==""?60:1);
            if(q.HourTo<=q.HourFrom)q.HourTo+=1440;
            text=text.Remove(hour.Index,hour.Length);
        }
        q.From=begin.ToUniversalTime();q.To=end.ToUniversalTime();
        if(when.Success)q.Period=begin.ToString("dd/MM/yyyy")+(end>begin.AddDays(1)?" – "+end.AddDays(-1).ToString("dd/MM/yyyy"):"");
        if(q.HourFrom>=0)q.Period+="  "+Hour(q.HourFrom)+"–"+Hour(q.HourTo);
        q.Total=Regex.IsMatch(text,@"\b(bao lau|may phut|bao nhieu phut|bao nhieu gio)\b");
        if(q.Total)text=Regex.Replace(text,@"\b(minh|toi|em|da|dung|su dung|bao lau|may phut|bao nhieu phut|bao nhieu gio|trong|ung dung)\b|\?"," ");
        q.Words=Fold(text);
        return q;
    }
    static string Hour(int n){
        if(n>1440)return Hour(n-1440)+" hôm sau";
        return (n/60).ToString("00")+":"+(n%60).ToString("00");
    }
    public DateTime ReadEnd {get{return HourTo>1440?To.AddDays(1):To;}}
    public bool Includes(DateTime d){
        if(HourFrom<0)return d>=From && d<To;
        var local=d.ToLocalTime();
        int m=local.Hour*60+local.Minute;
        if(HourTo>1440 && m<HourTo-1440){local=local.AddDays(-1);m+=1440;}
        return local.Date>=From.ToLocalTime().Date && local.Date<To.ToLocalTime().Date && m>=HourFrom && m<HourTo;
    }
    public IEnumerable<Activity> Slice(IEnumerable<Activity> rows){
        foreach(var row in rows){
            if(row.End<=From || row.Start>=ReadEnd)continue;
            var a=row.Start>From?row.Start:From;
            var b=row.End<ReadEnd?row.End:ReadEnd;
            if(HourFrom<0){
                var part=row.Copy();part.Start=a;part.End=b;
                yield return part;continue;
            }
            var start=a.ToLocalTime().Date.AddDays(HourTo>1440?-1:0);
            for(var day=start;day<=b.ToLocalTime().Date;day=day.AddDays(1)){
                if(day<From.ToLocalTime().Date || day>=To.ToLocalTime().Date)continue;
                var left=day.AddMinutes(HourFrom).ToUniversalTime();
                var right=day.AddMinutes(HourTo).ToUniversalTime();
                var piece=row.Copy();piece.Start=a>left?a:left;piece.End=b<right?b:right;
                if(piece.Start<piece.End)yield return piece;
            }
        }
    }
    public static int Switches(IEnumerable<Activity> list){
        int count=0;
        Activity prev=null;
        foreach(var v in list.OrderBy(x=>x.Start)){
            if(!v.Away && prev!=null && !prev.Away && v.App!=prev.App && prev.End==v.Start && prev.Block==v.Block)count++;
            prev=v;
        }
        return count;
    }
    public static double WorkSeconds(IEnumerable<Activity> rows){
        return rows.Where(x=>!x.Away && x.Phase=="Work").Sum(x=>x.Seconds);
    }
    public static List<Activity> SessionRows(List<Activity> all,Activity anchor){
        if(anchor.Session!="")return all.Where(x=>x.Session==anchor.Session).ToList();
        var group=new List<Activity>();
        foreach(var v in all){
            if(v.Away)continue;
            var last=group.LastOrDefault();
            if(v.Session!="" || (last!=null && (v.Block!=last.Block || (v.Start-last.End).TotalMinutes>=15))){
                if(group.Any(x=>x.Id==anchor.Id))return group;
                group.Clear();
            }
            if(v.Session=="")group.Add(v);
        }
        return group.Any(x=>x.Id==anchor.Id)?group:new List<Activity>{anchor};
    }
    public int Score(params string[] fields){
        if(Words=="")return 1;
        var keys=fields.Select(Fold).ToList();
        if(keys.Contains(Words))return 10000;
        var tokens=Words.Split(' ').Distinct().ToList();
        int n=tokens.Count(w=>keys.Any(k=>k.Contains(w)));
        if(n==0 || (tokens.Count>1 && n<2))return 0;
        return n*2+(keys.Any(k=>k.Contains(Words))?1:0);
    }
    public class MatchRow {
        public Activity Row;public Marker Mark;public int Rank;public string Reason;
        public DateTime At {get{return Row!=null?Row.Start:Mark.At;}}
    }
    public List<MatchRow> Search(History h){
        var result=new List<MatchRow>();
        var links=h.Marks.ToLookup(m=>m.Visit);
        var included=new HashSet<string>();
        foreach(var row in Slice(h.Rows).Where(v=>!v.Away)){
            int score=Score(row.App,row.Title);
            var match=new MatchRow{Row=row,Rank=score};
            if(score>0)match.Reason=Words==""?"Thời gian":Score(row.App)>0?"Ứng dụng":Score(row.Title)>0?"Tiêu đề":"Ứng dụng và tiêu đề";
            foreach(var m in links[row.Id]){
                int points=Score(m.Label,m.Target);
                if(points>0)included.Add(m.Id);
                if(points>match.Rank){match.Rank=points;match.Reason="Mốc · "+m.Label;match.Mark=m;}
            }
            if(match.Rank>0)result.Add(match);
        }
        if(Total && Words!=""){
            var appRows=result.Where(x=>Fold(x.Row.App)==Words).ToList();
            if(appRows.Count>0)return appRows.OrderByDescending(x=>x.At).ToList();
        }
        foreach(var mark in h.Marks){
            if(included.Contains(mark.Id) || (!Includes(mark.At) && !(mark.Pinned && Period=="")))continue;
            int points=Score(mark.Label,mark.Target);
            if(points>0)result.Add(new MatchRow{Mark=mark,Rank=points,Reason=mark.Kind});
        }
        return result.OrderByDescending(x=>x.Rank).ThenByDescending(x=>x.At).ToList();
    }
}
internal static class SafeTarget {
    static readonly HashSet<string> Allowed=new HashSet<string>(
        ".docx .xlsx .pptx .pdf .txt .md .rtf .csv .tsv .odt .ods .odp .png .jpg .jpeg .webp .bmp .gif .tif .tiff".Split(' '),StringComparer.OrdinalIgnoreCase);
    public static bool Valid(Marker m){
        if(string.IsNullOrWhiteSpace(m.Target) || m.Target.Any(char.IsControl))return false;
        Uri u;
        if(m.Kind=="Web")return Uri.TryCreate(m.Target,UriKind.Absolute,out u) && (u.Scheme=="https" || u.Scheme=="http") && u.Host!="" && u.UserInfo=="" && !m.Target.Contains("\\");
        try{
            string p=m.Target;
            if(!Regex.IsMatch(p,@"^[a-zA-Z]:\\") || p.IndexOf(':',2)>=0 || !string.Equals(p,Path.GetFullPath(p),StringComparison.OrdinalIgnoreCase))return false;
            return m.Kind=="Thư mục" || (m.Kind=="Tệp" && Allowed.Contains(Path.GetExtension(p)));
        }catch(Exception){return false;}
    }
    public static bool Exists(Marker m){
        if(!Valid(m))return false;
        if(m.Kind=="Web")return true;
        try{
            return (m.Kind=="Thư mục"?Directory.Exists(m.Target):File.Exists(m.Target)) &&
                (File.GetAttributes(m.Target)&FileAttributes.ReparsePoint)==0;
        }catch(Exception){return false;}
    }
    public static string Open(Marker m,Action<string> launch){
        if(!Valid(m))return "Định dạng bị chặn";
        if(!Exists(m))return "Cần chọn lại vị trí";
        try{launch(m.Target);return "Đã gửi yêu cầu mở";}catch(Exception){return "Mở thất bại";}
    }
}
}
