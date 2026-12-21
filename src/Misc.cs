using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Obj=System.Collections.Generic.Dictionary<string,object>;

public sealed partial class Save {
    public bool CanJournal=>Mode!=2 && (Version=="1.1.33339" || Version=="1.1.33404") &&
        Flag("hasJournal") && player.ContainsKey("EnemyJournalKillData");
    static List<Obj> JournalRows(Obj p)=>((object[])((Obj)p["EnemyJournalKillData"])["list"]).Cast<Obj>().ToList();
    public Dictionary<string,int> JournalCounts()=>JournalRows(player).ToDictionary(Name,x=>(int)((Obj)x["Record"])["Kills"]);
    public bool HasBook=>Flag("hasJournal") && (bool)player["hasJournal"];
    public Dictionary<Journal,int> Progress() {
        var counts=JournalCounts();
        var tables=Journal.Entries.Where(j=>j.Kind!="Hunter").Select(j=>j.Table).Distinct()
            .ToDictionary(key=>key,key=>Read(player,key).ToDictionary(Name,Data));
        var result=new Dictionary<Journal,int>();
        foreach(var j in Journal.Entries) {
            if(j.Kind=="Hunter") {
                int kills;counts.TryGetValue(j.Id,out kills);
                result[j]=kills;
                continue;
            }
            Obj d;
            tables[j.Table].TryGetValue(j.Id,out d);
            if(j.Kind=="Wish") {
                result[j]=d==null?-1:(bool)d["IsCompleted"]?1:(bool)d["IsAccepted"]?0:-1;
            } else result[j]=d!=null && (bool)d["IsDeposited"] && (bool)player[j.Board] && (bool)player["BelltownFurnishingDesk"]?1:0;
        }
        return result;
    }
    public byte[] CollectionPlan(Journal[] entries) {
        if(!CanJournal || entries.Length==0 || entries.Any(j=>j.Kind=="Wish" || !Journal.Entries.Contains(j) || j.Group!=entries[0].Group))
            throw new InvalidDataException("仅支持离线解锁同类图鉴。");
        if(entries[0].Kind=="Hunter")return JournalPlan(entries);
        var p=(Obj)((Obj)json.DeserializeObject(raw))["playerData"];
        var keys=new HashSet<string>();
        foreach(var group in entries.GroupBy(j=>j.Table)) {
            var rows=Read(p,group.Key);
            foreach(var j in group) {
                var d=Find(rows,j.Id);
                foreach(var key in new[]{"BelltownFurnishingDesk",j.Board}) {
                    if(!Flag(key))throw new InvalidDataException(key);
                    keys.Add(key);p[key]=true;
                }
                if(d==null)d=Add(rows,j.Id,new Obj());
                if(j.Table=="Relics")d["IsCollected"]=true;
                d["IsDeposited"]=true;
                if(!d.ContainsKey("HasSeenInRelicBoard"))d["HasSeenInRelicBoard"]=false;
            }
            ((Obj)p[group.Key])["savedData"]=rows;
            keys.Add(group.Key);
        }
        return Patch(p,keys);
    }
    public byte[] JournalPlan(IEnumerable<Journal> selected) {
        if(!CanJournal)throw new InvalidDataException("图鉴仅适配 1.1.33339 和 1.1.33404 的可用存档。");
        var p=(Obj)((Obj)json.DeserializeObject(raw))["playerData"];
        var rows=JournalRows(p);
        var index=rows.ToDictionary(Name);
        bool any=false;
        foreach(var j in selected) {
            if(!Journal.All.Contains(j)) throw new InvalidDataException();
            any=true;
            Obj row;
            if(!index.TryGetValue(j.Id,out row)) {
                row=new Obj{{"Name",j.Id},{"Record",new Obj{{"Kills",0},{"HasBeenSeen",false}}}};
                rows.Add(row); index.Add(j.Id,row);
            }
            var record=(Obj)row["Record"];
            record["Kills"]=Math.Max((int)record["Kills"],j.Target);
        }
        if(!any)return original;
        p["hasJournal"]=true;
        ((Obj)p["EnemyJournalKillData"])["list"]=rows;
        return Patch(p,new[]{"hasJournal","EnemyJournalKillData"});
    }
}

