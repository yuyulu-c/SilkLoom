using System;
using System.Reflection;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
public class Preview {
 [STAThread] public static void Main(string[] args) {
    AppDomain.CurrentDomain.UnhandledException+=(sender,ev)=>{
        var ex=(Exception)ev.ExceptionObject;
        Console.WriteLine(ex.GetType().Name+" "+ex.Message+" "+ex.StackTrace);
    };
    var app=new Application();
    var c=new Client(args.Length>0?args[0]:null);
    var w=(Window)typeof(Client).GetField("w",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(c);
    var root=(FrameworkElement)w.Content;
    void Render(string filename,int width,int height) {
        root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
        var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(root);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using(var output=File.Create(filename+".png"))png.Save(output);
        Console.WriteLine(filename+" "+((TextBlock)w.FindName("Status")).Text);
    }
    void Click(string name,int id) {
        var btn=(ButtonBase)((Panel)w.FindName(name)).Children[id];
        if(btn is CheckBox box) box.IsChecked=!box.IsChecked;
        btn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }
    var test=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"SilkLoom-"+Guid.NewGuid())).FullName;
    const BindingFlags access=BindingFlags.Instance|BindingFlags.NonPublic;
    typeof(Client).GetField("local",access).SetValue(c,test);
    void Press(ButtonBase button)=>button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    var progress=new ProgressReport();
    foreach(var j in ProgressReport.Books)progress.Counts.Add(j,0);
    void Poll()=>typeof(Client).GetMethod("Poll",access).Invoke(c,null);
    void State(string ack)=>Bridge.Write(test,"state","session",DateTime.UtcNow.Ticks.ToString(),"Test_Room","12","35","left1","0","1",ack,"OK","1",progress.Encode("session"));
    void Report(string wishes)=>Bridge.Write(test,"effects","session","",Bridge.Version,Extras.Read(test).Signature(Extras.Jump(test)),wishes);
    var stages=Enumerable.Repeat('?',ProgressReport.Wishes.Length).ToArray();
    int Stage(string id)=>Array.FindIndex(ProgressReport.Wishes,j=>j.Id==id);
    stages[Stage("Ant Trapper")]='-';
    Report(new string(stages));
    State("");Poll();
    void Send(params string[] parts)=>typeof(Client).GetMethod("Send",access).Invoke(c,new object[]{parts});
    Render("SilkLoom/src/Main",975,665);
    Click("Tabs",0);
    Render("SilkLoom/src/Crests",825,510);
    Click("Tabs",1);
    if(((Panel)w.FindName("Rows")).Children[0]!=w.FindName("Magnet")) throw new Exception("Missing virtual tile");
    Render("SilkLoom/src/Magnet",900,615);
    ((TextBox)w.FindName("Search")).Text="罗盘";
    if(((Panel)w.FindName("Rows")).Children.Count!=1) throw new Exception("Search failed");
    Click("Tabs",2);
    Click("Rows",0);
    if(!((Button)w.FindName("Apply")).IsEnabled) throw new Exception("Toggle failed");
    Render("SilkLoom/src/Change",825,495);
    Send("items","","Compass","");
    var itemRequest=Bridge.Read(test,"request");
    if(itemRequest.Length!=7 || itemRequest[5]!="Compass" || ((Button)w.FindName("Apply")).IsEnabled)
        throw new Exception("pin request");
    progress.Pinned.Add(Item.All.First(x=>x.Id=="Compass"));
    State(itemRequest[1]);Poll();
    if(((Button)w.FindName("Reset")).IsEnabled || ((CheckBox)((Panel)w.FindName("Rows")).Children[0]).IsChecked!=true)
        throw new Exception("pin ACK");
    Click("Tabs",1);
    ((TextBox)w.FindName("Search")).Text="罗盘";
    CheckBox FirstRow()=> (CheckBox)((Panel)w.FindName("Rows")).Children[0];
    if(!FirstRow().IsEnabled || FirstRow().IsChecked!=true)throw new Exception("cannot remove a pinned tool");
    Click("Rows",0);
    if(FirstRow().IsChecked!=false || !((Button)w.FindName("Apply")).IsEnabled)throw new Exception("cannot revoke");
    Click("Rows",0);
    if(((Button)w.FindName("Reset")).IsEnabled)throw new Exception("pin was lost on undo");
    Click("Rows",0);
    string[] EquipmentCommand()=>(string[])typeof(Client).GetMethod("EquipmentCommand",access).Invoke(c,null);
    Send(EquipmentCommand());
    var revoke=Bridge.Read(test,"request");
    if(revoke.Length!=8 || revoke[6]!="Compass" || revoke[7]!="Compass")throw new Exception("revoke request");
    progress.Pinned.Clear();
    State(revoke[1]);Poll();
    if(FirstRow().IsChecked!=false || ((Button)w.FindName("Reset")).IsEnabled)throw new Exception("revoke sync");
    var line=Item.All.First(i=>i.Id=="Linecaster");
    progress.Owned.UnionWith(Item.DependingOn(line));
    State("");Poll();
    ((TextBox)w.FindName("Search")).Text="Linecaster";
    Click("Rows",0);
    if(EquipmentCommand()[4].Split(',').Length!=3)throw new Exception("missing lure removals");
    Click("Rows",0);
    if(((Button)w.FindName("Reset")).IsEnabled)throw new Exception("lure undo");
    progress.Owned.Clear();
    State("");Poll();
    Console.WriteLine("PASS simulated online revoke / unpin / ACK / undo dependencies");
    ((TextBox)w.FindName("Search")).Clear();
    Click("Tabs",4);

