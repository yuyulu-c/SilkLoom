using System;
using System.Linq;
using System.IO;

class ExtraTests {
    static void Check(bool b,string note){if(!b)throw new Exception(note);}
    static void Main(string[] args) {
        AppDomain.CurrentDomain.UnhandledException+=(sender,ev)=>{
            var ex=(Exception)ev.ExceptionObject;
            Console.WriteLine(ex.GetType().Name+" "+ex.Message+" "+ex.StackTrace);
        };
        var temp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"))).FullName;
        var extra=new Extras{One=true,Geo=3,Shards=5,Speed=1.5f,Equip=true,Keep=true,Unlimited=true,Cargo=true,Easy=true,Quiet=true};
        extra.Store(temp);
        var v=Extras.Read(temp);
        Check(v.Gain(20,0,0)==60 && v.Gain(30,1,0)==150 && v.Gain(-10,0,10)==-10 && v.Gain(100,0,int.MaxValue-2)==2,"currency");
        Check(v.Damage(3)==1 && v.Damage(0)==0 && v.Quiet && v.Speed==1.5f && v.Equip && v.Unlimited && v.Cargo && v.Keep && v.Easy,"settings");
        Check(extra.Signature(false)==v.Signature(false) && v.Signature(true)!=v.Signature(false),"settings receipt");
        Check(Extras.BiteDelay(6f)==.35f && Extras.BiteDelay(.1f)==.1f && Extras.HookWindow(.4f)==3 && Extras.HookWindow(4f)==4,"bite window");
        Check(Extras.AssistCatch("Flop") && !Extras.AssistCatch("NoReelbugs") && !Extras.AssistCatch("Boss") && !Extras.AssistCatch("SnaggedItem"),"fishing exclusions");
        var retry=new LocketRetry();
        var pool=new object();
        Check(!retry.Allow(pool,1,true) && !retry.Allow(pool,2,true) && retry.Allow(pool,3,true),"blue lure retry");
        Check(!retry.Allow(pool,4,true) && !retry.Allow(pool,5,true) && !retry.Allow(pool,6,false),"exclude special catch");
        Check(!retry.Allow(pool,12,true) && !retry.Allow(pool,13,true) && !retry.Allow(new object(),14,true),"retry isolation");
        Check(Item.ResetLure("HasLocketLure",2) && !Item.ResetLure("HasLocketLure",1) && Item.ResetLure("Linecaster",1),"lure selection");
        Check(Journal.Entries.Where(j=>j.Kind=="Wish").Select(j=>j.Id).Distinct().Count()==78,"wishes");
        Check(ProgressReport.ValidWishes(new string('?',78)) && !ProgressReport.ValidWishes("") &&
            !ProgressReport.ValidWishes(new string('-',77)) && !ProgressReport.ValidWishes(new string('x',78)),"wish report");
        foreach(var w in ProgressReport.Wishes) {
            Check(ProgressReport.CanCompleteWish(w.Id,"?",false,false) && ProgressReport.CanCompleteWish(w.Id,"-",true,false),"force wish");
            Check(!ProgressReport.CanCompleteWish(w.Id,"?",true,false) && !ProgressReport.CanCompleteWish(w.Id,"-",false,false) &&
                !ProgressReport.CanCompleteWish(w.Id,"+",true,true),"stale or completed wish");
        }
        Check(!ProgressReport.CanCompleteWish("Unknown","?",false,false),"unknown wish");
        Bridge.Write(temp,"extras","0","1","0","0","2","4");
        Check(Extras.Read(temp).Easy && Extras.Read(temp).Speed==1,"migration");
        Extras.SetJump(temp,true);
        Check(Extras.Jump(temp) && !Extras.ParseSpeed("NaN",out _) && !Extras.ParseSpeed("11",out _),"jump/speed");
        Check(Journal.Entries.Length==439 && Journal.Entries.All(j=>!string.IsNullOrWhiteSpace(j.Label)),"entries");
        Check(Journal.All.Select(x=>x.Id).Distinct().Count()==265 && Journal.All.All(x=>x.Target>0),"catalog");
        var progress=new ProgressReport{HasBook=true};
        foreach(var j in ProgressReport.Books)progress.Counts.Add(j,j.Target);
        progress.Owned.UnionWith(Item.All);
        progress.Pinned.UnionWith(Item.All.Where(x=>x.Passive));
        var report=progress.Encode("session").Split('|');
        var live=ProgressReport.Decode(report,"session");
        Check(live!=null && live.HasBook && live.Owned.SetEquals(Item.All) && live.Pinned.SetEquals(progress.Pinned) &&
            live.Counts.Count==361 && live.Counts.All(x=>x.Value==x.Key.Target),"progress round trip");
        Check(ProgressReport.Decode(report,"stale")==null,"session");
        report[1]="1.1.1";
        Check(ProgressReport.Decode(report,"session")==null,"version");
        Check(ProgressReport.Items(string.Join(",",Item.All.Select(x=>x.Id))).Length==92,"all equipment");
        foreach(var group in ProgressReport.Books.GroupBy(j=>j.Group))
            Check(ProgressReport.Entries(group.Key,string.Join(",",group.Select(j=>j.Id))).SequenceEqual(group),"group "+group.Key);
        try{ProgressReport.Items("Compass,Unknown");throw new Exception("bad grant");}catch(InvalidDataException){}
        try{ProgressReport.Entries("猎人图鉴","Ant Trapper");throw new Exception("bad record");}catch(InvalidDataException){}
        foreach(var i in new[]{1,3}) {
            var file=Path.Combine(temp,"user"+i+".dat");
            File.Copy(Path.Combine(args[0],Path.GetFileName(file)),file);
            var s=new Save(file,i);
            var original=File.ReadAllBytes(file);
            var backup=s.BackupLatest();
            Check(backup==s.BackupLatest() && File.ReadAllBytes(backup).SequenceEqual(original) &&
                File.ReadAllBytes(file).SequenceEqual(original),"backup integrity");
            var initial=s.JournalCounts();
            var sample=Journal.All.First(j=>!initial.ContainsKey(j.Id));
            void CommitCopy(Save source,byte[] bytes) {
                var before=File.ReadAllBytes(file);
                var path=source.Commit(bytes);
                Check(path!=null && File.ReadAllBytes(path).SequenceEqual(before) && File.ReadAllBytes(file).SequenceEqual(bytes),"offline commit");
            }
            CommitCopy(s,s.CollectionPlan(new[]{sample}));
            var updated=new Save(file,i);
            Check(updated.JournalCounts().Count==initial.Count+1 && updated.HasBook,"single");
            var all=updated.JournalPlan(Journal.All);
            CommitCopy(updated,all);
            try{s.Commit(s.CollectionPlan(Journal.All));throw new Exception("stale snapshot");}catch(IOException){}
            Check(File.ReadAllBytes(file).SequenceEqual(all),"stale journal protection");
            var final=new Save(file,i);
            var counts=final.JournalCounts();
            Check(Journal.All.All(j=>counts[j.Id]>=j.Target) && initial.All(x=>counts[x.Key]>=x.Value),"threshold");
            Check(final.JournalPlan(Journal.All).SequenceEqual(all),"idempotence");
            var wish=final.Progress().Keys.First(j=>j.Kind=="Wish");
            Check(final.Progress().Keys.Count(j=>j.Kind=="Wish")==78,"all wishes visible offline");
            try{final.CollectionPlan(new[]{wish});throw new Exception("offline wish");}catch(InvalidDataException){}
            foreach(string category in new[]{"钓鱼图鉴","安全屋图鉴"}) {
                var before=final.Progress();
                var group=before.Keys.Where(j=>j.Group==category).ToArray();
                var single=group.FirstOrDefault(j=>before[j]==0);
                if(single==null) {
                    Check(group.Length>0 && final.CollectionPlan(group).SequenceEqual(File.ReadAllBytes(file)),"completed "+category);
                    continue;
                }
                var one=final.CollectionPlan(new[]{single});
                CommitCopy(final,one);
                final=new Save(file,i);
                var after=final.Progress();
                Check(after[single]==1 && before.Where(x=>x.Key.Group!=category).All(x=>after[x.Key]==x.Value),"single "+category);
                var full=final.CollectionPlan(group);
                if(!full.SequenceEqual(File.ReadAllBytes(file)))CommitCopy(final,full);
                final=new Save(file,i);
                var complete=final.Progress();
                Check(group.All(j=>complete[j]==1) && final.CollectionPlan(group).SequenceEqual(full),category);
            }
            Console.WriteLine("PASS: slot "+i+", "+initial.Count+" -> "+counts.Count);
        }
    }
}
