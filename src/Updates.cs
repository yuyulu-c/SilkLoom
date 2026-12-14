using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

public sealed partial class Client {
    static readonly string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SilkLoom");
    static readonly string AppDir=AppDomain.CurrentDomain.BaseDirectory;
    const string GameExe="Hollow Knight Silksong.exe";
    bool updating, restart, starting=true;
    string selectedGame;
    static bool ValidGame(string dir)=>!string.IsNullOrWhiteSpace(dir) && Path.IsPathRooted(dir) &&
        File.Exists(Path.Combine(dir,GameExe)) &&
        File.Exists(Path.Combine(dir,"Hollow Knight Silksong_Data","Managed","Assembly-CSharp.dll"));
    string FindGame() {
        if(ValidGame(selectedGame))return selectedGame;
        foreach(var process in Process.GetProcessesByName("Hollow Knight Silksong"))using(process) {
            try {
                string dir=Path.GetDirectoryName(process.MainModule.FileName);
                if(ValidGame(dir))return dir;
            } catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
        }
        for(var d=new DirectoryInfo(AppDir);d!=null;d=d.Parent)
            if(ValidGame(d.FullName))return d.FullName;
        try {
            using(var key=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 1030300")) {
                string path=key?.GetValue("InstallLocation") as string;
                if(ValidGame(path))return path;
            }
            using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) {
                string steam=key?.GetValue("SteamPath") as string;
                if(steam!=null) {
                    string path=Path.Combine(steam,"steamapps","common","Hollow Knight Silksong");
                    if(ValidGame(path))return Path.GetFullPath(path);
                }
            }
        } catch(System.Security.SecurityException){}catch(UnauthorizedAccessException){}
        return null;
    }
    bool PickGame() {
        var dialog=new OpenFileDialog{Title="选择《丝之歌》游戏程序",Filter="Hollow Knight Silksong|"+GameExe};
        if(dialog.ShowDialog(w)!=true)return false;
        string dir=Path.GetDirectoryName(dialog.FileName);
        if(!ValidGame(dir))throw new IOException("未找到丝之歌游戏程序和 Managed 目录。");
        Bridge.Write(Home,"game",dir);
        selectedGame=dir;
        Btn("GameFolder").ToolTip="选择游戏程序  /  "+dir;
        nextCheck=DateTime.MinValue;
        return true;
    }
    void SetupUpdates() {
        var auto=Toggle("AutoUpdate");
        try {
            selectedGame=Bridge.Read(Home,"game").FirstOrDefault();
            auto.IsChecked=Bridge.Read(Home,"auto-update").FirstOrDefault()=="1";
        } catch(Exception e){Txt("UpdateStatus").Text=e.Message;}
        auto.Click+=(s,e)=>{
            try {Bridge.Write(Home,"auto-update",auto.IsChecked==true?"1":"0");}
            catch(Exception ex){auto.IsChecked=auto.IsChecked!=true;Warn(ex);}
        };
        Btn("GameFolder").Click+=async(s,e)=>{
            try {if(PickGame())await CheckPackages(false,true);}
            catch(Exception ex){Warn(ex);}
        };
        Btn("CheckUpdate").Click+=async(s,e)=>await CheckPackages(true,true);
        Btn("CheckLoader").Click+=async(s,e)=>await CheckPackages(false,true);
        w.ContentRendered+=async(s,e)=>{
            if(!starting)return;
            starting=false;
            if(auto.IsChecked==true)await CheckPackages(true,false);
            if(w.IsVisible)await CheckPackages(false,false);
        };
    }
    static void CheckPluginLocation(string game) {
        string folder=Path.Combine(game,"BepInEx","plugins");
        if(Directory.Exists(folder) && Directory.EnumerateFiles(folder,Packages.Plugin,SearchOption.AllDirectories)
            .Any(f=>!string.Equals(Path.GetFullPath(f),Path.GetFullPath(Path.Combine(game,Packages.Installed)),StringComparison.OrdinalIgnoreCase)))
            throw new IOException("检测到子目录中的 Keeper 插件，请先手动核对模组配置，避免重复安装。");
    }
    static bool KeeperCurrent(string game) {
        string target=Path.Combine(game,Packages.Installed);
        if(!File.Exists(target))return false;
        return AssemblyName.GetAssemblyName(target).Version>=new Version(Bridge.Version+".0");
    }
    async Task CheckPackages(bool client,bool manual) {
        if(updating)return;
        updating=true;
        bool prompted=false;
        var status=Txt("UpdateStatus");
        string title=w.Title;
        if(manual || client)status.ToolTip=null;
        var controls=new[]{Btn("CheckUpdate"),Btn("CheckLoader"),Btn("GameFolder")};
        foreach(var b in controls)b.IsEnabled=false;
        try {
            var game=FindGame();
            Btn("GameFolder").ToolTip="选择游戏程序"+(game==null?"":"  /  "+game);
            Packages.Update update=null;
            bool loader=false,keeper=false;
            string question;
            if(client) {
                status.Text="正在检查 GitHub 正式版…";
                update=await Task.Run(()=>Packages.Latest());
                if(!w.IsVisible)return;
                if(update==null) {status.Text="当前已是最新版本  ·  "+Bridge.Version;return;}
                status.Text="发现新版本  "+update.Version;
                if(game!=null) {
                    CheckPluginLocation(game);
                    keeper=Packages.HasLoader(game) || File.Exists(Path.Combine(game,Packages.Installed));
                }
                question="发现妙妙丝之鸽新版本 "+Bridge.Version+" → "+update.Version+
                    "\n\n从 GitHub（yuyulu-c/SilkLoom）下载，校验并安装后重启客户端？\n客户端："+AppDir+
                    (keeper?"\n同步安装 Keeper："+game:"\n仅更新客户端和随包插件。局内插件可在设置中安装。");
            } else {
                if(game==null) {
                    if(!manual) {status.Text="可在设置中选择游戏程序";return;}
                    if(!PickGame())return;
                    game=selectedGame;
                }
                loader=!Packages.HasLoader(game);
                keeper=!KeeperCurrent(game);
                if(!loader && !keeper) {
                    if(manual || status.Text=="")status.Text="BepInEx 与 Keeper 已安装";
                    return;
                }
                CheckPluginLocation(game);
                if(keeper)Packages.Verify(Path.Combine(AppDir,Packages.Bundled),Packages.Plugin,Bridge.Version);
                status.Text=loader?"未检测到完整的 BepInEx":"需要安装或更新 Keeper";
                question=(loader?"未检测到完整的 BepInEx。是否从 GitHub 官方仓库 BepInEx/BepInEx 下载并安装 5.4.23.3（Windows x64）？":
                    "已安装 BepInEx。是否安装随包的 Keeper 插件 "+Bridge.Version+"？")+
                    (loader && keeper?"\n同时安装随包的 Keeper 插件。":"")+
                    "\n\n游戏目录："+game+"\n使用独立模组管理器时，请取消并由管理器安装。";
            }
            if(Save.Running) {
                status.Text+="，请退出游戏后再试";
                if(manual || client)MessageBox.Show(w,status.Text,"妙妙丝之鸽");
                return;
            }
            if(!Confirm(question)) {status.Text="已取消安装";return;}
            if(client && !Leave()) {status.Text="已取消更新";return;}
            status.Text=loader || client?"正在下载并校验…":"正在安装插件…";
            prompted=true;
            w.Title=title+"  /  "+status.Text;
            w.IsEnabled=false;
            var files=loader || client?await Task.Run(()=>Packages.Fetch(update)):new Dictionary<string,byte[]>();
            if(!w.IsVisible)return;
            if(game!=null && !ValidGame(game))throw new IOException("游戏目录已变化，请重新选择。");
            if(keeper)CheckPluginLocation(game);
            Packages.Install(AppDir,game,files,update,keeper);
            nextCheck=DateTime.MinValue;
            if(client) {
                status.Text="安装完成，请重新启动客户端";
                Process.Start(new ProcessStartInfo(Path.Combine(AppDir,Packages.Exe)){UseShellExecute=false,WorkingDirectory=AppDir});
                restart=true;
                w.Close();
            } else {
                status.Text="安装完成，启动游戏后生效";
                w.Title=title;
                w.IsEnabled=true;
                MessageBox.Show(w,status.Text,"妙妙丝之鸽");
            }
        } catch(Exception ex) {
            if(!w.IsVisible)return;
            w.IsEnabled=true;
            status.Text=client?"更新未完成，请稍后重试":"安装未完成，请检查游戏目录";
            status.ToolTip=ex.Message;
            if(manual || prompted)Warn(ex);
        } finally {
            if(w.IsVisible) {w.Title=title;w.IsEnabled=true;}
            foreach(var b in controls)b.IsEnabled=true;
            updating=false;
        }
    }
}
