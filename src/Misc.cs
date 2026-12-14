using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Obj=System.Collections.Generic.Dictionary<string,object>;

public sealed class Journal {
    public string Id,Label;
    public int Target;
    public bool Match(string q)=> (Label+" "+Id).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0;
    public static readonly Journal[] All=Read().ToArray();
    public string Kind="Hunter";
    public string Group=>Kind=="Hunter"?"猎人图鉴":Kind=="Fish"?"钓鱼图鉴":Kind=="Wish"?"祈愿":"安全屋图鉴";
    public string Table=>Kind=="Fish"?"ReelbugsDeposited":Kind=="Memory"?"MementosDeposited":Kind=="Wish"?"QuestCompletionData":"Relics";
    public string Board=>Kind=="Fish"?"DeskPlacedReelbugList":Kind=="Memory"?"DeskPlacedMementoList":Kind=="Music"?"DeskPlacedLibrarianList":"DeskPlacedRelicList";
    public static readonly Journal[] Entries=All.Concat(Collections()).ToArray();
    static IEnumerable<Journal> Collections() {
        using(var r=new StreamReader(typeof(Journal).Assembly.GetManifestResourceStream("Collections.txt"))) {
            string line;
            while((line=r.ReadLine())!=null) {
                var parts=line.Split('|');
                yield return new Journal{Kind=parts[0],Id=parts[1],Label=parts[2],Target=1};
            }
        }
    }
    static IEnumerable<Journal> Read() {
        using(var r=new StreamReader(typeof(Journal).Assembly.GetManifestResourceStream("Journal.txt"))) {
            string line;
            while((line=r.ReadLine())!=null) {
                var parts=line.Split('|');
                yield return new Journal{Id=parts[0],Label=parts[1],Target=int.Parse(parts[2])};
            }
        }
    }
}

