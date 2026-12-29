using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

// Rasterize the Hub's existing public/orbit.svg geometry at native Windows icon sizes.
static class BuildIcon {
    static byte[] Render(int n){
        using(var bitmap=new Bitmap(n,n))
        using(var g=Graphics.FromImage(bitmap))
        using(var border=new GraphicsPath())
        using(var purple=new LinearGradientBrush(new Point(0,0),new Point(40,40),Color.FromArgb(93,86,232),Color.FromArgb(48,38,121)))
        using(var mint=new SolidBrush(Color.FromArgb(123,255,215)))
        using(var pen=new Pen(Color.White,4.2f))
        using(var rim=new Pen(purple,1.4f))
        using(var png=new MemoryStream()){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(n/40f,n/40f);
            border.AddArc(0,0,26,26,180,90);border.AddArc(14,0,26,26,270,90);
            border.AddArc(14,14,26,26,0,90);border.AddArc(0,14,26,26,90,90);
            border.CloseFigure();g.FillPath(purple,border);
            pen.StartCap=pen.EndCap=LineCap.Round;
            pen.LineJoin=LineJoin.Round;
            using(var nmark=new GraphicsPath()){
                nmark.AddLine(10.5f,29,10.5f,13.5f);
                nmark.AddBezier(10.5f,13.5f,10.5f,9.8f,11.8f,9.3f,14.5f,12);
                nmark.AddLine(14.5f,12,25.5f,28);
                nmark.AddBezier(25.5f,28,28.2f,30.7f,29.5f,30.2f,29.5f,26.5f);
                nmark.AddLine(29.5f,26.5f,29.5f,11);
                g.DrawPath(pen,nmark);
            }
            g.FillEllipse(mint,25.3f,6.8f,8.4f,8.4f);g.DrawEllipse(rim,25.3f,6.8f,8.4f,8.4f);
            bitmap.Save(png,ImageFormat.Png);return png.ToArray();
        }
    }
    static void Main(string[] args){
        int[] sizes={16,20,24,32,40,48,64,128,256};
        var frames=Array.ConvertAll(sizes,Render);
        using(var file=new BinaryWriter(File.Create(args[0]))){
            file.Write((short)0);file.Write((short)1);file.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++){
                file.Write((byte)sizes[i]);file.Write((byte)sizes[i]);file.Write((short)0);
                file.Write((short)1);file.Write((short)32);
                file.Write(frames[i].Length);file.Write(offset);offset+=frames[i].Length;
            }
            foreach(var frame in frames)file.Write(frame);
        }
    }
}
