using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

class Icon {
    static DrawingVisual Needle(bool small) {
        var v=new DrawingVisual();
        using(var g=v.RenderOpen()) {
            var pink=new SolidColorBrush(Color.FromRgb(255,98,157));
            var rim=new SolidColorBrush(Color.FromRgb(190,32,100));
            var blush=new SolidColorBrush(Color.FromRgb(255,185,213));
            Pen Stroke(Brush color,double width)=>new Pen(color,width) {
                StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round
            };
            void Thread(string path) {
                var silk=Geometry.Parse(path);
                g.DrawGeometry(null,Stroke(rim,small?5.5:4.2),silk);
                g.DrawGeometry(null,Stroke(pink,small?3.5:3),silk);
                if(!small)g.DrawGeometry(null,Stroke(blush,0.85),silk);
            }
            Thread(small?"M46,17 C25,-10 10,26 4,15":
                "M46,17 C26,-8 19,18 10,20 C0,22 3,8 11,11 C19,14 19,30 31,26");

            // Keep the eye open and the white edge legible at taskbar sizes.
            g.PushTransform(new RotateTransform(-45,32,32));
            g.PushTransform(new ScaleTransform(0.945,0.96,0,32));
            var outline=Geometry.Parse("M-9,32 L41,27 Q45,27 49,25 C61,19 72,23 72,32 C72,41 61,45 49,39 Q45,37 41,37 Z");
            g.DrawGeometry(Brushes.White,null,outline);
            g.DrawGeometry(blush,null,Geometry.Parse("M-9,32 L46,32 Q60,48 71,32 C71,42 58,43 49,39 Q45,37 41,37 Z"));
            g.DrawGeometry(null,Stroke(rim,small?3:2),outline);
            g.DrawGeometry(rim,null,Geometry.Parse("M49,32 C55,26 66,25 66,32 C66,39 55,38 49,32 Z"));
            g.DrawGeometry(pink,null,Geometry.Parse("M34,32 L41,29 46,32 41,35 Z"));
            g.Pop();
            g.Pop();

            Thread(small?"M48,16 C64,24 51,38 60,46":
                "M48,16 C67,28 43,32 54,45 C60,53 63,38 55,39 C46,40 48,56 34,57");
        }
        return v;
    }
    [System.STAThread]
    public static void Main(string[] args) {
        var large=Needle(false);
        var small=Needle(true);
        int[] sizes={16,24,32,48,64,96,128,256};
        using(var w=new BinaryWriter(File.Create(args[0]))) {
            w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            var images=new MemoryStream();
            foreach(int size in sizes) {
                var b=new RenderTargetBitmap(size,size,1.5*size,1.5*size,PixelFormats.Pbgra32);
                b.Render(size<=24?small:large);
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
