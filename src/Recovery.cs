using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Obj = System.Collections.Generic.Dictionary<string,object>;

public sealed partial class Save {
    public int Mode => (int)player["permadeathMode"];
    public string ModeText => Mode==2?"钢魂碎档":Mode==1?"钢魂":"普通";
    int Health => (int)player["health"];
    string Scene => (string)player["respawnScene"];
    byte[] Revive() {
        if(Mode!=2 || string.IsNullOrEmpty(Scene)) throw new InvalidDataException("不是可修复的钢魂碎档。");
        var p=(Obj)((Obj)json.DeserializeObject(raw))["playerData"];
        p["permadeathMode"]=1;
        if(Health<=0) {
            int max=(int)p["maxHealth"];
            if(max<=0) throw new InvalidDataException("生命上限异常。");
            p["health"]=max;
        }
        return Patch(p,new[]{"permadeathMode","health"});
    }
    // The game's restore point wraps a second encrypted document. Extract the
    // original save verbatim instead of reformatting Unity's floating point data.
    static byte[] FromPoint(byte[] outer) {
        var parser=new JavaScriptSerializer{MaxJsonLength=32000000};
        var root=(Obj)parser.DeserializeObject(Decode(outer));
        string inner=Decode(Convert.FromBase64String((string)root["data"]));
        var obj=(Obj)parser.DeserializeObject(inner);
        const string start="{\"saveGameData\":";
        int end=inner.LastIndexOf(",\"date\":",StringComparison.Ordinal);
        if(!inner.StartsWith(start,StringComparison.Ordinal) || end<=start.Length) throw new InvalidDataException();
        string text=inner.Substring(start.Length,end-start.Length);
        if(parser.Serialize(parser.DeserializeObject(text))!=parser.Serialize(obj["saveGameData"])) throw new InvalidDataException();
        return Encode(text);
    }
    public sealed class Recovery {
        public sealed class Choice {
            internal byte[] Bytes;
            public string Source, Description;
            public override string ToString()=>Description;
        }
        public readonly string Target, Status;
        public readonly List<Choice> Options=new List<Choice>();
        public readonly int Slot;
        readonly byte[] before;
        readonly Save current;
        readonly string backups;
        public bool Allowed=>current==null || current.Mode==2;
        public int Skipped {get;private set;}
        public Recovery(string dir,int slot) {
            if(slot<1 || slot>4) throw new ArgumentException("无效存档位。");
            Slot=slot;
            string stem="user"+slot;
            Target=Path.Combine(dir,stem+".dat");
            backups=Path.Combine(dir,"SilkLoom_Backups",stem);
            if(File.Exists(Target)) {
                before=File.ReadAllBytes(Target);
                string decoded=null;
                try { decoded=Decode(before); }
                catch(Exception e) when(e is InvalidDataException || e is IOException || e is FormatException || e is System.Security.Cryptography.CryptographicException || e is ArgumentException) {}
                // A readable but mismatched profile must never be treated as an empty slot.
                if(decoded!=null) current=new Save(Target,slot,before);
            }
            Status=current==null?(before==null?"主存档缺失":"主存档无法解密"):current.ModeText+"  /  "+Describe(current);
            if(current!=null && current.Mode==0) return;
            if(!Directory.Exists(dir)) return;
            var files=new List<string>();
            files.AddRange(Directory.GetFiles(dir,stem+".dat.bak*"));
            files.AddRange(Directory.GetFiles(dir,stem+"_*.dat"));
            if(Directory.Exists(backups)) files.AddRange(Directory.GetFiles(backups,"*.dat"));
            string points=Path.Combine(dir,"Restore_Points"+slot);
            if(Directory.Exists(points)) files.AddRange(Directory.GetFiles(points,"*restoreData*.dat"));
            foreach(string file in files.OrderByDescending(f=>File.GetLastWriteTimeUtc(f))) {
                try {
                    byte[] bytes=File.ReadAllBytes(file);
                    bool point=Path.GetDirectoryName(file)==points;
                    if(point) bytes=FromPoint(bytes);
                    var s=new Save(Target,slot,bytes);
                    if(s.Mode!=1 || s.Health<=0 || string.IsNullOrEmpty(s.Scene) ||
                       (current!=null && (s.Version!=current.Version || s.Time>current.Time))) {Skipped++;continue;}
                    if((before!=null && bytes.SequenceEqual(before)) || Options.Any(c=>c.Bytes.SequenceEqual(bytes))) continue;
                    string type=point?"游戏还原点":Path.GetDirectoryName(file)==backups?"客户端备份":"游戏备份";
                    Options.Add(new Choice{Bytes=bytes,Source=file,Description=type+"    "+File.GetLastWriteTime(file).ToString("yyyy-MM-dd HH:mm")+"    "+Describe(s)});
                } catch(Exception e) when(!(e is OutOfMemoryException)) { Skipped++; }
            }
            if(current!=null && current.Mode==2) {
                try {
                    Options.Add(new Choice{Source=Target,Bytes=current.Revive(),Description="直接修复碎档    保留当前进度    "+Describe(current)});
                } catch(InvalidDataException) {Skipped++;}
            }
        }
        static string Describe(Save s)=>$"{(int)s.Time.TotalHours}:{s.Time.Minutes:00}:{s.Time.Seconds:00}    {s.Scene}    v{s.Version}";
        public string Restore(Choice choice) {
            if(!Allowed || !Options.Contains(choice)) throw new InvalidOperationException("仅允许恢复钢魂碎档或缺失、损坏的存档。");
            var s=new Save(Target,Slot,choice.Bytes);
            if(s.Mode!=1 || s.Health<=0 || string.IsNullOrEmpty(s.Scene) || (current!=null && current.Version!=s.Version))
                throw new InvalidDataException("钢魂恢复校验失败。");
            return Install(Target,backups,before,choice.Bytes);
        }
    }
}
