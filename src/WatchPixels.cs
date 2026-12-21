using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Runtime.InteropServices;

namespace CamWidget {
internal static class WatchPixels {
    static string Folder {get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"lib");}}
    public static string Missing(){
        foreach(var name in new[]{"CamReader.exe","Tesseract.dll","x64\\tesseract50.dll","x64\\leptonica-1.82.0.dll","tessdata\\vie.traineddata","tessdata\\eng.traineddata"})
            if(!File.Exists(Path.Combine(Folder,name)))return "Thiếu lib\\"+name+" · giải nén lại thư mục lib.";
        return "";
    }
    public static int[] Grid(Bitmap image){
        double scale=Math.Min(1,180.0/Math.Max(image.Width,image.Height));
        int width=Math.Max(1,(int)Math.Round(image.Width*scale));
        int height=Math.Max(1,(int)Math.Round(image.Height*scale));
        var cells=new int[width*height];
        using(var thumb=new Bitmap(width,height,PixelFormat.Format32bppRgb)){
            using(var edges=new ImageAttributes())
            using(var g=Graphics.FromImage(thumb)){
                // Extend the edge pixels so the filter never blends a solid region with black.
                edges.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                g.DrawImage(image,new Rectangle(0,0,width,height),0,0,image.Width,image.Height,GraphicsUnit.Pixel,edges);
            }
            var data=thumb.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try{Marshal.Copy(data.Scan0,cells,0,cells.Length);}
            finally{thumb.UnlockBits(data);}
        }
        return cells;
    }
    internal static Action<Process> ObserveHelper=null;
    public static string Read(Bitmap image,CancellationToken token){
        if(Missing()!="")throw new FileNotFoundException();
        token.ThrowIfCancellationRequested();
        var info=new ProcessStartInfo(Path.Combine(Folder,"CamReader.exe"),"--watch"){
            WorkingDirectory=Folder,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true};
        using(var buffer=new MemoryStream()){
            image.Save(buffer,ImageFormat.Png);
            token.ThrowIfCancellationRequested();
            using(var process=Process.Start(info)){
                if(ObserveHelper!=null)ObserveHelper(process);
                var output=process.StandardOutput.ReadToEndAsync();
                process.BeginErrorReadLine();
                Action stop=()=>{try{if(!process.HasExited)process.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}};
                using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token))
                using(limit.Token.Register(stop)){
                    limit.CancelAfter(4000);
                    try{
                        using(var pipe=new BinaryWriter(process.StandardInput.BaseStream)){
                            pipe.Write((int)buffer.Length);
                            buffer.WriteTo(pipe.BaseStream);
                        }
                        process.WaitForExit();
                        token.ThrowIfCancellationRequested();
                        if(limit.IsCancellationRequested)throw new TimeoutException();
                        if(process.ExitCode==4)return "";
                        if(process.ExitCode!=0)throw new InvalidDataException();
                        return Encoding.UTF8.GetString(Convert.FromBase64String(output.Result.Trim()));
                    }catch(IOException){
                        token.ThrowIfCancellationRequested();
                        if(limit.IsCancellationRequested)throw new TimeoutException();
                        throw;
                    }finally{stop();}
                }
            }
        }
    }
    public static WatchSample Measure(Bitmap image,WatchRule rule,CancellationToken token){
        var result=new WatchSample();
        if(!rule.UsesOcr)result.Pixels=Grid(image);
        else{
            try{
                result.Text=Read(image,token);
                if(result.Text=="")result.Error="OCR chưa chắc · khoanh thêm lề và chữ rõ hơn";
            }catch(TimeoutException){result.Error="OCR quá 4 giây · chọn vùng nhỏ hơn";result.Lost=true;}
            catch(FileNotFoundException){result.Error=Missing();result.Lost=true;}
            catch(IOException){result.Error="OCR chưa sẵn sàng · kiểm tra thư mục lib";result.Lost=true;}
        }
        return result;
    }
}
}
