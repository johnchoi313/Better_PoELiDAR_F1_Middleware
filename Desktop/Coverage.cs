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
        return labels;
    }
}
