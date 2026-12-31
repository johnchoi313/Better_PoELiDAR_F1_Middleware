using System;
using System.Drawing;
using System.Collections.Generic;

partial class Map
{
    static PointF Along(PointF center,double degrees,float radius)
    {
        double a=degrees*Math.PI/180;
        return new PointF(center.X+radius*(float)Math.Sin(a),center.Y-radius*(float)Math.Cos(a));
    }
    // Keep labels on the visible part of each boundary when zoomed in.
    static bool ClipArm(float origin,float direction,float length,ref float from,ref float to)
    {
        if(Math.Abs(direction)<.000001f)return origin>=0 && origin<=length;
        float a=-origin/direction,b=(length-origin)/direction;
        from=Math.Max(from,Math.Min(a,b));
        to=Math.Min(to,Math.Max(a,b));
        return to>=from;
    }

    internal static string ArmCaption(ScanLimits limits,bool start)
    {
        string name=limits.Start==limits.End?"Min/Max":start?"Min":"Max";
        return name+" "+(start?limits.Start:limits.End).ToString("+0;-0;0")+"°";
    }

    void DrawArmCaption(Graphics g,List<RectangleF> labels,PointF center,Sensor sensor,
                        bool start,float near,float far,Brush ink,Brush background)
    {
        var limits=sensor.Limits;
        double bearing=sensor.Pose.Degrees+(start?limits.Start:limits.End);
        var unit=Along(PointF.Empty,bearing,1);
        if(!ClipArm(center.X,unit.X,Width,ref near,ref far) ||
           !ClipArm(center.Y,unit.Y,Height,ref near,ref far))return;
        string caption=ArmCaption(limits,start);
        var font=SystemFonts.MessageBoxFont;
        var size=g.MeasureString(caption,font);
        float w=size.Width+6,h=size.Height+2;
        var best=RectangleF.Empty;
        float cost=float.MaxValue;
        for(int k=0;k<9;k++){
            float fraction=.7f+(k%2==0?1:-1)*((k+1)/2)*.13f;
            if(fraction>1)continue;
            var p=Along(center,bearing,near+(far-near)*fraction);
            var rect=new RectangleF(Math.Max(2,Math.Min(Width-w-2,p.X-w/2)),
                                    Math.Max(2,Math.Min(Height-h-2,p.Y-h/2)),w,h);
            float overlap=0;
            foreach(var other in labels){
                var intersection=RectangleF.Intersect(rect,other);
                overlap+=intersection.Width*intersection.Height;
            }
            if(overlap<cost){cost=overlap;best=rect;}
            if(cost==0)break;
        }
        labels.Add(best);
        g.FillRectangle(background,best);
        g.DrawString(caption,font,ink,best.X+3,best.Y+1);
    }

    List<RectangleF> DrawCoverage(Graphics g)
    {
        var labels=new List<RectangleF>{new RectangleF(0,Height-62,Width,62)};
        var box=Array.ConvertAll(Engine.Area.Corners,ScreenPoint);
        if(GridVisible){
            for(int j=0;j<2;j++){
                var end=box[j==0?1:3];
                labels.Add(new RectangleF(Math.Min(box[0].X,end.X)-3,Math.Min(box[0].Y,end.Y)-3,
                    Math.Abs(box[0].X-end.X)+42,Math.Abs(box[0].Y-end.Y)+26));
            }
        }
        for(int j=0;j<Sensors.Count;j++){
            var p=Marker(j);
            labels.Add(new RectangleF(p.X-14,p.Y-14,28,28));
            var handle=HeadingHandle(j);
            labels.Add(new RectangleF(handle.X-8,handle.Y-10,j==Selected && !Locked?70:16,21));
        }
        for(int i=0;i<Sensors.Count;i++){
            var sensor=Sensors[i];
            var center=Marker(i);
            double heading=sensor.Pose.Degrees;
            var limits=sensor.Limits;
            if(!limits.Valid)continue;
            float near=limits.Near*ScaleMm,range=limits.Far*ScaleMm;
            float start=(float)heading+limits.Start-90;
            int sweep=limits.End-limits.Start;
            using(var edge=new Pen(Color.FromArgb(170,sensor.Tint),1.5f))
            using(var ring=new Pen(Color.FromArgb(i==Selected?68:38,sensor.Tint)))
            using(var text=new SolidBrush(sensor.Tint))
            using(var bg=new SolidBrush(Color.FromArgb(210,BackColor))){
                foreach(int angle in new[]{limits.Start,limits.End})
                    g.DrawLine(edge,Along(center,heading+angle,near),Along(center,heading+angle,range));
                if(sweep==0)continue;
                if(near>0)g.DrawArc(edge,center.X-near,center.Y-near,2*near,2*near,start,sweep);
                g.DrawArc(edge,center.X-range,center.Y-range,2*range,2*range,start,sweep);
                for(int mm=1000;mm<=limits.Far;mm+=1000){
                    if(mm<limits.Near)continue;
                    float r=mm*ScaleMm;
                    if(mm!=limits.Near && mm!=limits.Far)
                        g.DrawArc(ring,center.X-r,center.Y-r,2*r,2*r,start,sweep);
                    if(!Meters.Checked)continue;
                    string label=(mm/1000.0).ToString("0.###")+" m";
                    var size=g.MeasureString(label,SystemFonts.MessageBoxFont);
                    for(int k=0;k<=10;k++){
                        double angle=k==10?(limits.Start+limits.End)*.5:(k%2==0?1:-1)*(22+26*(k/2));
                        if(angle<limits.Start || angle>limits.End)continue;
                        var p=Along(center,heading+angle,r);
                        var rect=new RectangleF(p.X-size.Width/2,p.Y-size.Height/2,size.Width,size.Height);
                        if(!ClientRectangle.Contains(Rectangle.Ceiling(rect)) || labels.Exists(other=>other.IntersectsWith(rect)))continue;
                        labels.Add(rect);g.FillRectangle(bg,rect);
                        g.DrawString(label,SystemFonts.MessageBoxFont,text,rect.Location);
                        break;
                    }
                }
            }
        }
        for(int i=0;i<Sensors.Count;i++){
            var sensor=Sensors[i];
            var limits=sensor.Limits;
            if(!limits.Valid)continue;
            float near=limits.Near*ScaleMm,far=limits.Far*ScaleMm;
            using(var ink=new SolidBrush(sensor.Tint))
            using(var bg=new SolidBrush(Color.FromArgb(230,BackColor))){
                DrawArmCaption(g,labels,Marker(i),sensor,true,near,far,ink,bg);
                if(limits.Start!=limits.End)DrawArmCaption(g,labels,Marker(i),sensor,false,near,far,ink,bg);
            }
        }
        return labels;
    }
}
