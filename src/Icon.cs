using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

class Icon {
    [System.STAThread]
    public static void Main(string[] args) {
        var v=new DrawingVisual();
        using(var g=v.RenderOpen()) {
            var pink=new SolidColorBrush(Color.FromRgb(238,91,151));
            var deep=new SolidColorBrush(Color.FromRgb(181,42,106));
            g.DrawGeometry(pink,new Pen(deep,1.5),Geometry.Parse("M23,20 L14,42 9,35 3,35 18,18 Z M25,20 L34,42 39,35 45,35 30,18 Z"));
            g.DrawGeometry(pink,new Pen(deep,1.5),Geometry.Parse("M24,17 C10,1 2,2 2,16 C2,31 13,29 24,21 C35,29 46,31 46,16 C46,2 38,1 24,17 Z"));
            g.DrawGeometry(Brushes.White,null,Geometry.Parse("M18,18 Q6,7 8,18 Q9,22 18,18 M30,18 Q42,7 40,18 Q39,22 30,18"));
            g.DrawGeometry(Brushes.White,new Pen(deep,1.5),Geometry.Parse("M24,12 L30,19 24,26 18,19 Z"));
        }
        int[] sizes={16,24,32,48,64,96,128,256};
        using(var w=new BinaryWriter(File.Create(args[0]))) {
            w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            var images=new MemoryStream();
            foreach(int size in sizes) {
                var b=new RenderTargetBitmap(size,size,2*size,2*size,PixelFormats.Pbgra32);
                b.Render(v);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(b));
                using(var ms=new MemoryStream()) {
                    encoder.Save(ms);
                    w.Write(new byte[]{(byte)size,(byte)size,0,0,1,0,32,0});
                    w.Write((int)ms.Length);w.Write(offset);offset+=(int)ms.Length;
                    ms.WriteTo(images);
                }
            }
            w.Write(images.ToArray());
        }
    }
}
