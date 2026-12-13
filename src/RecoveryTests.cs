using System;
using System.IO;
using System.Linq;
using System.Reflection;

class RecoveryTests {
    static void Assert(bool condition,string msg) { if(!condition) throw new Exception(msg); }
    static object Codec(string name,object input) => typeof(Save).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new[]{input});
    static void Main(string[] args) {
        try {Run(args);} catch(Exception e){Console.WriteLine(e.GetType().Name+": "+e.Message);Environment.ExitCode=1;}
    }
    static void Run(string[] args) {
        string source=args[0],dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"SteelTest-"+Guid.NewGuid().ToString("N"))).FullName;
        var live=File.ReadAllBytes(Path.Combine(source,"user3.dat"));
        string raw=(string)Codec("Decode",live);
        Assert(raw.Contains("\"permadeathMode\":1") && raw.Contains("\"maxHealth\":5,"),"expected steel fixture");
        raw=System.Text.RegularExpressions.Regex.Replace(raw,"\"health\":[0-9]+,","\"health\":5,");
        live=(byte[])Codec("Encode",raw);
        var dead=(byte[])Codec("Encode",raw.Replace("\"permadeathMode\":1","\"permadeathMode\":2").Replace("\"health\":5,","\"health\":0,"));
        var target=Path.Combine(dir,"user3.dat");
        var auto=Path.Combine(dir,"Restore_Points3");
        Directory.CreateDirectory(auto);
        string snapshot="NODELrestoreData1.dat";
        File.Copy(Path.Combine(source,"Restore_Points3",snapshot),Path.Combine(auto,snapshot));
        File.Copy(Path.Combine(source,"user3.dat.bak1"),target+".bak1");
        File.Copy(Path.Combine(source,"user1.dat"),target+".bak2");
        File.WriteAllBytes(target+".bak3",new byte[10]);
        File.WriteAllBytes(target,live);
        var unchanged=new Save.Recovery(dir,3);
        Assert(!unchanged.Allowed && unchanged.Options.Count==2,"active slot protected, 2 valid sources: "+unchanged.Options.Count);
        try {unchanged.Restore(unchanged.Options.First());throw new Exception("live write");} catch(InvalidOperationException){}
        File.Copy(Path.Combine(source,"user1.dat"),Path.Combine(dir,"user1.dat"));
        Assert(!new Save.Recovery(dir,1).Allowed,"normal protected");
        Console.WriteLine("PASS live + normal protection and invalid backup rejection");
        File.WriteAllBytes(target,dead);
        var plan=new Save.Recovery(dir,3);
        Assert(plan.Allowed && plan.Options.Count==3,"expected three choices");
        foreach(var o in plan.Options) Console.WriteLine(o);
        var b=plan.Restore(plan.Options.Single(x=>x.Source==target));
        Assert(File.ReadAllBytes(b).SequenceEqual(dead),"backup");
        Assert(File.ReadAllBytes(target).SequenceEqual(live),"direct exact");
        Console.WriteLine("PASS death flag + zero health repair; all unrelated bytes exact");
        try {plan.Restore(plan.Options.First());throw new Exception("stale write");} catch(IOException){}
        File.WriteAllBytes(target,dead);
        plan=new Save.Recovery(dir,3);
        b=plan.Restore(plan.Options.Single(x=>x.Source.EndsWith(".bak1")));
        Assert(File.ReadAllBytes(target).SequenceEqual(File.ReadAllBytes(target+".bak1")),"previous save");
        File.WriteAllBytes(target,new byte[5]);
        plan=new Save.Recovery(dir,3);
        b=plan.Restore(plan.Options.Single(x=>x.Source.EndsWith(snapshot)));
        Assert(File.ReadAllBytes(b).Length==5 && new Save(target,3).Mode==1,"point fallback");
        string missing=Directory.CreateDirectory(Path.Combine(dir,"missing")).FullName;
        File.WriteAllBytes(Path.Combine(missing,"user3.dat.bak1"),live);
        plan=new Save.Recovery(missing,3);
        plan.Restore(plan.Options.Single());
        Assert(File.ReadAllBytes(plan.Target).SequenceEqual(live),"missing");
        Console.WriteLine("PASS stale-write protection, bak1, nested game restore point, corrupted and missing main files");
    }
}
