using System;
using System.Linq;
using System.IO;

class ExtraTests {
    static void Check(bool b,string note){if(!b)throw new Exception(note);}
    static void Main(string[] args) {
        var temp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"))).FullName;
        var extra=new Extras{One=true,Geo=3,Shards=5,Speed=1.5f,Equip=true,Keep=true,Unlimited=true,Cargo=true,Easy=true,Quiet=true};
        extra.Store(temp);
        var v=Extras.Read(temp);
        Check(v.Gain(20,0,0)==60 && v.Gain(30,1,0)==150 && v.Gain(-10,0,10)==-10 && v.Gain(100,0,int.MaxValue-2)==2,"currency");
        Check(v.Damage(3)==1 && v.Damage(0)==0 && v.Quiet && v.Speed==1.5f && v.Equip && v.Unlimited && v.Cargo && v.Keep && v.Easy,"settings");
        Bridge.Write(temp,"extras","0","1","0","0","2","4");
        Check(Extras.Read(temp).Easy && Extras.Read(temp).Speed==1,"migration");
        Extras.SetJump(temp,true);
        Check(Extras.Jump(temp) && !Extras.ParseSpeed("NaN",out _) && !Extras.ParseSpeed("11",out _),"jump/speed");
        Check(Journal.Entries.Length==439 && Journal.Entries.All(j=>!string.IsNullOrWhiteSpace(j.Label)),"entries");
        Check(Journal.All.Select(x=>x.Id).Distinct().Count()==265 && Journal.All.All(x=>x.Target>0),"catalog");
        foreach(var i in new[]{1,3}) {
            var file=Path.Combine(temp,"user"+i+".dat");
            File.Copy(Path.Combine(args[0],Path.GetFileName(file)),file);
            var s=new Save(file,i);
            var initial=s.JournalCounts();
            var sample=Journal.All.First(j=>!initial.ContainsKey(j.Id));
            File.WriteAllBytes(file,s.JournalPlan(new[]{sample}));
            var updated=new Save(file,i);
            Check(updated.JournalCounts().Count==initial.Count+1 && updated.HasBook,"single");
            var all=updated.JournalPlan(Journal.All);
            File.WriteAllBytes(file,all);
            var final=new Save(file,i);
            var counts=final.JournalCounts();
            Check(Journal.All.All(j=>counts[j.Id]>=j.Target) && initial.All(x=>counts[x.Key]>=x.Value),"threshold");
            Check(final.JournalPlan(Journal.All).SequenceEqual(all),"idempotence");
            foreach(string category in new[]{"钓鱼图鉴","安全屋图鉴","祈愿"}) {
                var before=final.Progress();
                var group=before.Keys.Where(j=>j.Group==category).ToArray();
                var single=group.First(j=>before[j]==0);
                var one=final.CollectionPlan(new[]{single});
                File.WriteAllBytes(file,one);
                final=new Save(file,i);
                var after=final.Progress();
                Check(after[single]==1 && before.Where(x=>x.Key.Group!=category).All(x=>after[x.Key]==x.Value),"single "+category);
                if(category=="祈愿") {
                    try{final.CollectionPlan(new[]{single});throw new Exception("repeat");}catch(InvalidOperationException){}
                    continue;
                }
                var full=final.CollectionPlan(group);
                File.WriteAllBytes(file,full);
                final=new Save(file,i);
                var complete=final.Progress();
                Check(group.All(j=>complete[j]==1) && final.CollectionPlan(group).SequenceEqual(full),category);
            }
            Console.WriteLine("PASS: slot "+i+", "+initial.Count+" -> "+counts.Count);
        }
    }
}
