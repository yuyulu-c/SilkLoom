using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using Obj = System.Collections.Generic.Dictionary<string,object>;

public sealed partial class Save {
    static readonly byte[] Header={0,1,0,0,0,255,255,255,255,1,0,0,0,0,0,0,0,6,1,0,0,0};
    static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);
    static byte[] Crypt(byte[] bytes,bool encrypt) {
        using(var aes=Aes.Create()) {
            aes.Key=Encoding.ASCII.GetBytes("UKu52ePUBwetZ9wNX88o54dnfKRu0T1l");
            aes.Mode=CipherMode.ECB;
            using(var transform=encrypt?aes.CreateEncryptor():aes.CreateDecryptor())
                return transform.TransformFinalBlock(bytes,0,bytes.Length);
        }
    }
    static string Decode(byte[] bytes) {
        using(var reader=new BinaryReader(new MemoryStream(bytes),Utf)) {
            if(!reader.ReadBytes(Header.Length).SequenceEqual(Header)) throw new InvalidDataException("非标准 PC 存档。");
            var data=Convert.FromBase64String(reader.ReadString());
            if(reader.ReadByte()!=11 || reader.BaseStream.Position!=bytes.Length) throw new InvalidDataException("存档不完整。");
            return Utf.GetString(Crypt(data,false));
        }
    }
    static byte[] Encode(string text) {
        using(var stream=new MemoryStream())
        using(var w=new BinaryWriter(stream,Utf)) {
            w.Write(Header);
            w.Write(Convert.ToBase64String(Crypt(Utf.GetBytes(text),true)));
            w.Write((byte)11);
            return stream.ToArray();
        }
    }
    readonly JavaScriptSerializer json=new JavaScriptSerializer {MaxJsonLength=32000000};
    readonly byte[] original;
    readonly string raw;
    readonly Obj player;
    public readonly string FilePath, Version;
    public readonly int Slot;
    public readonly TimeSpan Time;
    public string BackupPath => Path.Combine(Path.GetDirectoryName(FilePath),"SilkLoom_Backups","user"+Slot);
    public static bool Running => Process.GetProcessesByName("Hollow Knight Silksong").Any();
    public Save(string file,int slot):this(file,slot,File.ReadAllBytes(file)) {}
    Save(string file,int slot,byte[] bytes) {
        FilePath=file; Slot=slot; original=bytes;
        raw=Decode(bytes);
        player=(Obj)((Obj)json.DeserializeObject(raw))["playerData"];
        if(slot<1 || slot>4 || Convert.ToInt32(player["profileID"])!=slot)
            throw new InvalidDataException("存档编号不符。");
        Version=(string)player["version"];
        Time=TimeSpan.FromSeconds(Convert.ToDouble(player["playTime"]));
        foreach(string key in new[]{"ToolEquips","Tools","ExtraToolEquips","ToolLiquids"}) {
            var entries=Read(player,key);
            if(entries.Select(Name).Distinct().Count()!=entries.Count) throw new InvalidDataException(key+" 存在重复项，已停止。");
        }
    }
    static List<Obj> Read(Obj p,string key) => ((object[])((Obj)p[key])["savedData"]).Cast<Obj>().ToList();
    static string Name(Obj o) => (string)o["Name"];
    static Obj Data(Obj o) => (Obj)o["Data"];
    static Obj Add(List<Obj> rows,string name,Obj data) {
        rows.Add(new Obj{{"Name",name},{"Data",data}});
        return data;
    }
    static Obj Find(List<Obj> rows,string name) {
        var entry=rows.FirstOrDefault(r=>Name(r)==name);
        return entry==null?null:Data(entry);
    }
    bool Flag(string key) => player.ContainsKey(key) && player[key] is bool;
    public bool Supported(Item i) => (!i.Dlc || player.ContainsKey("upgradedSeafarerCrest")) &&
        (!i.Ability || (Flag(i.Id) && (i.Seen==null || Flag(i.Seen)) && (i.Skill==null || Flag("hasSilkSpecial"))));
    public bool Owned(Item i) {
        if(i.Ability) {
            if(!Supported(i) || !(bool)player[i.Id]) return false;
            if(i.Skill==null) return true;
            if(!(bool)player["hasSilkSpecial"]) return false;
        }
        var d=Find(Read(player,i.Crest?"ToolEquips":"Tools"),i.Skill??i.Id);
        return d!=null && Equals(d["IsUnlocked"],true) && (i.Crest || !Equals(d["IsHidden"],true));
    }
    public bool Active(Item i) {
        var d=Find(Read(player,"ExtraToolEquips"),i.Key);
        return i.Passive && d!=null && (string)d["EquippedTool"]==i.Id;
    }
    public static IEnumerable<Item> Expand(IEnumerable<Item> requested)=>Item.Expand(requested);
    public byte[] Plan(IEnumerable<Item> grants,HashSet<Item> active,IEnumerable<Item> revokes=null) {
        if(Mode==2) throw new InvalidOperationException("请先使用钢魂恢复。");
        if(active.Any(i=>!i.Passive)) throw new InvalidDataException("仅限蓝色和黄色护符。");
        var p=(Obj)((Obj)json.DeserializeObject(raw))["playerData"];
        var tools=Read(p,"Tools"); var crests=Read(p,"ToolEquips");
        var extra=Read(p,"ExtraToolEquips"); var drinks=Read(p,"ToolLiquids");
        var keys=new HashSet<string>{"ToolEquips","Tools","ExtraToolEquips","ToolLiquids","CurrentCrestID","upgradedSeafarerCrest"};
        var remove=new HashSet<Item>(revokes??Enumerable.Empty<Item>());
        var acquire=Expand(grants.Concat(active.Where(x=>!Active(x)))).ToArray();
        if(remove.Overlaps(active) || remove.Any(i=>!Supported(i)))throw new InvalidDataException("收回项不可用或仍在常驻。");
        var fallback=Item.CheckRemoval(remove,acquire,Owned,(string)p["CurrentCrestID"]);
        if(remove.Any(i=>i.Crest) && p.ContainsKey("IsCurrentCrestTemp") && Equals(p["IsCurrentCrestTemp"],true))
            throw new InvalidOperationException("临时配装中不能收回纹章。");
        p["CurrentCrestID"]=fallback;
        if(p.ContainsKey("PreviousCrestID") && remove.Any(i=>i.Crest && Equals(p["PreviousCrestID"],i.Id))) {
            p["PreviousCrestID"]=fallback;
            keys.Add("PreviousCrestID");
        }
        // Clear only the equipment reference. Slot locks and unlock progress belong to the save.
        void Unequip(string id) {
            var slots=crests.Select(Data).Where(d=>d.ContainsKey("Slots") && d["Slots"]!=null)
                .SelectMany(d=>((object[])d["Slots"]).Cast<Obj>()).Concat(extra.Where(e=>Name(e)=="Defend1" || Name(e)=="Explore1").Select(Data));
            foreach(var slot in slots)
                if(slot.ContainsKey("EquippedTool") && Equals(slot["EquippedTool"],id))slot["EquippedTool"]="";
        }
        foreach(var i in remove.Where(Owned)) {
            if(i.Ability) {
                keys.Add(i.Id);
                p[i.Id]=false;
            }
            if(p.ContainsKey("LinecasterToolState") && Item.ResetLure(i.Id,Convert.ToInt32(p["LinecasterToolState"]))) {
                p["LinecasterToolState"]=0;
                keys.Add("LinecasterToolState");
            }
            if(i.Crest) {
                Find(crests,i.Id)["IsUnlocked"]=false;
                if(i.Id=="Seafarer_v2")p["upgradedSeafarerCrest"]=false;
            } else if(i.ToolId!=null) {
                Unequip(i.ToolId);
                Find(tools,i.ToolId)["IsUnlocked"]=false;
            }
        }
        void Enable(string field) {
            if(field==null || Equals(p[field],true)) return;
            keys.Add(field);
            p[field]=true;
        }
        foreach(var i in acquire) {
            if(!Supported(i)) throw new InvalidOperationException("请先在新版游戏内载入并保存此存档。");
            if(Owned(i)) continue;
            if(i.Crest) {
                var d=Find(crests,i.Id)??Add(crests,i.Id,new Obj{{"DisplayNewIndicator",false}});
                d["IsUnlocked"]=true;
                if(i.Id=="Seafarer_v2") p["upgradedSeafarerCrest"]=true;
                string current=(string)p["CurrentCrestID"];
                if((i.Id=="Hunter_v3" && (current=="Hunter" || current=="Hunter_v2")) ||
                   (i.Id=="Hunter_v2" && current=="Hunter") || (i.Id=="Seafarer_v2" && current=="Seafarer"))
                    p["CurrentCrestID"]=i.Id;
            } else {
                if(i.Ability) {
                    Enable(i.Id);
                    Enable(i.Seen);
                    if(i.Skill==null) continue;
                    Enable("hasSilkSpecial");
                }
                var d=Find(tools,i.Skill??i.Id)??Add(tools,i.Skill??i.Id,new Obj {
                    {"HasBeenSeen",true},{"HasBeenSelected",false},{"AmountLeft",i.Amount}});
                d["IsUnlocked"]=true; d["IsHidden"]=false;
                if((i.Id=="Flea Brew" || i.Id=="Lifeblood Syringe") && Find(drinks,i.Id)==null)
                    Add(drinks,i.Id,new Obj{{"RefillsLeft",20},{"SeenEmptyState",false},{"UsedExtra",false}});
            }
        }
        foreach(var i in Item.All.Where(x=>x.Passive && Active(x)!=active.Contains(x))) {
            var record=Find(extra,i.Key);
            if(record!=null && !string.IsNullOrEmpty((string)record["EquippedTool"]) && !Active(i))
                throw new InvalidDataException("常驻项名称冲突："+i.Label);
            extra.RemoveAll(x=>Name(x)==i.Key);
            if(!active.Contains(i)) continue;
            Add(extra,i.Key,new Obj{{"EquippedTool",i.Id},{"IsUnlocked",false}});
            Unequip(i.Id);
        }
        if(remove.Any(i=>i.Skill!=null) && !Item.All.Any(i=>i.Skill!=null && p.ContainsKey(i.Id) && Equals(p[i.Id],true))) {
            p["hasSilkSpecial"]=false;
            keys.Add("hasSilkSpecial");
        }
        ((Obj)p["Tools"])["savedData"]=tools;
        ((Obj)p["ToolEquips"])["savedData"]=crests;
        ((Obj)p["ExtraToolEquips"])["savedData"]=extra;
        ((Obj)p["ToolLiquids"])["savedData"]=drinks;
        return Patch(p,keys);
    }
    byte[] Patch(Obj p,IEnumerable<string> keys) {
        // Replace exact sections only. Never reformat unrelated Unity numbers or world state.
        string updated=raw;
        foreach(string key in keys) {
            if(!p.ContainsKey(key)) continue;
            string prefix=json.Serialize(key)+":", before=prefix+json.Serialize(player[key]), after=prefix+json.Serialize(p[key]);
            if(before==after) continue;
            int at=updated.IndexOf(before,StringComparison.Ordinal);
            if(at<0 || at!=updated.LastIndexOf(before,StringComparison.Ordinal))
                throw new InvalidDataException("存档结构不匹配，未写入："+key);
            updated=updated.Remove(at,before.Length).Insert(at,after);
        }
        var output=Encode(updated);
        var check=new Save(FilePath,Slot,output);
        if(check.raw!=updated || json.Serialize(check.player)!=json.Serialize(p)) throw new IOException("写入前校验失败。");
        return output;
    }
    // A live edit backs up the last valid disk save, not the unsaved session.
    public string BackupLatest() {
        var disk=new Save(FilePath,Slot);
        if(disk.Mode==2 || disk.Mode!=Mode)throw new IOException("存档模式已变化，请刷新后重试。");
        Directory.CreateDirectory(BackupPath);
        string last=Directory.GetFiles(BackupPath,"*.dat").OrderByDescending(x=>x).FirstOrDefault();
        if(last!=null && File.ReadAllBytes(last).SequenceEqual(disk.original))return last;
        var path=Path.Combine(BackupPath,DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff")+".dat");
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllBytes(temp,disk.original);
            if(!File.ReadAllBytes(temp).SequenceEqual(disk.original))throw new IOException("备份校验失败。");
            File.Move(temp,path);
            return path;
        } finally {if(File.Exists(temp))File.Delete(temp);}
    }
    public string Commit(byte[] bytes) {
        if(original.SequenceEqual(bytes)) return null;
        var check=new Save(FilePath,Slot,bytes);
        if(check.Version!=Version) throw new IOException("不能跨游戏版本恢复。");
        if((Mode==0)!=(check.Mode==0)) throw new IOException("不能混用普通与钢魂存档。");
        return Install(FilePath,BackupPath,original,bytes);
    }
    static string Install(string FilePath,string BackupPath,byte[] original,byte[] bytes) {
        if(Running) throw new IOException("请完全退出丝之歌再写入。");
        Directory.CreateDirectory(BackupPath);
        string suffix=DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff");
        string backup=Path.Combine(BackupPath,suffix+".dat");
        string tmp=FilePath+"."+Guid.NewGuid().ToString("N")+".tmp";
        using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write)) {
            stream.Write(bytes,0,bytes.Length); stream.Flush(true);
        }
        try {
            if(!File.ReadAllBytes(tmp).SequenceEqual(bytes)) throw new IOException("临时文件校验失败。");
            if(Running || (original==null ? File.Exists(FilePath) : !File.ReadAllBytes(FilePath).SequenceEqual(original)))
                throw new IOException("存档发生变化或游戏正在运行。请退出游戏并刷新。");
            if(original==null) File.Move(tmp,FilePath);
            else File.Replace(tmp,FilePath,backup);
            if((original!=null && !File.ReadAllBytes(backup).SequenceEqual(original)) || !File.ReadAllBytes(FilePath).SequenceEqual(bytes))
                throw new IOException("写入后校验失败。备份："+backup);
            return original==null?null:backup;
        } finally { if(File.Exists(tmp)) File.Delete(tmp); }
    }
}
