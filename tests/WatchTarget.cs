using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

class WatchTarget : Form {
    [DllImport("user32.dll")]static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr ins,int x,int y,int w,int size,int flags);
    string text="Loading";
    WatchTarget(int left){
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.Manual;
        Bounds=new Rectangle(left,100,400,160);
        ShowInTaskbar=true;
        TopMost=true;DoubleBuffered=true;
        Shown+=(o,e)=>{
            Console.WriteLine(Handle.ToInt64());
            Task.Run(()=>{
                string line;
                while((line=Console.ReadLine())!=null){
                    string cmd=line;
                    Invoke(new Action(()=>{
                        if(cmd=="move")Left+=12;
                        else if(cmd=="min")WindowState=FormWindowState.Minimized;
                        else if(cmd=="restore"){WindowState=FormWindowState.Normal;Left=left;}
                        else text=cmd;
                        if(cmd!="min")SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,19);
                        if(cmd=="restore"){TopMost=false;TopMost=true;BringToFront();}
                        Refresh();
                        Console.WriteLine("ok "+Handle.ToInt64());
                    }));
                }
                BeginInvoke(new Action(Close));
            });
        };
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.Clear(text=="green"?Color.FromArgb(34,197,94):text=="dark"?Color.FromArgb(40,40,40):Color.White);
        g.FillRectangle(Brushes.Red,0,0,400,4);
        g.FillRectangle(Brushes.Blue,0,156,400,4);
        g.FillRectangle(Brushes.Yellow,0,4,4,152);
        g.FillRectangle(Brushes.Lime,396,4,4,152);
        if(text!="green" && text!="dark"){
            using(var font=new Font("Segoe UI",32,FontStyle.Bold,GraphicsUnit.Pixel))
                g.DrawString(text,font,Brushes.Black,32,52);
        }
    }
    [STAThread]static void Main(string[] args){
        if(args.Length==1 && args[0]=="--watch"){
            System.Threading.Thread.Sleep(30000);
            return;
        }
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        Console.InputEncoding=System.Text.Encoding.UTF8;
        Application.Run(new WatchTarget(int.Parse(args[0])));
    }
}