public sealed partial class Client {
    bool loading;
    CheckBox Toggle(string name)=>Get<CheckBox>(name);
    TextBox Number(string name)=>Get<TextBox>(name);
    async void DetectGame() {
        nextCheck=DateTime.MinValue;
        Poll();
        if(updating)return;
        if(!online && !Save.Running)await CheckPackages(false,false);
        if(!w.IsVisible)return;
        if(!online && !Save.Running && Confirm("未检测到正在运行的《丝之歌》。是否通过 Steam 启动游戏？")) {
            try {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("steam://rungameid/1030300"){UseShellExecute=true});
                Txt("Result").Text="已请求 Steam 启动，进入对应存档后自动检测。";
            } catch(Exception ex){Warn(ex);}
        } else Txt("Result").Text="手动检测时间  "+DateTime.Now.ToString("HH:mm:ss");
    }
    readonly System.Windows.Threading.DispatcherTimer editTimer=new System.Windows.Threading.DispatcherTimer {
        Interval=TimeSpan.FromMilliseconds(250)
    };
    TextBox pendingFactor;
    Extras settings=new Extras();
    void SetupMisc() {
        foreach(string name in new[]{"Easy","Equip","Keep","Cargo","Unlimited","Quiet","One","Jump"}) {
            var box=Toggle(name);
            box.Click+=(s,e)=>{
                if(loading || local==null || save.Mode==2)return;
                try {
                    bool enabled=box.IsChecked==true;
                    if(name=="Jump")Extras.SetJump(local,enabled);
                    else {
                        var v=Extras.Read(local);
                        switch(name) {
                            case "Easy": v.Easy=enabled;break;
                            case "Equip": v.Equip=enabled;break;
                            case "Keep": v.Keep=enabled;break;
                            case "Cargo": v.Cargo=enabled;break;
                            case "Unlimited": v.Unlimited=enabled;break;
                            case "Quiet": v.Quiet=enabled;break;
                            case "One": v.One=enabled;break;
                        }
                        v.Store(local);
                        settings=v;
                    }
                    ExtraStatus(online);
                } catch(Exception ex){LoadExtras();Warn(ex);}
            };
        }
        editTimer.Tick+=(s,e)=>FlushFactor(false);
        foreach(string name in new[]{"Geo","Shards","Speed"}) {
            var box=Number(name);
            box.TextChanged+=(s,e)=>{
                if(loading || local==null || save.Mode==2)return;
                if(pendingFactor!=null && pendingFactor!=box)FlushFactor(true);
                pendingFactor=box;
                editTimer.Stop();
                editTimer.Start();
            };
            box.LostKeyboardFocus+=(s,e)=>FlushFactor(true);
            box.KeyDown+=(s,e)=>{
                if(e.Key==System.Windows.Input.Key.Enter){FlushFactor(true);e.Handled=true;}
            };
        }
    }
    void FlushFactor(bool finish) {
        editTimer.Stop();
        var box=pendingFactor;
        if(box==null)return;
        pendingFactor=null;
        try {
            var v=Extras.Read(local);
            bool speed=box.Name=="Speed";
            int n=0;
            if(!(speed?Extras.ParseSpeed(box.Text,out v.Speed):Extras.Factor(box.Text,out n))) {
                Txt("ExtraHint").Text=speed?"移速范围为 0.1 至 10，已保留原值。":"获取倍数须为 1 至 1000 的整数，已保留原值。";
                if(!finish){pendingFactor=box;return;}
                loading=true;
                box.Text=speed?settings.Speed.ToString(Bridge.Inv):(box.Name=="Geo"?settings.Geo:settings.Shards).ToString();
                loading=false;
                return;
            }
            if(box.Name=="Geo")v.Geo=n;
            if(box.Name=="Shards")v.Shards=n;
            v.Store(local);
            settings=v;
            Txt("ExtraHint").Text="";
            ExtraStatus(online);
        } catch(Exception ex){LoadExtras();Warn(ex);}
    }
    void LoadExtras() {
        editTimer.Stop();pendingFactor=null;
        loading=true;
        bool valid=save!=null && save.Mode!=2;
        try {
            var v=settings=valid?Extras.Read(local):new Extras();
            Toggle("Easy").IsChecked=v.Easy;
            Toggle("Jump").IsChecked=valid && Extras.Jump(local);
            Toggle("Equip").IsChecked=v.Equip;Toggle("Keep").IsChecked=v.Keep;
            Toggle("Unlimited").IsChecked=v.Unlimited;Toggle("Cargo").IsChecked=v.Cargo;
            Number("Speed").Text=v.Speed.ToString(Bridge.Inv);
            Toggle("Quiet").IsChecked=v.Quiet;Toggle("One").IsChecked=v.One;
            Number("Geo").Text=v.Geo.ToString();Number("Shards").Text=v.Shards.ToString();
            Txt("ExtraHint").Text=valid?"":"请选择可用存档";
        } catch(Exception ex){valid=false;Txt("ExtraHint").Text=ex.Message;}
        Get<System.Windows.Controls.Primitives.UniformGrid>("ExtraGrid").IsEnabled=valid;
        Get<System.Windows.Controls.Primitives.UniformGrid>("Factors").IsEnabled=valid;
        loading=false;
    }
    string wishReport;
    bool CanUnlockBooks=>CanEdit || (CanEditDisk && save.CanJournal);
    string PluginStatus(out string[] reply) {
        reply=null;
        try {
            var data=Bridge.Read(local,"effects");
            if(data.Length!=5 || data[0]!=live[0] || data[2]!=Bridge.Version)return "请更新或重启 "+Bridge.Version+" 插件";
            reply=data;
            return data[1]==""?"已连接":"加载失败："+data[1];
        } catch(IOException){return "等待插件回执";}
          catch(UnauthorizedAccessException){return "插件回执不可读";}
    }
    void ExtraStatus(bool ok) {
        string text=save==null?"请选择存档":"存档 "+save.Slot+"  ·  ";
        string report=null;
        if(ok) {
            string status=PluginStatus(out var reply);
            if(reply!=null) {
                if(ProgressReport.ValidWishes(reply[4]))report=reply[4];
                try {
                    bool jump=Extras.Jump(local);
                    Toggle("Jump").IsChecked=jump;
                    if(status=="已连接")status=settings.Signature(jump)==reply[3]?"已连接  ·  设置已生效":"已连接  ·  正在同步";
                } catch(IOException){status="无法读取跳跃设置";}
                  catch(UnauthorizedAccessException){status="无法读取跳跃设置";}
            }
            text+=status;
            if(progress==null)text+="  ·  等待局内进度";
        } else text=save==null?"请选择存档":save.Mode==2?"碎档不可用":"存档 "+save.Slot;
        Txt("ExtraState").Text=text;
        if(wishReport!=report) {
            wishReport=report;
            if(page==5)DrawJournal(false);
        }
    }
    void RequestWish(Journal j) {
        if(!CanEdit || wishReport==null) {
            Txt("ExtraHint").Text="请连接当前存档并等待上一条指令完成。";
            return;
        }
        string session=live[0];
        int index=Array.IndexOf(ProgressReport.Wishes,j);
        if(index<0 || wishReport[index]=='+')return;
        char expected=wishReport[index];
        string notice=expected=='?'?"此阶段尚未接取，将跳过接取条件并标记为已接取、已完成。":"将直接标记此阶段为已完成。";
        if(!Confirm("存档 "+save.Slot+"：强制完成「"+j.Label+"」("+j.Id+")？\n"+notice+
            "\n不补前置阶段、不发放奖励或触发剧情，可能影响后续任务。请在游戏内正常保存。"))return;
        if(!SameSession(session) || wishReport==null || wishReport[index]!=expected) {
            Txt("ExtraHint").Text="游戏连接或祈愿状态已变化，未发送。";
            return;
        }
        Send("wish",j.Id,expected.ToString());
    }
    static readonly string[] MiscTerms={"杂项","轻松钓鱼","快速钓鱼","丝母哀嚎","伤害","念珠获取倍数","甲壳碎片获取倍数","甲壳获取倍数","猎人图鉴","钓鱼图鉴","安全屋图鉴","音乐图鉴","祈愿图鉴","移动速度倍数","移速","随时更换装备","死亡保留念珠","无限二段跳","甲壳碎片无上限","送货无限耐久"};
    readonly HashSet<string> expanded=new HashSet<string>();
    void Unlock(Journal[] entries) {
        try {
            if(entries.Length==1 && entries[0].Kind=="Wish"){RequestWish(entries[0]);return;}
            if(!CanUnlockBooks)return;
            var disk=save;
            var session=CanEdit?live[0]:null;
            var first=entries[0];
            string target=entries.Length==1?first.Label+" ("+first.Id+")":first.Group+"全部 "+entries.Length+" 项";
            string warning=first.Kind=="Hunter"?"将获得猎人图鉴并补足击杀计数，可能影响任务和成就。":
                "将启用书桌和对应清单，标记藏品已交存。遗物也会标记为已收集，可能影响探索或交付。";
            string mode=session==null?"将自动备份并写入本地存档。":"请在游戏内正常保存。";
            if(!Confirm("存档 "+save.Slot+"：解锁"+target+"？\n"+warning+mode))return;
            if(session==null) {
                if(!SameDisk(disk))
                    throw new InvalidOperationException("连接状态已变化，未写入。请重新确认。");
                var backup=disk.Commit(disk.CollectionPlan(entries));
                save=new Save(disk.FilePath,disk.Slot);
                Txt("ExtraHint").Text=backup==null?"图鉴进度未变化。":"已解锁并自动备份存档 "+disk.Slot+"。";
                DrawJournal(false);
                return;
            }
            if(!SameSession(session))throw new InvalidOperationException("连接已变化，未发送。");
            Send("journal",first.Group,string.Join(",",entries.Select(j=>j.Id)));
        } catch(Exception ex){Warn(ex);}
    }
    void DrawJournal(bool resetScroll=true) {
        var panel=Get<StackPanel>("Records");panel.Children.Clear();
        var disk=save;
        if(progress==null && disk?.CanJournal!=true){panel.Children.Add(Label("图鉴和祈愿支持 1.1.33339 和 1.1.33404 版可用存档","#904467"));return;}
        try {
            var counts=progress==null?disk.Progress():new Dictionary<Journal,int>(progress.Counts);
            if(progress!=null) {
                for(int i=0;i<ProgressReport.Wishes.Length;i++)
                    counts[ProgressReport.Wishes[i]]=wishReport==null?-2:wishReport[i]=='+'?1:wishReport[i]=='-'?0:-1;
            }
            if(resetScroll)Get<ScrollViewer>("MiscPane").ScrollToTop();
            string q=Search.Text.Trim();
            if(q=="音乐图鉴")q="音乐";
            if(q=="祈愿图鉴")q="祈愿";
            bool filter=q.Length>0 && Journal.Entries.Any(j=>j.Match(q) || j.Group.Contains(q));
            foreach(var group in Journal.Entries.GroupBy(j=>j.Group)) {
                bool wish=group.Key=="祈愿";
                var all=group.Where(counts.ContainsKey).ToArray();
                bool byName=filter && !group.Key.Contains(q);
                var matches=all.Where(j=>!byName || j.Match(q)).ToArray();
                if(byName && matches.Length==0)continue;
                bool done(Journal j)=>counts[j]>=j.Target && (j.Kind!="Hunter" || (progress?.HasBook??disk.HasBook));
                var header=new DockPanel{Margin=new Thickness(0,3,0,3),Background=Color("#FCEAF1")};
                panel.Children.Add(header);
                if(!wish) {
                    var batch=new Button{Content=byName?"解锁匹配项":"全部解锁",Background=Color("#FBE0EA"),IsEnabled=CanUnlockBooks && matches.Any(j=>!done(j))};
                    DockPanel.SetDock(batch,Dock.Right);header.Children.Add(batch);
                    batch.Click+=(s,e)=>Unlock(matches);
                }
                var button=new Button{HorizontalContentAlignment=HorizontalAlignment.Left,Background=Color("#FCEAF1"),FontWeight=FontWeights.Bold};
                header.Children.Add(button);
                var body=new StackPanel();panel.Children.Add(body);
                void Show(bool open) {
                    button.Content=(open?"▾  ":"▸  ")+group.Key+"    "+matches.Count(done)+" / "+matches.Length;
                    body.Visibility=open?Visibility.Visible:Visibility.Collapsed;
                    if(!open || body.Children.Count>0)return;
                    foreach(var j in matches) {
                        var row=new DockPanel{Background=System.Windows.Media.Brushes.White,Margin=new Thickness(0,0,0,2)};
                        var b=new Button{Content=wish?(done(j)?"已完成":"强制完成"):(done(j)?"已解锁":"解锁"),Width=wish?102:84,IsEnabled=!done(j) && (wish?CanEdit && wishReport!=null:CanUnlockBooks),Foreground=Color("#AA3565")};
                        DockPanel.SetDock(b,Dock.Right);row.Children.Add(b);
                        b.Click+=(s,e)=>Unlock(new[]{j});
                        string state=counts[j]==-2?"等待同步":counts[j]==-1?"未接取":counts[j]==0?"已接取":"";
                        var amount=Label(wish?state:counts[j]+" / "+j.Target,"#825D70",13);amount.Width=88;
                        DockPanel.SetDock(amount,Dock.Right);row.Children.Add(amount);
                        var name=Label(j.Label,"#422738");name.Width=222;name.Margin=new Thickness(12,7,0,7);name.ToolTip=j.Label;
                        row.Children.Add(name);row.Children.Add(Label(j.Id,"#8B7180",12));body.Children.Add(row);
                    }
                }
                button.Click+=(s,e)=>{
                    bool open=body.Visibility!=Visibility.Visible;
                    if(open)expanded.Add(group.Key);else expanded.Remove(group.Key);
                    Show(open);
                };
                Show(byName || (wish && q==group.Key) || expanded.Contains(group.Key));
            }
            if(panel.Children.Count==0)panel.Children.Add(Label("没有匹配的记录","#895C73"));
        } catch(Exception ex){panel.Children.Clear();panel.Children.Add(Label("无法读取图鉴："+ex.Message,"#904467"));}
    }
}
