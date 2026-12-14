using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Reflection;

public sealed partial class Client {
    readonly Window w;
    T Get<T>(string id) where T:class => (T)w.FindName(id);
    Button Btn(string id)=>Get<Button>(id);
    TextBlock Txt(string id)=>Get<TextBlock>(id);
    TextBox Search=>Get<TextBox>("Search");
    ComboBox Filter=>Get<ComboBox>("Filter");
    static Brush Color(string hex)=>(Brush)new BrushConverter().ConvertFromString(hex);
    static TextBlock Label(string text,string color,double size=14)=>new TextBlock{
        Text=text,Foreground=Color(color),FontSize=size,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
    string folder="";
    Save save;
    int page=3;
    List<Item> shown=new List<Item>();
    HashSet<Item> grants=new HashSet<Item>(),pins=new HashSet<Item>();
    // Remember which click scheduled each removal so undo restores only its dependents.
    readonly Dictionary<Item,Item> revokeSource=new Dictionary<Item,Item>();
    ICollection<Item> revokes=>revokeSource.Keys;
    bool Pinned(Item i)=>pins.Contains(i) && !revokes.Contains(i);
    IEnumerable<Item> PinOn=>pins.Where(i=>Pinned(i) && !Active(i));
    IEnumerable<Item> PinOff=>Item.All.Where(i=>Active(i) && !Pinned(i));
    IEnumerable<Item> NewItems=>Save.Expand(grants.Concat(PinOn)).Where(i=>!Owns(i));
    bool Dirty=>save!=null && (grants.Any() || revokes.Any() || PinOn.Any() || PinOff.Any());
    bool Confirm(string message)=>MessageBox.Show(w,message,"miaomiaoSilkSong（妙妙丝之鸽）",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    bool Leave() {
        FlushFactor(true);
        return !Dirty || Confirm("放弃尚未应用的选择？");
    }
    void Warn(Exception e)=>MessageBox.Show(w,e.Message,"miaomiaoSilkSong（妙妙丝之鸽）",MessageBoxButton.OK,MessageBoxImage.Warning);
    static string Filename(string dir,int slot)=>Path.Combine(dir,"user"+slot+".dat");
    static bool HasSave(string dir)=>Enumerable.Range(1,4).Any(i=>File.Exists(Filename(dir,i)) ||
        Directory.Exists(Path.Combine(dir,"Restore_Points"+i)) || File.Exists(Filename(dir,i)+".bak1") ||
        Directory.Exists(Path.Combine(dir,"SilkLoom_Backups","user"+i)));
    static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),@"AppData\LocalLow\Team Cherry\Hollow Knight Silksong");
    static IEnumerable<string> Accounts() {
        if(!Directory.Exists(Root)) return Enumerable.Empty<string>();
        return Directory.GetDirectories(Root).Where(dir=>Path.GetFileName(dir).All(char.IsDigit)).Concat(new[]{Root}).Where(HasSave)
            .OrderByDescending(dir=>Enumerable.Range(1,4).Max(n=>File.GetLastWriteTimeUtc(Filename(dir,n))));
    }
    public Client(string start=null) {
        using(var resource=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
            w=(Window)XamlReader.Load(resource);
        w.Width=Math.Min(w.Width,SystemParameters.WorkArea.Width-16);
        w.Height=Math.Min(w.Height,SystemParameters.WorkArea.Height-16);
        w.Closing+=(o,e)=>e.Cancel=!restart && !Leave();
        Btn("Apply").Click+=(o,e)=>Apply();
        Btn("History").Click+=(o,e)=>{Slide(false);Restore();};
        Btn("Revive").Click+=(o,e)=>Recover();
        Btn("Reset").Click+=(o,e)=>Reset();
        Btn("Refresh").Click+=(o,e)=>{ if(Leave()) Load(folder,save?.Slot??0); };
        Btn("Account").Click+=(o,e)=>{
            var menu=new ContextMenu{PlacementTarget=Btn("Account"),Placement=PlacementMode.Top};
            foreach(var dir in Accounts().Concat(new[]{folder}).Distinct(StringComparer.OrdinalIgnoreCase)) {
                var entry=new MenuItem{Header=Path.GetFileName(dir),IsChecked=dir==folder,ToolTip=dir};
                entry.Click+=(s,t)=>{ if(dir!=folder && Leave()) Load(dir,0); };
                menu.Items.Add(entry);
            }
            menu.IsOpen=true;
        };
        Btn("Folder").Click+=(o,e)=>{
            if(!Leave()) return;
            var dialog=new Microsoft.Win32.OpenFileDialog{Title="选择存档目录内的 user1.dat 至 user4.dat",Filter="存档文件|user1.dat;user2.dat;user3.dat;user4.dat",InitialDirectory=folder};
            if(dialog.ShowDialog(w)!=true) return;
            string name=Path.GetFileName(dialog.FileName);
            if(name.Length!=9 || !"1234".Contains(name[4]) || name!="user"+name[4]+".dat") return;
            Load(Path.GetDirectoryName(dialog.FileName),name[4]-'0');
        };
        Btn("All").Click+=(o,e)=>Batch(true);
        Btn("Clear").Click+=(o,e)=>Batch(false);
        Btn("CancelSearch").Click+=(o,e)=>Search.Clear();
        Search.TextChanged+=(o,e)=>SearchChanged();
        Filter.SelectionChanged+=(o,e)=>Draw();
        foreach(string name in new[]{"获取纹章","获取护符","免槽常驻","获取能力","局内控制","杂项"}) {
            var tabs=Get<UniformGrid>("Tabs"); int id=tabs.Children.Count;
            var b=new Button{Content=name,FontWeight=FontWeights.SemiBold};
            b.Click+=(o,e)=>Page(id);
            tabs.Children.Add(b);
        }
        SetupMisc();
        SetupUpdates();
        SetupLive();
        Load(start??Accounts().FirstOrDefault()??Root,0);
        Page(page);
    }
    void Load(string dir,int selected) {
        folder=dir; save=null;
        Txt("Location").Text=Path.GetFileName(dir); Btn("Account").ToolTip="切换账号  /  "+dir;
        var slots=Get<StackPanel>("Slots"); slots.Children.Clear();
        var records=new List<Save>();
        string error="";
        foreach(int n in Enumerable.Range(1,4)) {
            var file=Filename(dir,n);
            if(File.Exists(file)) {
                try {records.Add(new Save(file,n));}
                catch(Exception ex) {error+="存档 "+n+"："+ex.Message+"\n";}
            }
        }
        save=records.FirstOrDefault(r=>r.Slot==selected)??records.OrderByDescending(r=>File.GetLastWriteTimeUtc(r.FilePath)).FirstOrDefault();
        foreach(int n in Enumerable.Range(1,4)) {
            var r=records.FirstOrDefault(k=>k.Slot==n);
            bool current=r!=null && r==save;
            string caption=r==null?(File.Exists(Filename(dir,n))?"无法读取":"空存档"):$"{(int)r.Time.TotalHours} 小时 {r.Time.Minutes:00} 分";
            var line=new DockPanel();
            var number=Label("0"+n,current?"#AF426D":"#A17286",18);
            number.FontWeight=FontWeights.SemiBold; number.Margin=new Thickness(0,0,14,0);
            line.Children.Add(number);
            var block=new StackPanel();
            block.Children.Add(Label("存档 "+n+(r==null?"":"   "+r.ModeText),r?.Mode==2?"#AF2139":"#583645",15));
            block.Children.Add(Label(caption,"#84596A",12));
            line.Children.Add(block);
            var b=new Button{Content=line,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                Background=Color(current?"#FCE1ED":"Transparent"),Margin=new Thickness(0,0,0,5),Padding=new Thickness(14,12,12,12),
                IsEnabled=r!=null, ToolTip=r?.FilePath??error};
            b.Click+=(o,e)=>{ if(!current && Leave()) Load(dir,n); Slide(false); };
            slots.Children.Add(b);
        }

        Txt("Status").ToolTip=null;


        Txt("Empty").ToolTip=error;
        Btn("History").IsEnabled=save!=null;
        LoadLive();
        LoadExtras();
        Reset();
    }
    void Reset() {
        grants.Clear();
        revokeSource.Clear();
        pins=new HashSet<Item>(Item.All.Where(i=>save!=null && Active(i)));
        Draw();
    }
    void Page(int index,bool keep=false) {
        page=index;
        ShowPane();
        var tabs=Get<UniformGrid>("Tabs");
        for(int i=0;i<tabs.Children.Count;i++) {
            var b=(Button)tabs.Children[i];
            b.Background=Color(i==page?"White":"Transparent");
            b.Foreground=Color(i==page?"#AA3668":"#775463");
        }
        if(!keep) Search.Clear();
        Filter.ItemsSource=page==0?new[]{"全部","DLC"}:page==1?new[]{"全部","黄色","蓝色","红色","虚拟","DLC","未获得"}:
            page==2?new[]{"全部","黄色","蓝色","DLC","已常驻"}:new[]{"全部","移动","技艺","丝技能","鱼饵","未获得"};
        Filter.SelectedIndex=0;
        Draw();
    }
    bool Match(Item i) {
        if(page==0?!i.Crest:page==1?(i.Crest || i.Ability):page==2?!i.Passive:!i.Ability) return false;
        if(!MatchesText(i)) return false;
        switch(Filter.SelectedItem as string) {
            case "虚拟":return false;
            case "DLC":return i.Dlc;
            case "已常驻":return Pinned(i);
            case "未获得":return !Owns(i);
            case "移动":case "技艺":case "丝技能":case "鱼饵":
            case "黄色":case "蓝色":case "红色":return i.Category==(string)Filter.SelectedItem;
            default:return true;
        }
    }
    bool CanSelect(Item i)=>CanEditItems && Supports(i) && !(i.Id=="Hunter" && Owns(i));
    void Select(Item i) {
        foreach(var needed in Item.Expand(new[]{i}).ToArray()) {
            if(!revokes.Contains(needed))continue;
            foreach(var item in revokes.Where(x=>x==needed || revokeSource[x]==needed).ToArray())
                revokeSource.Remove(item);
        }
        if(page==2)pins.Add(i);
        else if(!Owns(i))grants.Add(i);
    }
    void Batch(bool enable) {
        if(!CanEditItems)return;
        itemMessage="";
        foreach(var i in shown.Where(CanSelect)) {
            if(enable) Select(i);
            else if(page==2)pins.Remove(i);
            else grants.RemoveWhere(x=>Item.Expand(new[]{x}).Contains(i));
        }
        Draw(false);
    }
    void Deselect(Item i) {
        if(page==2) {pins.Remove(i);return;}
        foreach(var dependent in Item.DependingOn(i)) {
            grants.Remove(dependent);
            if(!Active(dependent))pins.Remove(dependent);
            if(Owns(dependent) && !revokes.Contains(dependent))revokeSource.Add(dependent,i);
        }
    }
    void Draw(bool resetScroll=true) {
        Txt("Hint").Visibility=Search.Text.Length==0?Visibility.Visible:Visibility.Hidden;
        Btn("CancelSearch").Visibility=Search.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
        if(page==4) { RenderPoints();return; }
        if(page==5) { DrawJournal();return; }
        var rows=Get<UniformGrid>("Rows"); rows.Children.Clear();
        bool virtualTile=page==1 && virtualSearch && (Filter.SelectedItem as string=="全部" || Filter.SelectedItem as string=="虚拟");
        if(virtualTile) rows.Children.Add(Get<CheckBox>("Magnet"));
        if(resetScroll) Get<ScrollViewer>("Scroller").ScrollToTop();
        shown=save==null?new List<Item>():Item.All.Where(Match).ToList();
        var added=save==null?new HashSet<Item>():new HashSet<Item>(NewItems);
        foreach(var i in shown) {
            bool owned=Owns(i),active=Pinned(i),removing=revokes.Contains(i);
            var content=new StackPanel();
            string accent=i.Ability?(i.Category=="移动"?"#A53C68":"#60609E"):i.Crest?"#60609E":i.Category=="红色"?"#AF443F":i.Category=="蓝色"?"#226FA4":"#936515";
            var head=new DockPanel();
            var tag=Label(i.Category+(i.Dlc?"  DLC":""),accent,12);
            DockPanel.SetDock(tag,Dock.Right); tag.Margin=new Thickness(5,0,0,0);
            head.Children.Add(tag);
            var title=Label(i.Label,"#472735",14);title.FontWeight=FontWeights.SemiBold;
            head.Children.Add(title); content.Children.Add(head);
            string state=!Supports(i)?"存档需更新":removing?"待收回":page==2 && active?"常驻":owned?"已获得":added.Contains(i)?"待获得":"未获得";
            var sub=Label(state+"  ·  "+(i.Hint??i.Id),removing?"#AF2139":"#617579",12);
            sub.Margin=new Thickness(0,3,0,0);content.Children.Add(sub);
            var box=new CheckBox {Content=content,Margin=new Thickness(5,0,5,9),IsChecked=page==2?active:!removing && (owned||added.Contains(i)),
                IsEnabled=CanSelect(i),ToolTip=i.Label+"  /  "+i.Id,MinHeight=66};
            ToolTipService.SetShowOnDisabled(box,true);
            box.Click+=(o,e)=>{
                itemMessage="";
                if(box.IsChecked==true) Select(i);
                else Deselect(i);
                Draw(false);
            };
            rows.Children.Add(box);
        }


        Txt("Empty").Text=rows.Children.Count!=0?"":save==null?"未读取到存档\n"+Txt("Empty").ToolTip:"没有符合条件的项目";
        Txt("Status").Text=itemMessage;
        Btn("Apply").Content=Connected?"应用到游戏":diskReady?"应用到存档":"应用";
        if(save?.Mode==2) Txt("Status").Text="已碎档，请选择设置 > 钢魂恢复";
        Btn("Reset").IsEnabled=Dirty && CanEditItems;
        Btn("Apply").IsEnabled=Dirty && CanEditItems;
        Btn("All").IsEnabled=shown.Any(CanSelect);
        Btn("Clear").Content=page==2?"清空常驻":"清空待选";
        Btn("Clear").IsEnabled=CanEditItems && shown.Any(x=>page==2?Pinned(x):grants.Contains(x));
    }
    string[] EquipmentCommand() {
        string Ids(IEnumerable<Item> items)=>string.Join(",",items.Select(i=>i.Id));
        var command=new[]{"items",Ids(grants),Ids(PinOn),Ids(PinOff)};
        return revokes.Any()?command.Concat(new[]{Ids(revokes)}).ToArray():command;
    }
    void Apply() {
        try {
            if(!CanEditItems || !Dirty)return;
            var disk=save;
            var session=CanEdit?live[0]:null;
            var command=EquipmentCommand();
            string Describe(IEnumerable<Item> items) {
                var names=items.Select(i=>i.Label).ToArray();
                return names.Length==0?"无":string.Join("、",names.Take(20))+(names.Length>20?" 等 "+names.Length+" 项":"");
            }
            string notes="";
            if(NewItems.Any(x=>x.Id=="HasBoundCrestUpgrader")) notes+="\n风灵谣会更改伊娃的绑定状态，可能影响后续交互。";
            if(NewItems.Any(x=>x.Id=="UnlockedFastTravelTeleport")) notes+="\n唤兽曲会开启召唤标记，可能影响铃道兽的旅行状态。";
            if(NewItems.Any(x=>x.Id=="Linecaster" || x.Id=="hasNeedolin")) notes+="\n所选项目所需的投线器或织忆弦针已列入新增项。";
            if(PinOn.Any() || PinOff.Any()) notes+="\n仅取消常驻不会收回物品。";
            if(revokes.Any())notes+="\n收回会卸下对应装备，当前纹章被收回时自动切换。不会重置剧情、拾取点或成就。请在安全处操作。";
            string action=session==null?"确认备份并写入本地存档？":"确认在游戏内应用？请在游戏内正常保存。";
            if(!Confirm("存档 "+save.Slot+"\n\n新增："+Describe(NewItems)+"\n\n收回："+Describe(revokes)+"\n\n开启常驻："+Describe(PinOn)+
              "\n\n取消常驻："+Describe(PinOff)+
              "\n"+notes+"\n提前获取可能影响任务或成就。"+action)) return;
            if(session==null) {
                ApplyToDisk(disk);
                return;
            }
            if(!SameSession(session))throw new InvalidOperationException("连接已变化，未发送。");
            Send(command);
        } catch(Exception e){Warn(e);}
    }
    void ApplyToDisk(Save disk) {
        if(!SameDisk(disk))throw new InvalidOperationException("存档或连接状态已变化，未写入。请重新确认。");
        Write(disk.Plan(grants,new HashSet<Item>(pins.Where(Pinned)),revokes));
    }
    void Write(byte[] bytes) {
        var path=save.Commit(bytes);
        Load(folder,save.Slot);
        Txt("Status").Text=path==null?"没有变化":"写入并校验成功   ·   已自动备份";
        Txt("Status").ToolTip=path;
    }
    void Recover() {
        if(!Leave()) return;
        var dialog=new Window{Title="妙妙丝之鸽  /  钢魂恢复",Owner=w,Width=684,Height=462,
            MinWidth=565,MinHeight=390,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=w.FontFamily,FontSize=14,Background=Color("#FFF6FA")};
        var panel=new DockPanel{Margin=new Thickness(22)};
        dialog.Content=panel;
        var target=new ComboBox{ItemsSource=Enumerable.Range(1,4).Select(n=>"存档 "+n).ToArray(),Height=35,Padding=new Thickness(8),VerticalContentAlignment=VerticalAlignment.Center};
        var state=Label("","#244448",15);
        state.Margin=new Thickness(0,10,0,12);
        var list=new ListBox{Padding=new Thickness(5),BorderBrush=Color("#CEDADA"),FontSize=13};
        var note=Label("","#53656B",13);
        note.TextWrapping=TextWrapping.Wrap;
        note.Margin=new Thickness(0,10,0,12);
        var ok=new Button{Content="恢复为钢魂存档",Style=(Style)w.FindResource(typeof(Button)),Background=Color("#B74672"),Foreground=Brushes.White,Height=40};
        foreach(var control in new FrameworkElement[]{target,state,ok,note}) {
            DockPanel.SetDock(control,control==ok || control==note ? Dock.Bottom : Dock.Top);
            panel.Children.Add(control);
        }
        panel.Children.Add(list);
        Save.Recovery plan=null;
        list.SelectionChanged+=(o,e)=>{
            var choice=list.SelectedItem as Save.Recovery.Choice;
            ok.IsEnabled=plan!=null && plan.Allowed && choice!=null;
            if(choice==null) return;
            list.ToolTip=choice.Source;
            note.Text=!plan.Allowed?"当前钢魂存档仍可游玩，仅预览可用备份。":
                choice.Source==plan.Target?"保留碎档进度，恢复钢魂标记。生命值不大于零时恢复至上限。若读档异常，请使用死亡前的备份。":
                "整份进度将回退到所选时间点。请核对账号、游玩时长和重生场景，避免选中旧周目。";
        };
        target.SelectionChanged+=(o,e)=>{
            list.ItemsSource=null; ok.IsEnabled=false;
            try {
                plan=new Save.Recovery(folder,target.SelectedIndex+1);
                state.Text=plan.Status;
                state.ToolTip=plan.Target;
                list.ItemsSource=plan.Options;
                note.Text=!plan.Allowed?"正常存档受保护，不会被钢魂恢复覆盖。":
                    "没有找到可用的同槽钢魂记录。已跳过不匹配或异常的文件："+plan.Skipped;
                if(plan.Options.Count>0) list.SelectedIndex=0;
            } catch(Exception ex) {plan=null; state.Text="无法读取该存档";note.Text=ex.Message;}
        };
        target.SelectedIndex=(save?.Slot??1)-1;
        ok.Click+=(o,e)=>{
            var choice=list.SelectedItem as Save.Recovery.Choice;
            if(plan==null || choice==null || !plan.Allowed) return;
            string confirm="目标："+plan.Target+"\n来源："+choice.Source+"\n\n"+choice.Description+"\n\n"+note.Text+"\n\n已有主档会先备份。确认恢复？";
            if(MessageBox.Show(dialog,confirm,"确认钢魂恢复",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            try {
                var path=plan.Restore(choice);
                dialog.Close();
                Load(folder,plan.Slot);
                MessageBox.Show(w,"存档 "+plan.Slot+" 已恢复为钢魂模式并通过校验。"+(path==null?"":"\n原档备份："+path),"miaomiaoSilkSong（妙妙丝之鸽）");
            } catch(Exception ex) { MessageBox.Show(dialog,ex.Message,"恢复未完成"); }
        };
        dialog.ShowDialog();
    }
    void Restore() {
        if(!Leave())return;
        try {
            var folder=save.BackupPath;
            var backups=Directory.Exists(folder)?Directory.GetFiles(folder,"*.dat").OrderByDescending(x=>x).ToArray():new string[0];
            if(backups.Length==0) {MessageBox.Show(w,"此存档还没有备份。","备份与恢复");return;}
            var dialog=new Window {Title="存档 "+save.Slot+"   /   备份与恢复",Owner=w,Width=465,Height=335,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=w.FontFamily,FontSize=14};
            var panel=new DockPanel{Margin=new Thickness(18)};
            var ok=new Button {Content="恢复所选备份",Padding=new Thickness(10),Margin=new Thickness(0,12,0,0),IsDefault=true};
            ok.Click+=(o,e)=>dialog.DialogResult=true;
            DockPanel.SetDock(ok,Dock.Bottom); panel.Children.Add(ok);
            var history=new ListBox{ItemsSource=backups.Select(x=>Path.GetFileNameWithoutExtension(x)+"     "+(new FileInfo(x).Length/1024)+" KB").ToArray(),SelectedIndex=0};
            panel.Children.Add(history);dialog.Content=panel;
            if(dialog.ShowDialog()==true && history.SelectedIndex>=0 &&
                Confirm("恢复会将存档 "+save.Slot+" 的全部进度回退至所选备份，并丢弃未应用的选择。当前存档也会另行备份。是否继续？"))
                Write(File.ReadAllBytes(backups[history.SelectedIndex]));
        } catch(Exception e){Warn(e);}
    }
    [STAThread] public static void Main() {
        try {
            var app=new Application();
            var ui=new Client();
            app.Run(ui.w);
        } catch(Exception e) { MessageBox.Show(e.GetBaseException().Message,"miaomiaoSilkSong（妙妙丝之鸽）"); }
    }
}
