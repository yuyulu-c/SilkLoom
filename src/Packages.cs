using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

internal static class Packages {
    const string Repo="yuyulu-c/SilkLoom";
    const string LoaderUrl="https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.3/BepInEx_win_x64_5.4.23.3.zip";
    const string LoaderHash="41A089E5B1B1F0713B331346BAF6677B1184C69EABEBF51101097954E854C749";
    internal const string Exe="miaomiaoSilkSong.exe", Plugin="SilkLoom.Keeper.dll";
    internal const string Bundled="Optional/BepInEx/plugins/"+Plugin;
    internal const string Installed="BepInEx/plugins/"+Plugin;
    const int Limit=16*1024*1024;
    static readonly string[] Core={
        "0Harmony","0Harmony20","BepInEx","BepInEx.Harmony","BepInEx.Preloader","HarmonyXInterop",
        "Mono.Cecil","Mono.Cecil.Mdb","Mono.Cecil.Pdb","Mono.Cecil.Rocks","MonoMod.RuntimeDetour","MonoMod.Utils"
    };
    static readonly string[] LoaderFiles=Core.Select(n=>"BepInEx/core/"+n+".dll")
        .Concat(new[]{".doorstop_version","doorstop_config.ini","winhttp.dll"}).ToArray();
    internal static bool HasLoader(string game)=>new[]{"BepInEx/core/BepInEx.dll","BepInEx/core/BepInEx.Preloader.dll",
        "BepInEx/core/0Harmony.dll","winhttp.dll","doorstop_config.ini"}.All(f=>File.Exists(Path.Combine(game,f)));

    public sealed class Release {
        public string tag_name {get;set;}
        public bool draft {get;set;}
        public bool prerelease {get;set;}
        public Asset[] assets {get;set;}
    }
    public sealed class Asset {
        public string name {get;set;}
        public string digest {get;set;}
        public string state {get;set;}
    }
    internal sealed class Update {
        internal string Version,Url,Hash;
    }
    static Version TagVersion(string tag) {
        Version next;
        if(tag==null || !tag.StartsWith("v") || !Version.TryParse(tag.Substring(1),out next) ||
           next.Build<0 || next.Revision>=0 || "v"+next!=tag)
            throw new InvalidDataException("无法识别 GitHub 正式版标签。");
        return next;
    }
    internal static Update Parse(string json,string current) {
        var r=new JavaScriptSerializer().Deserialize<Release>(json);
        string tag=r?.tag_name;
        var next=TagVersion(tag);
        if(r.draft || r.prerelease || next<=new Version(current))return null;
        string name="miaomiaoSilkSong-"+tag+"-win-x64.zip";
        var asset=r.assets?.SingleOrDefault(a=>a.name==name && a.state=="uploaded");
        if(asset==null)throw new InvalidDataException("正式版缺少 "+name);
        string hash=asset.digest;
        if(hash==null || !hash.StartsWith("sha256:") || hash.Length!=71 || !hash.Skip(7).All(Uri.IsHexDigit))
            throw new InvalidDataException("发布包缺少 GitHub SHA-256，已停止更新。");
        return new Update{Version=next.ToString(),Hash=hash.Substring(7),
            Url="https://github.com/"+Repo+"/releases/download/"+tag+"/"+name};
    }
    internal static Update Latest() {
        try {
            var json=Download("https://api.github.com/repos/"+Repo+"/releases/latest",1024*1024);
            return Parse(Encoding.UTF8.GetString(json),Bridge.Version);
        } catch(WebException ex) {
            ex.Response?.Dispose();
            // The public Releases redirect does not consume REST API quota.
            const string releases="https://github.com/"+Repo+"/releases/";
            string tag=Encoding.UTF8.GetString(Download(releases+"latest",256,releases+"tag/"));
            var next=TagVersion(tag);
            if(next<=new Version(Bridge.Version))return null;
            string url=releases+"download/"+tag+"/miaomiaoSilkSong-"+tag+"-win-x64.zip";
            string hash=Encoding.ASCII.GetString(Download(url+".sha256",128)).Trim();
            if(hash.Length!=64 || !hash.All(Uri.IsHexDigit))throw new InvalidDataException("备用校验文件无效。");
            return new Update{Version=next.ToString(),Url=url,Hash=hash};
        }
    }