public sealed partial class Save {
    public bool CanJournal=>Mode!=2 && Version=="1.1.33339" && Flag("hasJournal") && player.ContainsKey("EnemyJournalKillData");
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
                if(d!=null && (bool)d["IsAccepted"])result[j]=(bool)d["IsCompleted"]?1:0;
            } else result[j]=d!=null && (bool)d["IsDeposited"] && (bool)player[j.Board] && (bool)player["BelltownFurnishingDesk"]?1:0;
        }
        return result;
    }
    public byte[] CollectionPlan(Journal[] entries) {
        if(!CanJournal || entries.Length==0 || entries.Any(j=>!Journal.Entries.Contains(j) || j.Group!=entries[0].Group))
            throw new InvalidDataException("无效的图鉴或祈愿选择。");
        if(entries[0].Kind=="Hunter")return JournalPlan(entries);
        var p=(Obj)((Obj)json.DeserializeObject(raw))["playerData"];
        var keys=new HashSet<string>();
        foreach(var group in entries.GroupBy(j=>j.Table)) {
            var rows=Read(p,group.Key);
            foreach(var j in group) {
                var d=Find(rows,j.Id);
                if(j.Kind=="Wish") {
                    if(entries.Length!=1 || d==null || !(bool)d["IsAccepted"] || (bool)d["IsCompleted"])
                        throw new InvalidOperationException("仅限单项已接取且未完成的祈愿。");
                    d["IsCompleted"]=d["WasEverCompleted"]=true;
                    continue;
                }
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
        if(!CanJournal)throw new InvalidDataException("图鉴仅适配 1.1.33339 的可用存档。");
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
    bool extraDirty,loading;
    CheckBox Toggle(string name)=>Get<CheckBox>(name);
    TextBox Number(string name)=>Get<TextBox>(name);
    void DetectGame() {
        nextCheck=DateTime.MinValue;
        Poll();
        if(!online && !Save.Running && Confirm("未检测到正在运行的《丝之歌》。是否通过 Steam 启动游戏？")) {
            try {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("steam://rungameid/1030300"){UseShellExecute=true});
                Txt("Result").Text="已请求 Steam 启动，进入对应存档后自动检测。";
            } catch(Exception ex){Warn(ex);}
        } else Txt("Result").Text="手动检测时间  "+DateTime.Now.ToString("HH:mm:ss");
    }
    void SetupMisc() {
        foreach(string name in new[]{"Easy","Equip","Keep","Cargo","Unlimited","Quiet","One"})Toggle(name).Click+=(s,e)=>Changed();
        foreach(string name in new[]{"Geo","Shards","Speed"})Number(name).TextChanged+=(s,e)=>Changed();
        Btn("SaveExtras").Click+=(s,e)=> {
            try {
                int geo,shards;
                float speed;
                if(!Extras.ParseSpeed(Number("Speed").Text,out speed))throw new ArgumentException("移动速度请输入 0.1 至 10 的数字。");
                if(!Extras.Factor(Number("Geo").Text,out geo) || !Extras.Factor(Number("Shards").Text,out shards))
                    throw new ArgumentException("倍数请输入 1 至 1000 的整数。");
                new Extras{Easy=Toggle("Easy").IsChecked==true,Speed=speed,
                    Equip=Toggle("Equip").IsChecked==true,Keep=Toggle("Keep").IsChecked==true,
                    Unlimited=Toggle("Unlimited").IsChecked==true,Cargo=Toggle("Cargo").IsChecked==true,Quiet=Toggle("Quiet").IsChecked==true,
                    One=Toggle("One").IsChecked==true,Geo=geo,Shards=shards}.Store(local);
                extraDirty=false;Btn("SaveExtras").IsEnabled=false;
                Txt("ExtraHint").Text="杂项设置已保存至存档 "+save.Slot+" 的插件配置。";
            } catch(Exception ex){Warn(ex);}
        };
        Toggle("Jump").Click+=(s,e)=>{
            var box=Toggle("Jump");
            try {
                Extras.SetJump(local,box.IsChecked==true);
                Txt("ExtraHint").Text="无限二段跳设置已保存，需已获得二段跳。"+(extraDirty?"其他杂项尚未保存。":"");
            } catch(Exception ex){box.IsChecked=box.IsChecked!=true;Warn(ex);}
        };
    }
    void Changed() {
        if(loading)return;
        extraDirty=true;Btn("SaveExtras").IsEnabled=true;
        Txt("ExtraHint").Text="尚未保存  ·  获取倍数 1 至 1000，移速 0.1 至 10";
    }
    void LoadExtras() {
        loading=true;
        bool valid=save!=null && save.Mode!=2;
        try {
            var v=valid?Extras.Read(local):new Extras();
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
        loading=extraDirty=false;
        Btn("SaveExtras").IsEnabled=false;
    }
    string PluginStatus() {
        try {
            var reply=Bridge.Read(local,"effects");
            if(reply.Length!=3 || reply[0]!=live[0] || reply[2]!="1.1.0")return "请更新正式版插件";
            return reply[1]==""?"已连接":"加载失败："+reply[1];
        } catch(IOException){return "等待插件回执";}
          catch(UnauthorizedAccessException){return "插件回执不可读";}
    }
    void ExtraStatus(bool ok) {
        string text=save==null?"请选择存档":"存档 "+save.Slot;
        if(ok) {
            text+="  ·  "+PluginStatus();
            try {Toggle("Jump").IsChecked=Extras.Jump(local);}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        Txt("ExtraState").Text=text;
    }
    static readonly string[] MiscTerms={"杂项","轻松钓鱼","快速钓鱼","丝母哀嚎","伤害","念珠获取倍数","甲壳碎片获取倍数","甲壳获取倍数","猎人图鉴","钓鱼图鉴","安全屋图鉴","音乐图鉴","祈愿","移动速度倍数","移速","随时更换装备","死亡保留念珠","无限二段跳","甲壳碎片无上限","送货无限耐久"};
    readonly HashSet<string> expanded=new HashSet<string>();
    void Unlock(Journal[] entries) {
        try {
            if(Save.Running)throw new InvalidOperationException("请完全退出游戏后在设置中刷新存档。");
            if(Dirty || extraDirty)throw new InvalidOperationException("请先应用或撤销其他修改。");
            var first=entries[0];
            bool wish=first.Kind=="Wish";
            string target=entries.Length==1?first.Label+" ("+first.Id+")":first.Group+"全部 "+entries.Length+" 项";
            string warning=wish?"只标记祈愿完成，不发放奖励或触发剧情。可能跳过交付、错过奖励或阻断后续任务。":
                first.Kind=="Hunter"?"将获得猎人图鉴并补足击杀计数，可能影响任务和成就。":
                "将启用书桌和对应清单，标记藏品已交存。遗物也会标记为已收集，可能影响探索或交付。";
            if(!Confirm("存档 "+save.Slot+"："+(wish?"完成":"解锁")+target+"？\n"+warning+"写入前自动备份。"))return;
            var path=save.Commit(save.CollectionPlan(entries));
            Load(folder,save.Slot);
            Txt("ExtraHint").Text=path==null?"无需修改":"已写入并备份原档。";
        } catch(Exception ex){Warn(ex);}
    }
    void DrawJournal() {
        var panel=Get<StackPanel>("Records");panel.Children.Clear();
        if(save?.CanJournal!=true){panel.Children.Add(Label("图鉴和祈愿支持 1.1.33339 版可用存档","#904467"));return;}
        try {
            var counts=save.Progress();
            Get<ScrollViewer>("MiscPane").ScrollToTop();
            string q=Search.Text.Trim();
            if(q=="音乐图鉴")q="音乐";
            bool filter=q.Length>0 && Journal.Entries.Any(j=>j.Match(q) || j.Group.Contains(q));
            foreach(var group in Journal.Entries.GroupBy(j=>j.Group)) {
                bool wish=group.Key=="祈愿";
                var all=group.Where(counts.ContainsKey).ToArray();
                bool byName=filter && !group.Key.Contains(q);
                var matches=all.Where(j=>!byName || j.Match(q)).OrderBy(j=>wish?counts[j]:0).ToArray();
                if(byName && matches.Length==0)continue;
                bool done(Journal j)=>counts[j]>=j.Target && (j.Kind!="Hunter" || save.HasBook);
                var header=new DockPanel{Margin=new Thickness(0,3,0,3),Background=Color("#FCEAF1")};
                panel.Children.Add(header);
                if(!wish) {
                    var batch=new Button{Content=byName?"解锁匹配项":"全部解锁",Background=Color("#FBE0EA"),IsEnabled=matches.Any(j=>!done(j))};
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
                    if(matches.Length==0)body.Children.Add(Label("暂无已接取的祈愿","#895C73"));
                    foreach(var j in matches) {
                        var row=new DockPanel{Background=System.Windows.Media.Brushes.White,Margin=new Thickness(0,0,0,2)};
                        var b=new Button{Content=wish?(done(j)?"已完成":"完成"):(done(j)?"已解锁":"解锁"),Width=84,IsEnabled=!done(j),Foreground=Color("#AA3565")};
                        DockPanel.SetDock(b,Dock.Right);row.Children.Add(b);
                        b.Click+=(s,e)=>Unlock(new[]{j});
                        var amount=Label(counts[j]+" / "+j.Target,"#825D70",13);amount.Width=88;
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
                Show(byName || expanded.Contains(group.Key));
            }
            if(panel.Children.Count==0)panel.Children.Add(Label("没有匹配的记录","#895C73"));
        } catch(Exception ex){panel.Children.Clear();panel.Children.Add(Label("无法读取图鉴："+ex.Message,"#904467"));}
    }
}
