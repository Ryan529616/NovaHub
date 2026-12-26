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
        using(var purple=new SolidBrush(Color.FromArgb(82,74,227)))
        using(var mint=new SolidBrush(Color.FromArgb(184,247,227)))
        using(var pen=new Pen(Color.White,2.3f))
        using(var rim=new Pen(purple,1.4f))
        using(var png=new MemoryStream()){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(n/40f,n/40f);
            border.AddArc(0,0,26,26,180,90);border.AddArc(14,0,26,26,270,90);
            border.AddArc(14,14,26,26,0,90);border.AddArc(0,14,26,26,90,90);
            border.CloseFigure();g.FillPath(purple,border);
            foreach(int angle in new[]{-39,39}){
                var state=g.Save();g.TranslateTransform(20,20);g.RotateTransform(angle);
                g.DrawEllipse(pen,-14,-6.6f,28,13.2f);g.Restore(state);
            }
            g.FillEllipse(mint,25.5f,7.5f,7,7);g.DrawEllipse(rim,25.5f,7.5f,7,7);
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
