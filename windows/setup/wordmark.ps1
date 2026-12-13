# Build the installer and preview wordmark from the same type outlines.
$ErrorActionPreference='Stop'
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
public static class ShelfType {
    static string N(float n){return n.ToString("0.##",CultureInfo.InvariantCulture);}
    static string SvgPath(GraphicsPath p){
        var data=p.PathData;
        var result=new StringBuilder();
        int curve=0;
        for(int i=0;i<data.Points.Length;i++){
            var pt=data.Points[i]; var kind=data.Types[i]&7;
            result.Append(kind==0?"M":kind==1?"L":curve++%3==0?"C":" ");
            result.Append(N(pt.X)+" "+N(pt.Y));
            if((data.Types[i]&128)!=0)result.Append("Z");
        }
        return result.ToString();
    }
    static GraphicsPath Glyph(FontFamily f,char c){
        var p=new GraphicsPath();
        p.AddString(c.ToString(),f,0,100,PointF.Empty,StringFormat.GenericTypographic);
        return p;
    }
    public static void Write(string folder){
        using(var font=new FontFamily("Arial Black"))
        using(var mark=new GraphicsPath(FillMode.Winding))
        using(var cap=Glyph(font,'H')){
            // The record and capital letters share a cap line and baseline.
            var box=cap.GetBounds();
            float height=box.Height;
            float x=0;
            string text="SelfCoverflow";
            float[] gap={0,3,5,3,15,2,-1,-1,5,1,3,5,-1};
            for(int i=0;i<text.Length;i++){
                using(var p=Glyph(font,text[i])){
                    float w=i<4?1f:.945f;
                    using(var m=new Matrix(w,0,0,1,x+gap[i]-w*p.GetBounds().Left,5-box.Top))p.Transform(m);
                    x=p.GetBounds().Right;
                    mark.AddPath(p,false);
                }
            }
            int width=(int)Math.Ceiling(x+2),h=(int)Math.Ceiling(height+10);
            string svg="<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 "+width+" "+h+"'><title>Self Coverflow</title><path fill='#1d1d1f' d='"+SvgPath(mark)+"'/></svg>";
            File.WriteAllText(Path.Combine(folder,"wordmark.svg"),svg);
            using(var bitmap=new Bitmap(width*2,h*2,PixelFormat.Format24bppRgb))
            using(var g=Graphics.FromImage(bitmap))
            using(var ink=new SolidBrush(Color.FromArgb(29,29,31))){
                g.Clear(Color.White);g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(2,2);
                g.FillPath(ink,mark);
                bitmap.Save(Path.Combine(folder,"wordmark.bmp"),ImageFormat.Bmp);
            }
            Console.WriteLine(width+" x "+h+", cap "+height);
        }
    }
}
'@
[ShelfType]::Write($PSScriptRoot)
