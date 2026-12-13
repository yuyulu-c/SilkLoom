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
        foreach(string name in new[]{"Easy","Fast","Quiet","One"})Toggle(name).Click+=(s,e)=>Changed();
        foreach(string name in new[]{"Geo","Shards"})Number(name).TextChanged+=(s,e)=>Changed();
        Btn("SaveExtras").Click+=(s,e)=> {
            try {
                int geo,shards;
                if(!Extras.Factor(Number("Geo").Text,out geo) || !Extras.Factor(Number("Shards").Text,out shards))
                    throw new ArgumentException("倍数请输入 1 至 1000 的整数。");
                new Extras{Easy=Toggle("Easy").IsChecked==true,Fast=Toggle("Fast").IsChecked==true,Quiet=Toggle("Quiet").IsChecked==true,
                    One=Toggle("One").IsChecked==true,Geo=geo,Shards=shards}.Store(local);
                extraDirty=false;Btn("SaveExtras").IsEnabled=false;
                Txt("ExtraHint").Text="杂项设置已保存至存档 "+save.Slot+" 的插件配置。";
            } catch(Exception ex){Warn(ex);}
        };
        Btn("UnlockAll").Click+=(s,e)=>Unlock(Journal.All);
    }
    void Changed() {
        if(loading)return;
        extraDirty=true;Btn("SaveExtras").IsEnabled=true;
        Txt("ExtraHint").Text="尚未保存  ·  倍数范围 1 至 1000";
    }
    void LoadExtras() {
        loading=true;
        bool valid=save!=null && save.Mode!=2;
        try {
            var v=valid?Extras.Read(local):new Extras();
            Toggle("Easy").IsChecked=v.Easy;Toggle("Fast").IsChecked=v.Fast;
            Toggle("Quiet").IsChecked=v.Quiet;Toggle("One").IsChecked=v.One;
            Number("Geo").Text=v.Geo.ToString();Number("Shards").Text=v.Shards.ToString();
            Txt("ExtraHint").Text="";
        } catch(Exception ex){valid=false;Txt("ExtraHint").Text=ex.Message;}
        Get<System.Windows.Controls.Primitives.UniformGrid>("ExtraGrid").IsEnabled=valid;
        loading=extraDirty=false;
        Btn("SaveExtras").IsEnabled=false;
    }
    string PluginStatus() {
        try {
            var reply=Bridge.Read(local,"effects");
            if(reply.Length!=2 || reply[0]!=live[0])return "需要预览版插件";
            return reply[1]==""?"已连接":"加载失败："+reply[1];
        } catch(IOException){return "等待插件回执";}
          catch(UnauthorizedAccessException){return "插件回执不可读";}
    }
    void ExtraStatus(bool ok) {
        string text=save==null?"请选择存档":"存档 "+save.Slot;
        if(ok) text+="  ·  "+PluginStatus();
        Txt("ExtraState").Text=text;
    }
    void Unlock(Journal[] entries) {
        try {
            if(Save.Running)throw new InvalidOperationException("图鉴写入需完全退出游戏。退出后请在设置中刷新存档。");
            if(Dirty || extraDirty)throw new InvalidOperationException("请先应用或撤销其他修改。");
            if(!Confirm("存档 "+save.Slot+"：解锁"+(entries.Length==1?entries[0].Label:"完整图鉴（"+entries.Length+" 项）")+"？\n将获得图鉴并补足对应击杀计数，可能影响任务和成就。写入前自动备份。"))return;
            var path=save.Commit(save.JournalPlan(entries));
            Load(folder,save.Slot);
            Txt("ExtraHint").Text=path==null?"图鉴已解锁":"已写入图鉴并备份原档。";
        } catch(Exception ex){Warn(ex);}
    }
    void DrawJournal() {
        var panel=Get<StackPanel>("Records");panel.Children.Clear();
        bool valid=save?.CanJournal==true;
        Btn("UnlockAll").IsEnabled=valid;
        if(!valid){panel.Children.Add(Label("图鉴支持 1.1.33339 版可用存档","#904467"));return;}
        var counts=save.JournalCounts();
        string q=Search.Text.Trim();
        var matches=Journal.All.Where(x=>x.Match(q)).ToArray();
        if(matches.Length==0 && new[]{"杂项","轻松钓鱼","快速钓鱼","丝母哀嚎","伤害","念珠获取倍数","甲壳获取倍数","图鉴"}.Any(k=>k.Contains(q))) matches=Journal.All;
        foreach(var j in matches) {
            int n;counts.TryGetValue(j.Id,out n);
            bool done=save.HasBook && n>=j.Target;
            var row=new DockPanel{Background=System.Windows.Media.Brushes.White,Margin=new Thickness(0,0,0,2)};
            var b=new Button{Content=done?"已解锁":"解锁",Width=84,IsEnabled=!done,Foreground=Color("#AA3565")};
            DockPanel.SetDock(b,Dock.Right);row.Children.Add(b);
            b.Click+=(s,e)=>Unlock(new[]{j});
            var amount=Label(n+" / "+j.Target,"#825D70",13);amount.Width=88;
            DockPanel.SetDock(amount,Dock.Right);row.Children.Add(amount);
            var name=Label(j.Label,"#422738");name.Width=193;name.Margin=new Thickness(12,7,0,7);
            row.Children.Add(name);row.Children.Add(Label(j.Id,"#8B7180",12));panel.Children.Add(row);
        }
        if(panel.Children.Count==0)panel.Children.Add(Label("没有匹配的图鉴记录","#8B7180"));
    }
}
