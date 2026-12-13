using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

class Tests {
    static void Check(bool result) { if(!result) throw new Exception("Test assertion failed"); }
    public static void Main(string[] args) {
        var root=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"LoomTest-"+Guid.NewGuid().ToString("N"))).FullName;
        foreach(int slot in new[]{3,1,2,3}) {
            string name="user"+slot+".dat";
            var source=Path.Combine(args[0],name);
            if(slot==3 && File.Exists(Path.Combine(root,name))) source=Path.Combine(args[0],"Backup_20261213_before_unlock_3",name);
            var dest=Path.Combine(root,name);
            File.Copy(source,dest,true);
            var initial=File.ReadAllBytes(dest);
            var s=new Save(dest,slot);
            var all=Item.All.Where(s.Supported).ToArray();
            var active=new HashSet<Item>(all.Where(s.Active));
            Console.WriteLine("slot {0} {1} available {2}, owned {3}, active {4}",slot,s.Version,all.Length,all.Count(s.Owned),active.Count);
            Check(s.Plan(new Item[0],active).SequenceEqual(initial));
            if(all.Length==92 && all.Count(s.Owned)==1) {
                foreach(var ability in all.Where(i=>i.Ability)) {
                    var expected=Save.Expand(new[]{ability}).ToList();
                    var individual=s.Plan(new[]{ability},active);
                    File.WriteAllBytes(dest,individual);
                    var granted=new Save(dest,slot);
                    Check(all.All(i=>granted.Owned(i)==(s.Owned(i)||expected.Contains(i))));
                    Check(granted.Plan(new[]{ability},active).SequenceEqual(individual));
                    Check(all.All(i=>!granted.Active(i)));
                    File.WriteAllBytes(dest,initial);
                }
                Console.WriteLine("PASS: individual grants, dependencies and idempotence (19)");
            }
            var one=all.First(x=>x.Id=="Compass");
            active.Add(one);
            var some=s.Plan(new[]{all.First(i=>i.Id=="Witch")},active);
            Check(!some.SequenceEqual(initial) || s.Owned(one) && s.Active(one) && s.Owned(all.First(i=>i.Id=="Witch")));
            var pins=new HashSet<Item>(all.Where(i=>i.Passive));
            var plan=s.Plan(all,pins);
            var back=s.Commit(plan);
            Check(File.ReadAllBytes(back).SequenceEqual(initial));
            var after=new Save(dest,slot);
            Check(all.All(after.Owned) && pins.All(after.Active));
            Check(after.Plan(all,pins).SequenceEqual(plan));
            bool conflict=false;
            try {s.Commit(plan);} catch(IOException){ conflict=true; }
            Check(conflict);
            var off=after.Plan(new Item[0],new HashSet<Item>());
            after.Commit(off);
            var cleared=new Save(dest,slot);
            Check(!all.Any(cleared.Active) && all.All(cleared.Owned));
            cleared.Commit(File.ReadAllBytes(back));
            Check(File.ReadAllBytes(dest).SequenceEqual(initial));
            Check(File.ReadAllBytes(source).SequenceEqual(initial));
        }
        Console.WriteLine("PASS "+root);
    }
}
