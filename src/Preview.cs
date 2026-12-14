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
    Click("Tabs",4);

    Console.WriteLine(((TextBlock)w.FindName("Connection")).Text);
    Render("SilkLoom/src/Detect",850,560);
    Console.WriteLine(string.Join("/",((ComboBox)w.FindName("Fonts")).Items.Cast<object>()));
    var test=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"SilkLoom-"+Guid.NewGuid())).FullName;
    const BindingFlags access=BindingFlags.Instance|BindingFlags.NonPublic;
    typeof(Client).GetField("local",access).SetValue(c,test);
    void Press(ButtonBase button)=>button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    var m=(CheckBox)w.FindName("Magnet");
    m.IsChecked=true;Press(m);
    if(Bridge.Read(test,"magnet")[0]!="1") throw new Exception("Magnet");
    Click("Tabs",4);
    void Poll()=>typeof(Client).GetMethod("Poll",access).Invoke(c,null);
    void State(string ack)=>Bridge.Write(test,"state","session",DateTime.UtcNow.Ticks.ToString(),"Test_Room","12","35","left1","0","1",ack,"OK","1");
    Bridge.Write(test,"effects","session","","1.1.0");
    State("");Poll();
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
    Click("Tabs",5);
    Render("SilkLoom/src/Misc",870,630);
    var jump=(CheckBox)w.FindName("Jump");
    jump.IsChecked=true;Press(jump);
    if(!Extras.Jump(test))throw new Exception("jump not saved");
    Extras.SetJump(test,false);Poll();
    if(jump.IsChecked!=false)throw new Exception("jump not synced");
    ((TextBox)w.FindName("Speed")).Text="1.75";
    Press((Button)w.FindName("SaveExtras"));
    if(Extras.Read(test).Speed!=1.75f)throw new Exception("speed");
    var records=(Panel)w.FindName("Records");
    if(records.Children.Count!=8)throw new Exception("groups");
    Press((Button)((Panel)records.Children[0]).Children[1]);
    if(((Panel)records.Children[1]).Children.Count!=265)throw new Exception("journal");
    Press((Button)((Panel)records.Children[0]).Children[1]);
    if(records.Children[1].Visibility!=Visibility.Collapsed)throw new Exception("collapse");
    ((TextBox)w.FindName("Search")).Text="音乐图鉴";
    if(((Panel)records.Children[1]).Children.Count!=7)throw new Exception("music");
    Render("SilkLoom/src/Music",830,660);
    Console.WriteLine("PASS magnet / 2 marks / warp / ACK / ghost / drawer");
 }
}
