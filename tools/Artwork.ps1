$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Generic;
public static class Artwork
{
    static Bitmap Mark(int size)
    {
        var b = new Bitmap(size,size);
        using (var g = Graphics.FromImage(b))
        using (var shape = new GraphicsPath())
        using (var fill = new LinearGradientBrush(new Point(0,0),new Point(220,256),Color.FromArgb(53,96,245),Color.FromArgb(24,36,114)))
        using (var line = new Pen(Color.FromArgb(76,242,208),20))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(size/256f,size/256f);
            shape.AddArc(1,1,116,116,180,90); shape.AddArc(139,1,116,116,270,90);
            shape.AddArc(139,139,116,116,0,90); shape.AddArc(1,139,116,116,90,90);
            shape.CloseFigure(); g.FillPath(fill,shape);
            line.StartCap = line.EndCap = LineCap.Round;
            g.DrawArc(line,46,46,164,164,43,274);
            g.FillEllipse(line.Brush,167,169,39,39);
            g.FillPolygon(Brushes.White,new Point[]{new Point(105,79),new Point(181,128),new Point(105,177)});
        }
        return b;
    }
    public static void Write(string dir)
    {
        using (var banner = new Bitmap(1280, 400))
        using (var g = Graphics.FromImage(banner))
        using (var mark = Mark(220))
        using (var bg = new LinearGradientBrush(new Point(0,0),new Point(1280,400),Color.FromArgb(14,23,52),Color.FromArgb(32,53,127)))
        using (var accent = new SolidBrush(Color.FromArgb(79,241,205)))
        using (var muted = new SolidBrush(Color.FromArgb(189,207,250)))
        using (var guide = new Pen(Color.FromArgb(54,108,140,255),2))
        using (var title = new Font("Segoe UI",74,FontStyle.Bold,GraphicsUnit.Pixel))
        using (var line = new Font("Microsoft YaHei UI",32,FontStyle.Bold,GraphicsUnit.Pixel))
        using (var sub = new Font("Microsoft YaHei UI",24,FontStyle.Regular,GraphicsUnit.Pixel))
        using (var small = new Font("Segoe UI",18,FontStyle.Bold,GraphicsUnit.Pixel))
        {
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.FillRectangle(bg,0,0,1280,400);
            for (int i=0;i<5;i++) g.DrawEllipse(guide,894-42*i,35-42*i,330+84*i,330+84*i);
            g.DrawImageUnscaled(mark,949,90);
            g.FillEllipse(accent,1049,25,20,20);
            g.FillEllipse(accent,798,190,18,18);
            g.DrawString("WINDOWS   /   DESKTOP AUTOMATION",small,accent,68,53);
            g.DrawString("FlowRecorder",title,Brushes.White,59,78);
            g.DrawString("Windows 桌面自动化脚本录制与重放",line,Brushes.White,65,198);
            g.DrawString("桌面软件与手游 PC 客户端    ·    拟人操作    ·    条件分支    ·    离线分享",sub,muted,66,278);
            banner.Save(Path.Combine(dir,"banner.png"),ImageFormat.Png);
        }
        var frames = new List<byte[]>();
        int[] sizes = {16,24,32,48,64,128,256};
        foreach(int s in sizes)
            using(var bitmap=Mark(s))
            using(var stream=new MemoryStream())
            {
                bitmap.Save(stream,ImageFormat.Png);
                frames.Add(stream.ToArray());
                if(s==256) File.WriteAllBytes(Path.Combine(dir,"logo.png"),stream.ToArray());
            }
        using(var w=new BinaryWriter(File.Create(Path.Combine(dir,"FlowRecorder.ico"))))
        {
            w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)sizes.Length);
            int offset=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++) {
                w.Write((byte)sizes[i]); w.Write((byte)sizes[i]); w.Write((ushort)0);
                w.Write((ushort)1); w.Write((ushort)32); w.Write(frames[i].Length);w.Write(offset);
                offset+=frames[i].Length;
            }
            foreach(var frame in frames) w.Write(frame);
        }
    }
}
"@
[Artwork]::Write((Resolve-Path "$PSScriptRoot\..\assets").Path)
