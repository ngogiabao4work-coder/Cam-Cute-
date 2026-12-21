using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace CamWidget {
internal sealed class CodexRegistration {
    internal static readonly string[] Events={"UserPromptSubmit","PermissionRequest","Stop","Interrupt"};
    readonly string file,helper;

    internal static CodexRegistration Local(){
        string home=Environment.GetEnvironmentVariable("CODEX_HOME");
        if(String.IsNullOrWhiteSpace(home))
            home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
        return new CodexRegistration(Path.Combine(home,"hooks.json"),
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"CamCodexHook.exe"));
    }
    internal CodexRegistration(string file,string helper){
        this.file=file;
        this.helper=helper;
    }

    internal string Command {
        get {
            var path=helper.Replace('\\','/');
            if(!Regex.IsMatch(path,@"^[A-Za-z]:/[\p{L}\p{M}\p{N} _./()\-]+$"))
                throw new InvalidOperationException("Đường dẫn Cam chứa ký tự đặc biệt.");
            if(path.IndexOfAny(new[]{' ','(',')'})>=0)path="\""+path+"\"";
            return path+" "+CodexSignal.Switch;
        }
    }

    static object[] ArrayOf(Map parent,string key){
        if(!parent.ContainsKey(key))return new object[0];
        var array=parent[key] as object[];
        if(array==null)throw new InvalidDataException();
        return array;
    }

    bool Ours(object entry){
        Map handler=entry as Map;
        return handler!=null && (Store.Val(handler,"type") as string)=="command"
            && String.Equals(Store.Val(handler,"command") as string,Command,StringComparison.OrdinalIgnoreCase);
    }

    internal int Installed(){
        if(!File.Exists(file))return 0;
        var data=Store.ReadJson(file);
        var hooks=Store.Val(data,"hooks") as Map;
        if(hooks==null)return 0;
        return Events.Count(name=>ArrayOf(hooks,name).Cast<Map>().Any(group=>ArrayOf(group,"hooks").Any(Ours)));
    }

    internal void Configure(bool install){
        if(install && !File.Exists(helper))throw new FileNotFoundException();
        bool exists=File.Exists(file);
        if(!install && !exists)return;
        string original=exists?Store.ReadText(file):null;
        var data=Store.ReadJson(file)??new Map();
        Map hooks;
        if(!data.ContainsKey("hooks"))data["hooks"]=new Map();
        hooks=data["hooks"] as Map;
        if(hooks==null)throw new InvalidDataException();

        bool changed=false;
        foreach(string name in Events){
            var groups=new List<object>();
            bool present=false;
            foreach(Map group in ArrayOf(hooks,name)){
                var handlers=ArrayOf(group,"hooks");
                if(handlers.Any(Ours)){
                    present=true;
                    if(!install){
                        changed=true;
                        var rest=handlers.Where(handler=>!Ours(handler)).ToArray();
                        if(rest.Length==0)continue;
                        group["hooks"]=rest;
                    }
                }
                groups.Add(group);
            }
            if(install && !present){
                var handler=new Map{{"type","command"},{"command",Command},{"timeout",3}};
                groups.Add(new Map{{"hooks",new[]{handler}}});
                changed=true;
            }
            if(groups.Count>0)hooks[name]=groups.ToArray();
            else if(present)hooks.Remove(name);
        }
        if(!changed)return;
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string temp=file+".cam-"+Guid.NewGuid().ToString("N");
        try{
            File.WriteAllText(temp,Store.Json(data),new System.Text.UTF8Encoding(false));
            if(!exists){File.Move(temp,file);return;}
            if(Store.ReadText(file)!=original)throw new IOException("hooks.json changed");
            // Preserve the pre-install file locally. Never change Codex's trust decisions.
            string backup=file+".before-cam";
            File.Replace(temp,file,install && !File.Exists(backup)?backup:null);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
}