    Console.WriteLine(((TextBlock)w.FindName("Connection")).Text);
    Render("SilkLoom/src/Detect",850,560);
    Console.WriteLine(string.Join("/",((ComboBox)w.FindName("Fonts")).Items.Cast<object>()));
    var m=(CheckBox)w.FindName("Magnet");
    m.IsChecked=true;Press(m);
    if(Bridge.Read(test,"magnet")[0]!="1") throw new Exception("Magnet");
    Click("Tabs",4);
    Press((Button)w.FindName("Mark"));
    Press((Button)w.FindName("Mark"));
    var marks=(Panel)w.FindName("Points");
    if(marks.Children.Count!=2)throw new Exception("Mark");
    Press((Button)((DockPanel)marks.Children[0]).Children[1]);
    var req=Bridge.Read(test,"request");
    if(req.Length!=8 || req[3]!="warp" || req[4]!="Test_Room")throw new Exception("Warp");
    State(req[1]);Poll();
    Press((Button)w.FindName("Ghost"));
    if(Bridge.Read(test,"request")[3]!="ghost")throw new Exception("Ghost");
    State(Bridge.Read(test,"request")[1]);Poll();
    Render("SilkLoom/src/Live",850,560);
    Press((Button)w.FindName("OpenSlots"));
    ((FrameworkElement)w.FindName("Drawer")).RenderTransform=new TranslateTransform();
    Render("SilkLoom/src/Drawer",850,560);
    ((FrameworkElement)w.FindName("Overlay")).Visibility=Visibility.Collapsed;
    var font=Fonts.SystemFontFamilies.FirstOrDefault(f=>f.FamilyNames.Values.Any(n=>n=="MiSans" || n=="MiSans Regular"));
    if(font!=null) {
        w.FontFamily=font;
        TextOptions.SetTextRenderingMode(w,TextRenderingMode.Auto);
        Click("Tabs",1);
        Render("SilkLoom/src/MiSans",850,560);
    }
    typeof(Client).GetMethod("LoadExtras",access).Invoke(c,null);
    Click("Tabs",5);
    Render("SilkLoom/src/Misc",870,630);
    var jump=(CheckBox)w.FindName("Jump");
    jump.IsChecked=true;Press(jump);
    if(!Extras.Jump(test))throw new Exception("jump not saved");
    Extras.SetJump(test,false);Poll();
    if(jump.IsChecked!=false)throw new Exception("jump not synced");
    void Flush()=>typeof(Client).GetMethod("FlushFactor",access).Invoke(c,new object[]{true});
    var speed=(TextBox)w.FindName("Speed");
    speed.Text="1.75";
    var frame=new System.Windows.Threading.DispatcherFrame();
    var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};
    timer.Tick+=(o,e)=>{timer.Stop();frame.Continue=false;};
    timer.Start();
    System.Windows.Threading.Dispatcher.PushFrame(frame);
    if(Extras.Read(test).Speed!=1.75f)throw new Exception("automatic speed");
    speed.Text="11";Flush();
    if(speed.Text!="1.75" || Extras.Read(test).Speed!=1.75f)throw new Exception("invalid speed");
    ((TextBox)w.FindName("Geo")).Text="6";Flush();
    ((TextBox)w.FindName("Shards")).Text="3";Flush();
    foreach(var name in new[]{"Easy","Equip","Keep","Cargo","Unlimited","Quiet","One"}) {
        var box=(CheckBox)w.FindName(name);box.IsChecked=true;Press(box);
    }
    var v=Extras.Read(test);
    if(v.Geo!=6 || v.Shards!=3 || v.Speed!=1.75f || !v.Easy || !v.Equip || !v.Keep || !v.Cargo || !v.Unlimited || !v.Quiet || !v.One)
        throw new Exception("instant settings");
    Report(new string(stages));State("");Poll();
    if(!((TextBlock)w.FindName("ExtraState")).Text.Contains("已生效"))throw new Exception("missing receipt");
    var records=(Panel)w.FindName("Records");
    if(records.Children.Count!=8)throw new Exception("groups");
    Press((Button)((Panel)records.Children[0]).Children[1]);
    if(((Panel)records.Children[1]).Children.Count!=265)throw new Exception("journal");
    Press((Button)((Panel)records.Children[0]).Children[1]);
    if(records.Children[1].Visibility!=Visibility.Collapsed)throw new Exception("collapse");
    var fish=ProgressReport.Books.First(j=>j.Kind=="Fish");
    Send("journal",fish.Group,fish.Id);
    var order=Bridge.Read(test,"request");
    if(order.Length!=6 || order[5]!=fish.Id)throw new Exception("journal command");
    progress.Counts[fish]=1;
    State(order[1]);Poll();
    if(!((string)((Button)((Panel)records.Children[2]).Children[1]).Content).Contains("1 / 60"))throw new Exception("journal ACK");
    Press((Button)((Panel)records.Children[6]).Children[0]);
    Panel Wishes()=> (Panel)records.Children[records.Children.Count-1];
    Button Wish(int index=0)=> (Button)((DockPanel)Wishes().Children[index]).Children[0];
    if(Wishes().Children.Count!=78 || !Wish().IsEnabled || !Wish(Stage("Ant Trapper")).IsEnabled)
        throw new Exception("missing live wish");
    var search=(TextBox)w.FindName("Search");
    search.Text="悲恸之海";
    if(Wishes().Children.Count!=4 || (string)Wish().Content!="强制完成")throw new Exception("stage search");
    Render("SilkLoom/src/Wishes",865,650);
    search.Clear();
    const string target="Bay Final Treasure Final";
    Send("wish",target,"?");
    var wish=Bridge.Read(test,"request");
    if(wish.Length!=6 || wish[3]!="wish" || wish[4]!=target || wish[5]!="?")throw new Exception("wish command");
    stages[Stage(target)]='+';
    Report(new string(stages));State(wish[1]);Poll();
    if(Wish(Stage(target)).IsEnabled || (string)Wish(Stage(target)).Content!="已完成" ||
        !Wish(Stage("Bay Final Treasure Pre")).IsEnabled || ((TextBlock)w.FindName("ExtraHint")).Text!="OK")
        throw new Exception("wish receipt");
    Report("");Poll();
    if(Wish().IsEnabled)throw new Exception("empty report");
    Bridge.Write(test,"effects","other","",Bridge.Version,"",new string(stages));Poll();
    if(((Panel)records.Children[7]).Children[0] is DockPanel && Wish().IsEnabled)throw new Exception("stale wish session");
    Bridge.Write(test,"state","session",DateTime.UtcNow.Ticks.ToString(),"Room","0","0","gate","0","1","","","0");Poll();
    if(((Button)((Panel)records.Children[0]).Children[0]).IsEnabled)throw new Exception("missing live report");
    Bridge.Write(test,"state","offline");Poll();
    if(Wish().IsEnabled)throw new Exception("offline wish");
    var disk=(Save)typeof(Client).GetField("save",access).GetValue(c);
    var totals=disk.Progress();
    foreach(int index in new[]{0,2,4}) {
        var header=(Panel)records.Children[index];
        string caption=(string)((Button)header.Children[1]).Content;
        var group=ProgressReport.Books.Where(j=>caption.Contains(j.Group)).ToArray();
        bool available=!Save.Running && group.Any(j=>totals[j]<j.Target || (j.Kind=="Hunter" && !disk.HasBook));
        if(group.Length==0 || caption.Contains("离线只读") || ((Button)header.Children[0]).IsEnabled!=available)
            throw new Exception("offline journal "+caption);
    }
    Press((Button)((Panel)records.Children[6]).Children[0]);
    Render("SilkLoom/src/Offline",870,630);
    Console.WriteLine("PASS live pins / journal / blocked fallback / offline journals");
    var other=Directory.CreateDirectory(Path.Combine(test,"second")).FullName;
    typeof(Client).GetField("local",access).SetValue(c,other);
    typeof(Client).GetMethod("LoadExtras",access).Invoke(c,null);
    if(speed.Text!="1" || ((CheckBox)w.FindName("Easy")).IsChecked==true || Extras.Read(test).Speed!=1.75f || File.Exists(Path.Combine(other,"extras")))
        throw new Exception("slot isolation");
    Console.WriteLine("PASS auto apply / invalid input / ACK / wishes / disconnect / isolation");
    ((TextBox)w.FindName("Search")).Text="音乐图鉴";
    if(((Panel)records.Children[1]).Children.Count!=7)throw new Exception("music");
    Render("SilkLoom/src/Music",830,660);
    Console.WriteLine("PASS magnet / 2 marks / warp / ACK / ghost / drawer");
    if(!Save.Running) {
        var dir=Directory.CreateDirectory(Path.Combine(test,"copy")).FullName;
        var path=Path.Combine(dir,Path.GetFileName(disk.FilePath));
        File.Copy(disk.FilePath,path);
        typeof(Client).GetMethod("Load",access).Invoke(c,new object[]{dir,disk.Slot});
        var selected=(Save)typeof(Client).GetField("save",access).GetValue(c);
        if(selected.FilePath!=path)throw new Exception("test slot mismatch");
        var apply=(Button)w.FindName("Apply");
        foreach(int tab in new[]{0,1,3,2}) {
            Click("Tabs",tab);
            if((string)apply.Content!="应用到存档" || ((TextBlock)w.FindName("Status")).Text!="")
                throw new Exception("offline controls");
        }
        var compass=Item.All.Single(i=>i.Id=="Compass");
        Click("Rows",0);
        if(!apply.IsEnabled)throw new Exception("offline pin");
        Render("SilkLoom/src/OfflineItems",825,495);
        typeof(Client).GetMethod("ApplyToDisk",access).Invoke(c,new object[]{selected});
        var updated=new Save(path,disk.Slot);
        if(updated.Active(compass)==disk.Active(compass) || !Directory.GetFiles(updated.BackupPath,"*.dat").Any())
            throw new Exception("offline pin persistence");
        typeof(Client).GetField("local",access).SetValue(c,test);
        State("");Poll();
        if((string)apply.Content!="应用到游戏")throw new Exception("reconnect");
        Console.WriteLine("PASS offline equipment / backup / reconnect");
    }
 }
}
