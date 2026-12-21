using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;

namespace CamWidget {
public sealed partial class Cam {
    internal static History Example(DateTime today){
        var t=today.ToLocalTime().Date.AddDays(-1).AddHours(20).ToUniversalTime();
        var h=new History();
        var model=new Timeline{Session="study",Phase="Work"};
        for(int i=0;i<1500;i+=2){
            bool web=i>=600 && i<840;
            model.Accept(t.AddSeconds(i),new Sample{App=web?"Edge":"Word",Title=web?"":"Báo cáo động cơ.docx",Idle=Math.Max(0,i-1020)},5);
        }
        model.Finish(t.AddMinutes(25),true);
        h.Rows=model.Pending;
        h.Events.Add(new MemoryEvent{At=t,Minutes=25,Session="study",Action="Bắt đầu"});
        h.Events.Add(new MemoryEvent{At=t.AddMinutes(25),Minutes=25,Session="study",Action="Nghỉ"});
        return h;
    }
    static void ConfigureCheck(ActivityRecorder engine,MemoryOptions options){
        var task=engine.Configure(options);
        if(!task.IsCompleted){
            var frame=new System.Windows.Threading.DispatcherFrame();
            task.ContinueWith(t=>frame.Continue=false);
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }
        if(!task.Result)throw new IOException("Memory settings check failed");
    }
    void CheckMemory(DateTime fake){
        var old=Store.DataDir;
        Store.DataDir=Path.Combine(old,"memory-test");
        Directory.CreateDirectory(Store.DataDir);
        try{
            Store.WriteAtomic(Store.SettingsFile,"{\"size\":35,\"roam\":true,\"batteryThreshold\":15}");
            var prefs=CamSettings.Load();
            Assert(prefs.SizePct==35 && prefs.Roam && !prefs.Memory.Recording && !MemoryStore.Exists,"35% và mặc định tắt");
            int reads=0;
            using(var idleEngine=new ActivityRecorder(prefs,new FocusClock(),x=>{reads++;return new Sample{App="Word"};})){
                idleEngine.Start();idleEngine.Pulse();
                var empty=idleEngine.Read(DateTime.MinValue,DateTime.MaxValue,true).Result;
                Assert(reads==0 && empty.Rows.Count==0 && !MemoryStore.Exists,"Mở bảng khi tắt ghi không tạo lịch sử");
                var note=new Marker{Kind="Ghi chú",Target="Mai sửa biểu đồ trang 6",Label="Ngày mai",At=fake};
                idleEngine.Change(db=>db.Save(note),false).Wait();
                var manual=idleEngine.Read(DateTime.MinValue,DateTime.MaxValue,true).Result;
                Assert(manual.Marks.Single().Visit=="" && MemoryQuery.Parse("bieu do",fake,30).Search(manual).Count==1 && reads==0,"Mốc độc lập khi tắt ghi");
                note.Pinned=true;note.Label="Đã đổi tên";
                idleEngine.Change(db=>db.Save(note),false).Wait();
                var saved=idleEngine.Read(DateTime.MinValue,DateTime.MaxValue,true).Result.Marks.Single();
                Assert(saved.Pinned && saved.Label==note.Label,"Đổi tên và ghim mốc");
                idleEngine.Change(db=>db.ForgetMark(note.Id),true).Wait();
                Assert(idleEngine.Read(DateTime.MinValue,DateTime.MaxValue,true).Result.Marks.Count==0,"Xóa mốc ghim thủ công");
            }
            var o=prefs.Memory;
            o.Asked=o.Enabled=true;
            int titles=0;
            Func<string> title=()=>{titles++;return "Báo cáo động cơ.docx";};
            Assert(Sample.Filter("WINWORD",o,0,title).Title=="" && titles==0,"Chỉ ghi ứng dụng");
            o.Titles=true;o.Allow="WINWORD.exe, Edge,chrome,firefox,excel";
            Assert(Sample.Filter("WINWORD",o,0,title).Title!="" && titles==1,"Đúng quyền Word");
            o.Exclude="excel";
            Assert(Sample.Filter("excel",o,0,title)==null && Sample.Filter("msedge",o,0,title).Title=="" &&
                Sample.Filter("chrome",o,0,title).Title=="" && Sample.Filter("KeePassXC",o,0,title)==null &&
                Sample.Filter("LogonUI",o,0,title)==null && Sample.Filter("unknownbrowser",o,0,title).Title=="" && titles==1,"Loại trừ trước đọc tiêu đề");
            var h=Example(fake);
            Assert(MemoryWindow.EventLabel(h.Events.Last())=="20:25 Nghỉ 5 phút","Nhãn giờ nghỉ của phiên 25 phút");
            var q=MemoryQuery.Parse("dong co toi qua",fake,30);
            var hits=q.Search(h);
            Assert(h.Rows.Count==4 && hits.Count==2 && hits.All(x=>x.Row.App=="Word"),"Tìm đúng hai lượt Word");
            Assert(hits.Sum(x=>x.Row.Seconds)==1080 && h.Rows.Where(x=>x.App=="Edge").Sum(x=>x.Seconds)==240,"Word 18, Edge 4");
            Assert(MemoryQuery.WorkSeconds(h.Rows)==1320 && h.Rows.Single(x=>x.Away).Seconds==180 && MemoryQuery.Switches(h.Rows)==2,"Hoạt động 22, vắng 3, chuyển 2");
            Assert(h.Rows.Where(x=>x.App=="Word").Select(x=>x.Id).SequenceEqual(hits.OrderBy(x=>x.At).Select(x=>x.Row.Id)),"Thanh Word cùng các lượt tìm");
            Assert(MemoryQuery.Parse("word HOM   QUA",fake,7).Search(h).Count==2,"Hôm qua và chữ hoa");
            Assert(MemoryQuery.Parse("20h10–20h14",fake,7).Search(h).Single().Row.App=="Edge","Khoảng giờ");
            Assert(MemoryQuery.Parse("14h",fake,30).HourTo==900 && MemoryQuery.Fold("  ĐỘNG   cơ ")=="dong co","14h, Đ và dấu");
            var weekQuery=MemoryQuery.Parse("tuần trước mình dùng VS Code bao lâu",fake,7);
            Assert(weekQuery.Total && weekQuery.Words=="vs code" && weekQuery.From.ToLocalTime().DayOfWeek==DayOfWeek.Monday,"Tuần trước VS Code");
            var week=new History();
            week.Rows.Add(new Activity{App="VS Code",Start=weekQuery.From.AddHours(10),End=weekQuery.From.AddHours(11)});
            week.Rows.Add(new Activity{App="Word",Title="VS Code",Start=weekQuery.From.AddHours(11),End=weekQuery.From.AddHours(12)});
            Assert(weekQuery.Search(week).Single().Row.Seconds==3600,"Câu hỏi thời lượng chỉ tính ứng dụng được hỏi");
            var plain=Example(fake);foreach(var r in plain.Rows)r.Title="";
            Assert(q.Search(plain).Count==0,"Không suy diễn tài liệu");
            var d=fake.ToLocalTime().Date;
            var mid=d.ToUniversalTime();
            var night=new[]{new Activity{Start=mid.AddMinutes(-3),End=mid.AddMinutes(4)}};
            Assert(MemoryQuery.Parse("hôm qua",fake,30).Slice(night).Single().Seconds==180 && MemoryQuery.Parse("hôm nay",fake,30).Slice(night).Single().Seconds==240 && night.Single().Seconds==420,"Qua nửa đêm 3 + 4");
            var timeline=new Timeline{Phase="Work",Session="nap"};
            var fc=new FocusClock();fc.Start(25,fake);
            for(int s=0;s<=1500;s+=2)if(s<=420 || s>=1020)timeline.Accept(fake.AddSeconds(s),new Sample{App=s<=420?"Word":"Edge"},5);
            timeline.Finish(fake.AddMinutes(25),true);
            Assert(MemoryQuery.WorkSeconds(timeline.Pending)==900 && MemoryQuery.Switches(timeline.Pending)==0 && fc.Advance(fake.AddMinutes(25)) && fc.Phase==FocusClock.Mode.Break,"Ngủ 10 phút, chỉ đếm 15");
            var edge=new Timeline();
            edge.Accept(fake,new Sample{App="Word",Idle=299},5);
            edge.Accept(fake.AddSeconds(2),new Sample{App="Word",Idle=301},5);
            edge.Accept(fake.AddSeconds(4),new Sample{App="Word",Idle=1},5);
            Assert(edge.Pending.Count==2 && edge.Pending[1].Seconds==2 && edge.Pending[0].Seconds==1,"Cắt giữa mẫu tại ngưỡng");
            edge.Finish(fake.AddSeconds(6),true);
            edge.Accept(fake.AddSeconds(8),new Sample{App="Edge"},5);
            edge.Finish(fake.AddSeconds(10),false);
            Assert(MemoryQuery.SessionRows(edge.Pending,edge.Pending.Last()).Count==1 && MemoryQuery.Switches(edge.Pending)==0,"Ranh giới khóa");
            var free=new List<Activity>{
                new Activity{App="Word",Start=fake,End=fake.AddMinutes(1),Block="a"},
                new Activity{App="Edge",Start=fake.AddMinutes(15),End=fake.AddMinutes(16),Block="a"},
                new Activity{App="Word",Start=fake.AddMinutes(31),End=fake.AddMinutes(33),Block="a"}
            };
            Assert(MemoryQuery.SessionRows(free,free[0]).Count==2 && MemoryQuery.SessionRows(free,free.Last()).Count==1,"Phiên tự do tách từ 15 phút");
            var docs=new List<Marker>();
            foreach(string sub in new[]{"A","B"}){
                var path=Path.Combine(Store.DataDir,sub,"Cùng tên.txt");
                Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,"sample");
                docs.Add(new Marker{Label="Cùng tên",Target=path,Kind="Tệp",At=fake});
            }
            var renamed=docs[0].Target+".txt";File.Move(docs[0].Target,renamed);
            Assert(!SafeTarget.Exists(docs[0]) && SafeTarget.Exists(docs[1]),"Đường dẫn phân biệt trùng tên");
            docs.Add(new Marker{Kind="Web",Target="https://example.org/"});
            docs.Add(new Marker{Kind="Tệp",Target=Path.Combine(Store.DataDir,"test.ps1")});
            File.WriteAllText(docs.Last().Target,"");
            var opened=new List<string>();
            foreach(var m in docs)SafeTarget.Open(m,opened.Add);
            Assert(opened.SequenceEqual(new[]{docs[1].Target,"https://example.org/"}),"Mở có chọn lọc, chặn script");
            docs[0].Target=renamed;
            Assert(SafeTarget.Exists(docs[0]) && !SafeTarget.Exists(new Marker{Kind="Thư mục",Target=docs[3].Target}),"Chọn lại đường dẫn và chặn giả thư mục");
            Assert(!SafeTarget.Valid(new Marker{Kind="Web",Target="file:///C:/test.cmd"}) && !SafeTarget.Valid(new Marker{Kind="Tệp",Target=@"C:\\test.lnk"}),"Chặn lệnh và shortcut");
            using(var db=new MemoryStore()){
                db.Commit(delegate{
                    foreach(var row in h.Rows)db.Save(row);
                    db.Save(h.Rows.First());
                    foreach(var ev in h.Events)db.Event(ev);
                    foreach(var marker in docs.Take(2))db.Save(marker);
                });
                var read=db.Read(mid.AddDays(-1),mid.AddDays(1),true);
                Assert(read.Rows.Count==4 && read.Events.Count==2 && q.Search(read).Count==2,"Lưu nguyên tử và ID ổn định");
                Assert(MemoryQuery.Parse("cung ten",fake,30).Search(read).Count==2,"Hai tệp tìm riêng");
                var first=h.Rows[0];
                db.Save(new Marker{At=first.Start,Visit=first.Id,Pinned=true,Session=first.Session,Kind="Ghi chú",Target="Giữ"});
                db.Commit(()=>db.Purge(mid));
                read=db.Read(DateTime.MinValue,DateTime.MaxValue,true);
                Assert(read.Rows.Count==0 && read.Marks.Any(m=>m.Pinned && m.Visit=="" && m.Session==""),"Hết hạn tách ghim");
                db.Save(night[0]);
                var inRange=new Marker{At=mid,Visit=night[0].Id,Pinned=true,Kind="Ghi chú",Target="Quên"};
                var afterRange=new Marker{At=mid.AddMinutes(2),Visit=night[0].Id,Pinned=true,Kind="Ghi chú",Target="Sau"};
                db.Save(inRange);db.Save(afterRange);
                db.Commit(()=>db.Erase(mid.AddMinutes(-1),mid.AddMinutes(1)));
                var split=db.Read(DateTime.MinValue,DateTime.MaxValue,true);
                Assert(split.Rows.Count==2 && split.Rows.Sum(x=>x.Seconds)==300,"Xóa cắt khoảng");
                Assert(split.Marks.All(m=>m.Id!=inRange.Id) && split.Marks.Single(m=>m.Id==afterRange.Id).Visit==split.Rows.Last().Id,"Xóa cả ghim trong khoảng, gắn đúng ghim sau khoảng");
                db.Commit(()=>db.ForgetVisit(split.Rows.Last().Id));
                var forgotten=db.Read(DateTime.MinValue,DateTime.MaxValue,true);
                Assert(forgotten.Rows.Count==1 && forgotten.Marks.All(m=>m.Id!=afterRange.Id),"Quên cả lượt cùng ghim gắn vào lượt");
                db.Commit(()=>db.Erase(DateTime.MinValue,DateTime.MaxValue));
            }
            var realClock=Clock.UtcNowSource;
            DateTime tick=fake;Clock.UtcNowSource=()=>tick;
            try{
                var focusTest=new FocusClock();var source=new Sample{App="Word"};
                using(var engine=new ActivityRecorder(prefs,focusTest,x=>source)){
                    Action pulse=()=>{engine.Pulse();engine.Read(DateTime.MinValue,DateTime.MaxValue,true).Wait();};
                    focusTest.Start(25,tick);engine.FocusChanged();pulse();
                    tick=tick.AddSeconds(2);pulse();focusTest.Toggle(tick);engine.FocusChanged();pulse();
                    tick=tick.AddSeconds(2);pulse();focusTest.Toggle(tick);engine.FocusChanged();pulse();
                    tick=tick.AddSeconds(2);pulse();focusTest.Stop();engine.FocusChanged();pulse();
                    tick=tick.AddSeconds(2);pulse();
                    var test=engine.Read(DateTime.MinValue,DateTime.MaxValue,true).Result;
                    Assert(test.Events.Count==4 && MemoryQuery.WorkSeconds(test.Rows)==4 && test.Rows.Sum(x=>x.Seconds)==8,"Tạm dừng, tiếp tục và dừng sớm");
                    engine.SetLocked(true);
                    tick=tick.AddMinutes(10);pulse();
                    engine.SetLocked(false);pulse();
                    tick=tick.AddSeconds(2);pulse();
                    var unlocked=engine.Read(DateTime.MinValue,DateTime.MaxValue,true).Result;
                    Assert(unlocked.Rows.Sum(x=>x.Seconds)==10 && unlocked.Rows.Last().Block!=test.Rows.Last().Block,"Khoảng khóa bị loại khỏi tổng");
                    focusTest.Start(25,tick);engine.FocusChanged();pulse();
                    var id=focusTest.SessionId;
                    tick=tick.AddMinutes(25);focusTest.Advance(tick);engine.FocusChanged();pulse();
                    tick=tick.AddSeconds(2);pulse();
                    tick=tick.AddSeconds(298);focusTest.Advance(tick);engine.FocusChanged();pulse();
                    var rest=engine.Read(DateTime.MinValue,DateTime.MaxValue,true).Result;
                    Assert(rest.Events.Where(e=>e.Session==id).Select(e=>e.Action).SequenceEqual(new[]{"Bắt đầu","Nghỉ","Kết thúc"}) &&
                        rest.Rows.Any(x=>x.Phase=="Break" && x.Seconds==2) && MemoryQuery.WorkSeconds(rest.Rows.Where(x=>x.Session==id))==0,"Quan sát nghỉ 5 phút và kết thúc");
                    focusTest.Start(15,tick);engine.FocusChanged();pulse();
                    string liveId=focusTest.SessionId;
                    tick=tick.AddSeconds(2);pulse();
                    var paused=prefs.Memory.Copy();paused.Paused=true;
                    ConfigureCheck(engine,paused);
                    tick=tick.AddMinutes(3);pulse();
                    Assert(!engine.Recording && CamSettings.Load().Memory.Paused && focusTest.Quiet,"Tạm dừng ghi độc lập với đồng hồ");
                    var resumed=paused.Copy();resumed.Paused=false;
                    ConfigureCheck(engine,resumed);
                    pulse();tick=tick.AddSeconds(2);pulse();
                    var afterPause=engine.Read(DateTime.MinValue,DateTime.MaxValue,true).Result;
                    Assert(MemoryQuery.WorkSeconds(afterPause.Rows.Where(r=>r.Session==liveId))==4,"Tiếp tục cùng phiên, bỏ qua 3 phút tạm dừng");
                    focusTest.Stop();engine.FocusChanged();pulse();
                    tick=tick.AddSeconds(2);engine.Pulse();
                    engine.Change(db=>db.Erase(DateTime.MinValue,DateTime.MaxValue),true).Wait();
                }
                using(var db=new MemoryStore()){
                    var after=db.Read(DateTime.MinValue,DateTime.MaxValue,true);
                    Assert(after.Rows.Count+after.Marks.Count+after.Events.Count==0,"Xóa hàng chờ rồi mở lại");
                }
                o=prefs.Memory;
                o.Paused=true;prefs.SaveChecked();
                Assert(CamSettings.Load().Memory.Paused && !CamSettings.Load().Memory.Recording && prefs.SizePct==35,"Nhớ dừng ghi qua khởi động");
                o.Paused=false;
                var dbPath=MemoryStore.FileName;
                using(var db=new MemoryStore())db.Save(new Activity{Start=tick.AddMinutes(-3),End=tick.AddMinutes(-2),App="Word"});
                using(var engine=new ActivityRecorder(prefs,focusTest,x=>source)){
                    using(var held=new FileStream(dbPath,FileMode.Open,FileAccess.Read,FileShare.None)){
                        engine.Change(db=>db.Save(docs[1]),false).Wait();
                        Assert(engine.Error!="" && !engine.Recording,"Mất quyền ghi dừng bộ ghi");
                    }
                }
                using(var db=new MemoryStore())Assert(db.Last()==tick.AddMinutes(-2),"Giữ lịch sử đã chốt sau lỗi");
                using(var engine=new ActivityRecorder(prefs,focusTest,x=>source)){
                    engine.Pulse();engine.Read(DateTime.MinValue,DateTime.MaxValue,true).Wait();
                    tick=tick.AddSeconds(2);engine.Pulse();
                    var retry=engine.Read(DateTime.MinValue,DateTime.MaxValue,true).Result;
                    Assert(retry.Rows.Count==2 && retry.Rows.Sum(x=>x.Seconds)==62 && engine.Error=="","Mở lại sau lỗi và ghi tiếp đúng một lần");
                }
            }finally{Clock.UtcNowSource=realClock;}
        }finally{Store.DataDir=old;}
    }
}
}