    static byte[] Read(Stream input,int limit) {
        using(var data=new MemoryStream()) {
            var buffer=new byte[32768];
            int n;
            while((n=input.Read(buffer,0,buffer.Length))>0) {
                if(data.Length+n>limit)throw new InvalidDataException("下载或解压内容过大。");
                data.Write(buffer,0,n);
            }
            return data.ToArray();
        }
    }
    static byte[] Download(string url,int limit,string tagPrefix=null) {
        var uri=new Uri(url);
        // The csc-built .NET Framework client may otherwise negotiate legacy TLS.
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        for(int hop=0;hop<5;hop++) {
            if(uri.Scheme!="https" || !uri.IsDefaultPort || !new[]{"github.com","api.github.com",
                "release-assets.githubusercontent.com","objects.githubusercontent.com"}.Contains(uri.Host))
                throw new InvalidDataException("下载地址不是受支持的 GitHub 地址。");
            var request=(HttpWebRequest)WebRequest.Create(uri);
            request.AllowAutoRedirect=false;
            request.KeepAlive=false;
            request.Timeout=20000;
            request.ReadWriteTimeout=20000;
            request.UserAgent="miaomiaoSilkSong/"+Bridge.Version;
            using(var response=(HttpWebResponse)request.GetResponse()) {
                if((int)response.StatusCode>=300 && (int)response.StatusCode<400) {
                    uri=new Uri(uri,response.Headers["Location"]);
                    if(tagPrefix!=null && uri.AbsoluteUri.StartsWith(tagPrefix,StringComparison.OrdinalIgnoreCase))
                        return Encoding.UTF8.GetBytes(uri.AbsoluteUri.Substring(tagPrefix.Length));
                    continue;
                }
                if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>limit)
                    throw new InvalidDataException("下载响应异常。");
                using(var stream=response.GetResponseStream())return Read(stream,limit);
            }
        }
        throw new InvalidDataException("GitHub 重定向次数过多。");
    }
    internal static string Hash(byte[] data) {
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
    }

    // Only known relative paths become destinations. Never extract a ZIP path directly.
    internal static Dictionary<string,byte[]> Unpack(byte[] data,Update update) {
        if(data.Length>Limit || !Hash(data).Equals(update?.Hash??LoaderHash,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("SHA-256 校验失败，未安装。");
        var result=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
        var required=update==null?LoaderFiles:new[]{Exe,Bundled};
        var allowed=update==null?required:required.Concat(new[]{"使用说明.txt","CHANGELOG.md"}).ToArray();
        string prefix=update==null?"":"miaomiaoSilkSong/";
        int remaining=Limit;
        using(var zip=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read)) {
            foreach(var entry in zip.Entries) {
                string name=entry.FullName.Replace('\\','/');
                var file=allowed.FirstOrDefault(x=>prefix+x==name);
                if(file==null)continue;
                if(result.ContainsKey(file) || entry.Length<=0 || entry.Length>remaining)
                    throw new InvalidDataException("压缩包文件无效："+file);
                using(var stream=entry.Open())result.Add(file,Read(stream,remaining));
                remaining-=result[file].Length;
            }
        }
        if(required.Any(f=>!result.ContainsKey(f)))throw new InvalidDataException("安装包不完整。");
        return result;
    }
    internal static Dictionary<string,byte[]> Fetch(Update update)=>Unpack(Download(update?.Url??LoaderUrl,Limit),update);

    internal static void Verify(string path,string file,string version) {
        var id=AssemblyName.GetAssemblyName(path);
        if(id.Name!=Path.GetFileNameWithoutExtension(file) || id.Version!=new Version(version+".0"))
            throw new InvalidDataException("组件名称或版本不匹配："+file);
    }
    static string Target(string root,string relative) {
        string folder=Path.GetFullPath(root).TrimEnd('\\')+"\\";
        string path=Path.GetFullPath(Path.Combine(folder,relative));
        if(!path.StartsWith(folder,StringComparison.OrdinalIgnoreCase))throw new IOException("安装路径无效。");
        for(string p=path;p!=null && p.Length>=folder.Length-1;p=Path.GetDirectoryName(p)) {
            if((Directory.Exists(p) || File.Exists(p)) && (File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("不自动覆盖链接目录或文件："+p);
        }
        return path;
    }
    sealed class Change {
        internal string Path,Temp,Backup;
        internal bool Moved,Written;
    }
    // Stage on the destination volume. Rename the running EXE last, retaining the old images as .bak.
    internal static void Install(string app,string game,Dictionary<string,byte[]> files,Update update,bool installKeeper) {
        var changes=new List<Change>();
        string suffix="."+Guid.NewGuid().ToString("N");
        void Stage(string root,string relative,byte[] data,string assembly=null) {
            var path=Target(root,relative);
            if(File.Exists(path)) {
                if(new FileInfo(path).Length==data.Length && File.ReadAllBytes(path).SequenceEqual(data))return;
                if(update==null && assembly==null)
                    throw new IOException("已有不同的加载器文件，未覆盖："+path);
                if(assembly!=null) {
                    var existing=AssemblyName.GetAssemblyName(path);
                    if(existing.Name!=Path.GetFileNameWithoutExtension(assembly) || existing.Version>new Version((update?.Version??Bridge.Version)+".0"))
                        throw new IOException("目标不是同名组件或版本更高，未覆盖："+path);
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var change=new Change{Path=path,Temp=path+suffix+".tmp",Backup=path+suffix+".bak"};
            changes.Add(change);
            using(var output=new FileStream(change.Temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                output.Write(data,0,data.Length);
            if(assembly!=null)Verify(change.Temp,assembly,update?.Version??Bridge.Version);
        }
        try {
            if(update==null) {
                foreach(string f in LoaderFiles.Where(files.ContainsKey))Stage(game,f,files[f]);
            } else {
                Stage(app,Bundled,files[Bundled],Plugin);
                foreach(string f in new[]{"使用说明.txt","CHANGELOG.md"})
                    if(files.ContainsKey(f))Stage(app,f,files[f]);
            }
            if(installKeeper) {
                var plugin=update==null?File.ReadAllBytes(Path.Combine(app,Bundled)):files[Bundled];
                Stage(game,Installed,plugin,Plugin);
            }
            if(update!=null)Stage(app,Exe,files[Exe],Exe);
            if(Save.Running)throw new IOException("请先退出游戏再安装。");
            foreach(var c in changes) {
                if(File.Exists(c.Path)) {
                    File.Move(c.Path,c.Backup);
                    c.Moved=true;
                }
                File.Move(c.Temp,c.Path);
                c.Written=true;
            }
        } catch(Exception original) {
            var failed=new List<string>();
            foreach(var c in changes.AsEnumerable().Reverse()) {
                try {
                    if(c.Written)File.Delete(c.Path);
                    if(c.Moved)File.Move(c.Backup,c.Path);
                } catch(Exception){failed.Add(c.Path);}
            }
            if(failed.Count>0)throw new IOException("回滚未完成，请核对文件与 .bak 备份："+string.Join("、",failed),original);
            throw;
        } finally {
            foreach(var c in changes)try {File.Delete(c.Temp);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}
