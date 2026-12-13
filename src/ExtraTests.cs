using System;
using System.Linq;
using System.IO;

class ExtraTests {
    static void Check(bool b,string note){if(!b)throw new Exception(note);}
    static void Main(string[] args) {
        var temp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"))).FullName;
        var extra=new Extras{One=true,Geo=3,Shards=5,Fast=true,Easy=true,Quiet=true};
        extra.Store(temp);
        var v=Extras.Read(temp);
        Check(v.Gain(20,0,0)==60 && v.Gain(30,1,0)==150 && v.Gain(-10,0,10)==-10 && v.Gain(100,0,int.MaxValue-2)==2,"currency");
        Check(v.Damage(3)==1 && v.Damage(0)==0 && v.Quiet && v.Fast && v.Easy,"settings");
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
            Console.WriteLine("PASS: slot "+i+", "+initial.Count+" -> "+counts.Count);
        }
    }
}
