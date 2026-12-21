using System;
using System.IO;
using System.Text;
using Tesseract;

// One bounded, in-memory request per process. No screen or profile access here.
internal static class Reader {
    static int Watch(){
        using(var input=new BinaryReader(Console.OpenStandardInput())){
            int length=input.ReadInt32();
            if(length<=0 || length>9000000)return 2;
            using(var engine=new TesseractEngine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tessdata"),"vie+eng",EngineMode.LstmOnly))
            using(var image=Pix.LoadFromMemory(input.ReadBytes(length)))
            using(var page=engine.Process(image,PageSegMode.SingleBlock)){
                if(page.GetMeanConfidence()<0.70f)return 4;
                using(var iterator=page.GetIterator()){
                    iterator.Begin();
                    do{
                        Tesseract.Rect box;
                        if(iterator.TryGetBoundingBox(PageIteratorLevel.Word,out box) &&
                           (box.X1<=1 || box.Y1<=1 || box.X2>=image.Width-1 || box.Y2>=image.Height-1 ||
                            iterator.GetConfidence(PageIteratorLevel.Word)<45))return 4;
                    }while(iterator.Next(PageIteratorLevel.Word));
                }
                var value=page.GetText().Trim();
                if(value.Length==0 || value.Length>512)return 4;
                Console.WriteLine(Convert.ToBase64String(Encoding.UTF8.GetBytes(value)));
                return 0;
            }
        }
    }
    static int Main(string[] args){
        if(args.Length!=1 || args[0]!="--watch")return 2;
        try{return Watch();}
        catch(Exception){return 3;}
    }
}
