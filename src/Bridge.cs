using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Security.Cryptography;

internal static class Bridge {
    internal const string Version="1.1.4";
    internal static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    internal static string DirectoryFor(string folder,int slot) {
        var key=Path.GetFullPath(folder).TrimEnd('\\','/').ToUpperInvariant();
        using(var sha=SHA256.Create()) {
            var id=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key)),0,10).Replace("-","");
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SilkLoom",id,"user"+slot);
        }
    }
    internal static string[] Read(string root,string name) {
        string file=Path.Combine(root,name);
        if(!File.Exists(file)) return new string[0];
        using(var s=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var r=new StreamReader(s)) {
            if(s.Length>65536) throw new IOException("记录过大");
            return r.ReadToEnd().Split('|');
        }
    }
    internal static void Write(string root,string name,params string[] parts) {
        Directory.CreateDirectory(root);
        string file=Path.Combine(root,name),tmp=file+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllText(tmp,string.Join("|",parts));
            if(File.Exists(file)) File.Replace(tmp,file,null);
            else File.Move(tmp,file);
        } finally {if(File.Exists(tmp)) File.Delete(tmp);}
    }
    internal static bool IsEdit(string op)=>op=="wish" || op=="items" || op=="journal";
    internal static bool Fresh(string ticks,int seconds) {
        long n;
        return long.TryParse(ticks,out n) && n>0 && Math.Abs(DateTime.UtcNow.Ticks-n)<TimeSpan.TicksPerSecond*seconds;
    }
    internal static bool Coord(string input,out float x) => float.TryParse(input,NumberStyles.Float,Inv,out x) && Math.Abs(x)<100000;
}
