using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

public sealed partial class Client {
    DateTime nextCheck;
    string reason="",advice="";
    void SetupFonts() {
        var menu=Get<ComboBox>("Fonts");
        var home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SilkLoom");
        var mi=Fonts.SystemFontFamilies.FirstOrDefault(f=>f.FamilyNames.Values.Any(n=>n=="MiSans" || n=="MiSans Regular" || n=="MiSans 常规"));
        var pixel=w.FontFamily;
        menu.ItemsSource=new[]{"常规字体","MiSans字体","微软雅黑"};
        int selected=0;
        try {int.TryParse(Bridge.Read(home,"font").FirstOrDefault(),out selected);} catch(IOException){} catch(UnauthorizedAccessException){}
        void ApplyFont(int id) {
            w.FontFamily=id==0?pixel:id==1 && mi!=null?mi:new FontFamily("Microsoft YaHei UI");
            w.FontWeight=FontWeights.Normal;
            TextOptions.SetTextRenderingMode(w,id==0?TextRenderingMode.Aliased:TextRenderingMode.Auto);
        }
        menu.SelectedIndex=selected>=0 && selected<=2?selected:0;
        ApplyFont(menu.SelectedIndex);
        menu.SelectionChanged+=(s,e)=>{
            ApplyFont(menu.SelectedIndex);
            try {Bridge.Write(home,"font",menu.SelectedIndex.ToString());} catch(Exception ex){Warn(ex);}
        };
    }
    string Diagnose() {
        advice="请选择与游戏一致的账号和存档。";
        if(save==null)return "未选择存档";
        if(save.Mode==2)return "钢魂存档已破碎";
        try {
            foreach(var dir in Accounts().Concat(new[]{folder}).Distinct(StringComparer.OrdinalIgnoreCase))
                for(int n=1;n<=4;n++) {
                    string key=Bridge.DirectoryFor(dir,n);
                    if(key==local)continue;
                    var other=Bridge.Read(key,"state");
                    if(other.Length>=11 && Bridge.Fresh(other[1],4))
                        return "检测到其他存档  ·  "+Path.GetFileName(dir)+" / "+n;
                }
            string game=null;
            var processes=System.Diagnostics.Process.GetProcessesByName("Hollow Knight Silksong");
            foreach(var process in processes) using(process) {
                try {game=Path.GetDirectoryName(process.MainModule.FileName);} catch(System.ComponentModel.Win32Exception){} catch(InvalidOperationException){}
            }
            for(var d=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);game==null && d!=null;d=d.Parent)
                if(File.Exists(Path.Combine(d.FullName,"Hollow Knight Silksong.exe"))) game=d.FullName;
            if(game!=null) {
                var core=Path.Combine(game,"BepInEx","core");
                if(!File.Exists(Path.Combine(core,"BepInEx.Preloader.dll")) || !File.Exists(Path.Combine(core,"BepInEx.dll"))) {
                    advice="请安装 BepInEx 5 Mono 核心，或从已配置的模组管理器启动。";
                    return "未检测到完整的 BepInEx";
                }
                var plugins=Path.Combine(game,"BepInEx","plugins");
                if(!Directory.Exists(plugins) || !Directory.EnumerateFiles(plugins,"SilkLoom.Keeper.dll",SearchOption.AllDirectories).Any()) {
                    advice="请确认当前 BepInEx 配置的 plugins 目录中有 SilkLoom.Keeper.dll，并重启游戏。";
                    return "未找到 Keeper 插件";
                }
            }
            advice="进入所选存档并恢复角色操作后自动连接。如仍未连接，请检查 BepInEx 日志。";
            return processes.Length==0?"游戏未运行":"游戏已运行，等待插件响应";
        } catch(Exception ex) {advice=ex.Message;return "检测失败";}
    }
    ProgressReport progress;
    string progressKey,itemMessage="";
    bool Owns(Item i)=>progress==null?save.Owned(i):progress.Owned.Contains(i);
    bool Active(Item i)=>progress==null?save.Active(i):progress.Pinned.Contains(i);
    bool Supports(Item i)=>progress!=null || save.Supported(i);
    bool Connected=>online && progress!=null && save?.Mode!=2;
    bool CanEdit=>Connected && waiting==null;
    bool diskReady;
    bool CanEditDisk=>diskReady && !online && waiting==null;
    bool CanEditItems=>CanEdit || CanEditDisk;

    bool SameDisk(Save selected) {
        Poll();
        return selected==save && CanEditDisk && !Save.Running;
    }

    void SyncProgress(bool ok) {
        string key=ok && live.Length==16?string.Join("|",live.Skip(11)):null;
        // Never fall back to disk while the game is running without a usable report.
        bool available=!ok && save!=null && save.Mode!=2 && !Save.Running;
        if(progressKey==key && diskReady==available)return;
        string diskError="";
        if(available && !diskReady) {
            try {
                var disk=new Save(save.FilePath,save.Slot);
                if(disk.Mode!=save.Mode)throw new IOException("存档模式已变化，请重新选择。");
                save=disk;
            } catch(Exception ex) {
                diskError="无法刷新存档："+ex.Message;
                if(progress==null && itemMessage==diskError)return;
                available=false;
            }
        }
        diskReady=available;
        bool newSession=progress==null || key==null || !progressKey.StartsWith(live[0]+"|",StringComparison.Ordinal);
        var before=progress;
        progressKey=key;
        progress=key==null?null:ProgressReport.Decode(live.Skip(11).ToArray(),live[0]);
        if(progress==null || newSession) {
            grants.Clear();
            pins=new HashSet<Item>(Item.All.Where(i=>save!=null && Active(i)));
            itemMessage=diskError;
        } else {
            // Merge the new baseline without discarding staged pin changes.
            foreach(var i in Item.All.Where(i=>i.Passive && pins.Contains(i)==before.Pinned.Contains(i))) {
                if(progress.Pinned.Contains(i))pins.Add(i);else pins.Remove(i);
            }
            grants.RemoveWhere(progress.Owned.Contains);
            if(page<4 && before.Owned.SetEquals(progress.Owned) && before.Pinned.SetEquals(progress.Pinned))return;
        }
        RedrawLive();
    }
    void RedrawLive() {
        if(page==5)DrawJournal(false);
        else if(page<4)Draw(false);
    }
    void Feedback(string kind,string message) {
        if(kind=="items")itemMessage=message;
        else Txt(Bridge.IsEdit(kind)?"ExtraHint":"Result").Text=message;
    }
    bool SameSession(string session) {
        Poll();
        if(!CanEdit || live[0]!=session)return false;
        save.BackupLatest();
        return online && live[0]==session;
    }
    string local,waiting,waitingKind,waitingSession;
    DateTime sent;
    string[] live;
    bool online=>live!=null && live.Length>=11 && Bridge.Fresh(live[1],4);
    bool virtualSearch=>new[]{"甲壳碎片吸引","吸碎片","虚拟护符","碎片吸引"}.Any(k=>k.Contains(Search.Text.Trim()));
    void SetupLive() {
        var magnet=Get<CheckBox>("Magnet");
        Get<DockPanel>("Inventory").Children.Remove(magnet);
        magnet.Visibility=Visibility.Visible;
        SetupFonts();
        Btn("Detect").Click+=(s,e)=>DetectGame();
        Btn("OpenSlots").Click+=(s,e)=>Slide(true);
        Btn("CloseSlots").Click+=(s,e)=>Slide(false);
        Get<Border>("Scrim").MouseDown+=(s,e)=>Slide(false);
        w.PreviewKeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Escape)Slide(false);};
        Get<CheckBox>("Magnet").Click+=(s,e)=>{
            try {Bridge.Write(local,"magnet",Get<CheckBox>("Magnet").IsChecked==true?"1":"0"); Poll();}
            catch(Exception ex){Warn(ex);LoadLive();}
        };
        Btn("Ghost").Click+=(s,e)=>{if(online) Send(live[6]=="1"?"solid":"ghost");};
        Btn("Mark").Click+=(s,e)=>{
            if(!online || live[7]!="1") return;
            try {
                var name=Get<TextBox>("PointName").Text.Trim().Replace("|","").Replace("\n","");
                if(name=="") name=live[2]+" "+DateTime.Now.ToString("HH:mm:ss");
                Bridge.Write(local,DateTime.UtcNow.Ticks+".point",name,live[2],live[3],live[4],live[5]);
                Get<TextBox>("PointName").Clear();
                Search.Clear();RenderPoints();Txt("Result").Text="已记录 "+name;
            } catch(Exception ex){Warn(ex);}
        };
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};
        timer.Tick+=(s,e)=>Poll();
        timer.Start();w.Closed+=(s,e)=>timer.Stop();
    }
    void Slide(bool open) {
        var overlay=Get<Grid>("Overlay");
        if(!open && !overlay.IsVisible) return;
        overlay.Visibility=Visibility.Visible;
        var t=(TranslateTransform)Get<Border>("Drawer").RenderTransform;
        var a=new DoubleAnimation(open?0:-270,TimeSpan.FromMilliseconds(200)){EasingFunction=new QuadraticEase()};
        if(!open)a.Completed+=(s,e)=>{if(t.X<-268)overlay.Visibility=Visibility.Collapsed;};
        t.BeginAnimation(TranslateTransform.XProperty,a);
    }
    void ShowPane() {
        bool rt=page==4;
        Get<DockPanel>("Inventory").Visibility=page>=4?Visibility.Collapsed:Visibility.Visible;
        Get<ScrollViewer>("MiscPane").Visibility=page==5?Visibility.Visible:Visibility.Collapsed;
        Txt("Connection").Visibility=rt?Visibility.Visible:Visibility.Collapsed;
        Get<DockPanel>("LivePane").Visibility=rt?Visibility.Visible:Visibility.Collapsed;
        Get<Border>("Footer").Visibility=page>=4?Visibility.Collapsed:Visibility.Visible;
        Btn("Detect").Visibility=rt?Visibility.Visible:Visibility.Collapsed;
        foreach(var b in new[]{Btn("Apply"),Btn("Reset"),Btn("All"),Btn("Clear")}) b.Visibility=page>=4?Visibility.Collapsed:Visibility.Visible;
        Filter.Visibility=page>=4?Visibility.Collapsed:Visibility.Visible;

        if(page==5)ExtraStatus(online);
        if(rt) Poll();
        var body=Get<Grid>("Body");
        var duration=TimeSpan.FromMilliseconds(195);
        body.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.27,1,duration));
        body.RenderTransform.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(28,0,duration){EasingFunction=new QuadraticEase()});
    }
    bool MatchesText(Item i) => (i.Id+" "+i.Label+" "+i.Hint+(i.Dlc?" DLC":"")).IndexOf(Search.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0;
    void SearchChanged() {
        var q=Search.Text.Trim();
        if(q.Length>0) {
            if(q=="设置" || q=="字体" || q=="存档" || q.Contains("钢魂") || q.Contains("碎档")) Slide(true);
            int next=page;
            if(new[]{"无敌","检测连接","传送","无实体","碰撞","局内","传送点"}.Any(k=>k.Contains(q)))next=4;
            else if(MiscTerms.Any(k=>q.Length>=2 && k.Contains(q)) || Journal.Entries.Any(j=>j.Match(q)) && !Item.All.Any(MatchesText))next=5;
            else if(virtualSearch) next=1;
            else if(q=="常驻"||q=="免槽"||q=="永久") {Page(2);return;}
            else if(q=="纹章"||q=="护符"||q=="能力") {Page(q=="纹章"?0:q=="能力"?3:1);return;}
            else {
                var found=Item.All.Where(MatchesText).ToArray();
                if(found.Any() && !found.Any(i=>page==0?i.Crest:page==1?!i.Ability&&!i.Crest:page==2?i.Passive:page==3&&i.Ability))
                    next=found[0].Ability?3:found[0].Crest?0:1;
            }
            if(next!=page) {Page(next,true);return;}
            Filter.SelectedIndex=0;
        }
        Draw();
    }
    void LoadLive() {
        local=save==null?null:Bridge.DirectoryFor(folder,save.Slot);
        waiting=waitingKind=waitingSession=wishReport=progressKey=null;live=null;
        progress=null;diskReady=false;itemMessage="";
        var toggle=Get<CheckBox>("Magnet");
        toggle.IsEnabled=save!=null && save.Mode!=2;
        try {toggle.IsChecked=local!=null && Bridge.Read(local,"magnet").FirstOrDefault()=="1";}
        catch(Exception ex){toggle.IsChecked=false;Warn(ex);}
        Txt("Result").Text="";
        Get<TextBox>("PointName").Clear();
        nextCheck=DateTime.MinValue;
        Poll();ShowPane();
    }
    void Poll() {
        bool prev=online;
        try { live=local==null?null:Bridge.Read(local,"state"); } catch(IOException){live=null;}
        catch(UnauthorizedAccessException){live=null;}
        bool ok=online && save.Mode!=2;
        if(!ok && DateTime.UtcNow>=nextCheck) {
            reason=Diagnose();
            nextCheck=DateTime.UtcNow.AddSeconds(3);
        }
        Txt("Connection").Text=ok?"插件已连接  ·  "+live[2]:reason;
        SyncProgress(ok);
        if(page==5) ExtraStatus(ok);
        Txt("LiveStatus").Text=ok?live[2]+"    "+live[3]+", "+live[4]+(live[7]=="1"?"":"    等待恢复操作"):advice;
        Txt("MagnetState").Text=ok?(live[10]=="1"?"游戏内已启用":"游戏内已关闭"):(Get<CheckBox>("Magnet").IsChecked==true?"已启用":"已关闭")+"  ·  等待插件连接";
        Btn("Ghost").Content=ok && live[6]=="1"?"关闭无敌穿墙":"开启无敌穿墙";
        if(waiting!=null) {
            bool changed=ok && waitingSession!=live[0];
            bool expired=(DateTime.UtcNow-sent).TotalSeconds>(Bridge.IsEdit(waitingKind)?18:43);
            bool ack=ok && !changed && live[8]==waiting;
            if(ack || expired || changed) {
                Feedback(waitingKind,ack?live[9]:changed?"游戏会话已变化，请核对当前进度。":"未收到回执，请核对游戏状态。");
                if(!ack || live[9]!="正在切换场景") {
                    waiting=waitingKind=waitingSession=null;
                    RedrawLive();
                }
            }
        }
        Btn("Ghost").IsEnabled=ok && waiting==null;
        if(ok && page==4 && live[6]!="1") {
            string status=PluginStatus(out _);
            if(status!="已连接") {Btn("Ghost").IsEnabled=false;Txt("LiveStatus").Text=status;}
        }
        Btn("Mark").IsEnabled=ok && live[7]=="1";
        if((prev!=online || cachedConnection!=ok) && page==4)RenderPoints();
        cachedConnection=ok;
    }
    bool cachedConnection;
    void Send(params string[] args) {
        if(!online || waiting!=null) {Txt("Result").Text="请等待连接或上一条指令完成。";return;}
        try {
            string id=Guid.NewGuid().ToString("N");
            sent=DateTime.UtcNow;
            Bridge.Write(local,"request",new[]{live[0],id,sent.Ticks.ToString()}.Concat(args).ToArray());
            waiting=id;waitingKind=args[0];waitingSession=live[0];
            Feedback(waitingKind,"等待游戏执行，请切回游戏并解除暂停。");
            RedrawLive();
        } catch(Exception ex){Warn(ex);}
    }
    void RenderPoints() {
        var rows=Get<StackPanel>("Points");rows.Children.Clear();
        try {
            if(local!=null && Directory.Exists(local)) foreach(var file in Directory.GetFiles(local,"*.point").OrderByDescending(x=>x)) {
                string[] p=Bridge.Read(local,Path.GetFileName(file));
                if(p.Length!=5)continue;
                string q=Search.Text.Trim();
                if(!"局内传送点无实体碰撞".Contains(q) && string.Join(" ",p).IndexOf(q,StringComparison.OrdinalIgnoreCase)<0)continue;
                var row=new DockPanel{Margin=new Thickness(0,0,0,6),Background=Brushes.White};
                var go=new Button{Content="传送",IsEnabled=online,Foreground=Color("#A72E60")};
                var del=new Button{Content="删除"};
                go.Click+=(s,e)=>{if(online && (live[2]==p[1] || Confirm("跨场景传送为实验功能，可能影响事件。前往 "+p[1]+"？")))Send("warp",p[1],p[2],p[3],p[4]);};
                del.Click+=(s,e)=>{if(Confirm("删除传送点 "+p[0]+"？"))try{File.Delete(file);RenderPoints();}catch(Exception ex){Warn(ex);}};
                DockPanel.SetDock(del,Dock.Right);DockPanel.SetDock(go,Dock.Right);
                row.Children.Add(del);row.Children.Add(go);
                var desc=Label(p[0]+"    /    "+p[1]+"    ("+p[2]+", "+p[3]+")","#5B374A");
                desc.Margin=new Thickness(10);row.Children.Add(desc);rows.Children.Add(row);
            }
            if(rows.Children.Count==0)rows.Children.Add(Label("暂无匹配的传送点","#895C73"));
        } catch(Exception ex){Txt("Result").Text=ex.Message;}
    }
}
