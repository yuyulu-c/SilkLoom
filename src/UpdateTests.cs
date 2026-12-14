using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;

// Compile as miaomiaoSilkSong.exe in a disposable test directory to exercise Windows image replacement.
internal static class UpdateTests {
    static void Check(bool ok,string name) { if(!ok)throw new Exception(name); }
    static void Reject(Action action,string name) {
        try {action();}
        catch(InvalidDataException){return;}
        catch(IOException){return;}
        throw new Exception(name);
    }
    public static int Main(string[] args) {
        try {
            if(args.Length==1 && args[0]=="--network") {
                try {
                    var latest=Packages.Latest();
                    Console.WriteLine("GitHub check: "+(latest?.Version??"up to date"));
                } catch(Exception e){Console.WriteLine(e.Message+" "+e.GetBaseException().Message);Environment.ExitCode=1;}
                Console.WriteLine("Verified loader files: "+Packages.Fetch(null).Count);
                return Environment.ExitCode;
            }
            string app=AppDomain.CurrentDomain.BaseDirectory;
            string exe=Assembly.GetExecutingAssembly().Location;
            Check(Path.GetFileName(exe)==Packages.Exe && File.Exists(Path.Combine(app,"test-only")),"isolated test directory required");
            string game=Directory.CreateDirectory(Path.Combine(app,"game")).FullName;
            string target=Path.Combine(game,Packages.Installed);
            var binary=File.ReadAllBytes(args[0]);
            var loader=File.ReadAllBytes(args[1]);
            string Metadata(string version,bool preview=false,string digest=null)=>new JavaScriptSerializer().Serialize(
                new {tag_name="v"+version,prerelease=preview,assets=new[]{
                    new {name="miaomiaoSilkSong-v"+version+"-win-x64.zip",state="uploaded",digest=digest??"sha256:"+Packages.Hash(binary)}
                }});
            Check(Packages.Parse(Metadata("1.1.2"),Bridge.Version)==null,"downgrade");
            Check(Packages.Parse(Metadata(Bridge.Version),Bridge.Version)==null,"same version");
            Check(Packages.Parse(Metadata("1.1.10",true),Bridge.Version)==null,"prerelease");
            Check(Packages.Parse(Metadata("1.1.10"),Bridge.Version).Version=="1.1.10","numeric ordering");
            Reject(()=>Packages.Parse(Metadata("1.1.10",false,"bad"),Bridge.Version),"bad digest");
            var update=Packages.Parse(Metadata(Bridge.Version),"1.1.2");
            var release=Packages.Unpack(binary,update);
            var bepin=Packages.Unpack(loader,null);
            binary[0]^=1;
            loader[0]^=1;
            Reject(()=>Packages.Unpack(binary,update),"tampered client");
            Reject(()=>Packages.Unpack(loader,null),"tampered BepInEx");
            Console.WriteLine("PASS version rules / real archives / hash rejection");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(app,Packages.Bundled)));
            File.WriteAllBytes(Path.Combine(app,Packages.Bundled),release[Packages.Bundled]);
            string conflict=Path.Combine(game,"doorstop_config.ini");
            File.WriteAllText(conflict,"other loader");
            Reject(()=>Packages.Install(app,game,bepin,null,true),"overwrite other loader");
            Check(File.ReadAllText(conflict)=="other loader" && !Packages.HasLoader(game),"preserve config");
            File.Move(conflict,conflict+".original");
            Packages.Install(app,game,bepin,null,true);
            Packages.Install(app,game,bepin,null,true);
            Check(Packages.HasLoader(game) && File.Exists(target),"install loader");
            Packages.Verify(target,Packages.Plugin,Bridge.Version);
            Console.WriteLine("PASS BepInEx / Keeper / conflict protection / repeat install");
            var old=File.ReadAllBytes(exe);
            var manual=Path.Combine(app,"使用说明.txt");
            File.WriteAllText(manual,"old");
            // Force the final rename to fail while the running image is open.
            using(var locked=File.Open(exe,FileMode.Open,FileAccess.Read,FileShare.Read))
                Reject(()=>Packages.Install(app,game,release,update,true),"expected lock");
            Check(File.ReadAllText(manual)=="old" && old.SequenceEqual(File.ReadAllBytes(exe)),"failed rollback");
            Console.WriteLine("PASS rollback on locked EXE");
            Packages.Install(app,game,release,update,true);
            Check(File.ReadAllBytes(exe).SequenceEqual(release[Packages.Exe]),"installed exe mismatch");
            Check(File.ReadAllBytes(Directory.GetFiles(app,Packages.Exe+".*.bak").Single()).SequenceEqual(old),"backup");
            Check(!Directory.EnumerateFiles(app,"*.tmp",SearchOption.AllDirectories).Any(),"leftover stages");
            Console.WriteLine("PASS running EXE replacement / backup");
            return 0;
        } catch(Exception e) {
            Console.WriteLine(e.GetType().Name+" "+e.Message+" "+e.GetBaseException().Message+" "+e.StackTrace);
            return 1;
        }
    }
}
