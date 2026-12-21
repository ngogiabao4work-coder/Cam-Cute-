using System;
using System.Diagnostics;
using System.IO;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

namespace CamWidget {
internal static class WatchFaults {
    static void Verify(bool ok,string name){
        Console.WriteLine((ok?"PASS ":"FAIL ")+name);
        if(!ok)throw new InvalidOperationException(name);
    }

    [STAThread] static int Main(){
        string dir=AppDomain.CurrentDomain.BaseDirectory;
        string lib=Path.Combine(dir,"lib");
        if(Directory.Exists(lib) || !File.Exists(Path.Combine(dir,"test-only.flag")))return 2;
        using(var image=new Bitmap(2000,1000)){
            using(var g=Graphics.FromImage(image))g.Clear(Color.FromArgb(34,197,94));
            var rule=new WatchRule{Kind=WatchKind.Text,Phrase="Done"};
            var result=WatchPixels.Measure(image,rule,CancellationToken.None);
            Verify(result.Lost && result.Error.Contains("CamReader.exe"),"P04 missing reader");
            foreach(var mode in new[]{WatchKind.Quiet,WatchKind.Color,WatchKind.Image}){
                var clock=Stopwatch.StartNew();
                var sample=WatchPixels.Measure(image,new WatchRule{Kind=mode},CancellationToken.None);
                double coverage=WatchDetector.Coverage(sample.Pixels,0x22c55e);
                Verify(coverage>99,
                    "P04 no OCR 2000x1000 "+mode+" coverage="+coverage.ToString("F3")+"% ms="+clock.Elapsed.TotalMilliseconds.ToString("F2"));
            }
            Verify(WatchSource.SizeError(new Rectangle(0,0,2000,1001))!="" &&
                WatchSource.SizeError(new Rectangle(0,0,15,12))!="","G1 reject selection limits");
            Directory.CreateDirectory(Path.Combine(lib,"x64"));
            Directory.CreateDirectory(Path.Combine(lib,"tessdata"));
            File.Copy(Path.Combine(dir,"WatchTarget.exe"),Path.Combine(lib,"CamReader.exe"));
            foreach(var file in new[]{"Tesseract.dll","x64\\tesseract50.dll","x64\\leptonica-1.82.0.dll","tessdata\\eng.traineddata"})
                File.WriteAllText(Path.Combine(lib,file),"");
            Verify(WatchPixels.Missing().Contains("vie.traineddata"),"P04 missing Vietnamese");
            File.WriteAllText(Path.Combine(lib,"tessdata","vie.traineddata"),"");
            var duration=Stopwatch.StartNew();
            var job=Task.Run(()=>WatchPixels.Measure(image,rule,CancellationToken.None));
            int pulses=0;
            Cam.Pump(()=>{pulses++;return job.IsCompleted;});
            Verify(job.Result.Lost && job.Result.Error.Contains("4") && pulses>10 && duration.ElapsedMilliseconds<6000,
                "P04 hung child timed out ms="+duration.ElapsedMilliseconds+" dispatcher="+pulses);
        }
        return 0;
    }
}
}
