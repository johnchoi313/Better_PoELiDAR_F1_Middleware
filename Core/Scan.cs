using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SxL.Lidar
{
    public struct Point2
    {
        public double X, Y;
        public Point2(double x, double y) { X=x; Y=y; }
        public double Distance(Point2 b) { return Math.Sqrt((X-b.X)*(X-b.X)+(Y-b.Y)*(Y-b.Y)); }
    }

    public struct Ray
    {
        public int Mm, Intensity;
        public Point2 Position;
        public Ray(double radians, int mm, int intensity)
        {
            Mm=mm; Intensity=intensity;
            Position=new Point2(Math.Sin(radians)*mm,Math.Cos(radians)*mm);
        }
    }

    // Map the unit square to the four corners, then invert that projective map.
    public class Surface
    {
        public readonly Point2[] Corners;
        readonly double a,b,d,e,g,h;
        public Surface(params Point2[] p)
        {
            if(p.Length!=4) throw new ArgumentException("Four corners required");
            double sign=0;
            for(int i=0;i<4;i++)
            {
                Point2 u=p[i], v=p[(i+1)%4], w=p[(i+2)%4];
                double cross=(v.X-u.X)*(w.Y-v.Y)-(v.Y-u.Y)*(w.X-v.X);
                if(Math.Abs(cross)<1 || cross*sign<0) throw new ArgumentException("Select a convex area in corner order");
                sign=cross;
            }
            Corners=(Point2[])p.Clone();
            double x1=p[1].X-p[2].X, x2=p[3].X-p[2].X, x3=p[0].X-p[1].X+p[2].X-p[3].X;
            double y1=p[1].Y-p[2].Y, y2=p[3].Y-p[2].Y, y3=p[0].Y-p[1].Y+p[2].Y-p[3].Y;
            double det=x1*y2-x2*y1;
            g=(x3*y2-x2*y3)/det; h=(x1*y3-x3*y1)/det;
            a=p[1].X-p[0].X+g*p[1].X; b=p[3].X-p[0].X+h*p[3].X;
            d=p[1].Y-p[0].Y+g*p[1].Y; e=p[3].Y-p[0].Y+h*p[3].Y;
        }
        public bool Project(Point2 p,out Point2 uv)
        {
            double A=a-g*p.X,B=b-h*p.X,D=d-g*p.Y,E=e-h*p.Y;
            double x=p.X-Corners[0].X,y=p.Y-Corners[0].Y,det=A*E-B*D;
            uv=new Point2((x*E-B*y)/det,(A*y-D*x)/det);
            return uv.X>=0 && uv.Y>=0 && uv.X<=1 && uv.Y<=1;
        }
    }

    public class Touch
    {
        public int Id, Seen, Missed;
        public Point2 Position, UV, Raw;
    }
    public class Detector
    {
        public int Range=6000, MinIntensity=0, Gap=90, MinPoints=2, Margin=60;
        public Surface Area=new Surface(new Point2(-2400,3700),new Point2(2400,3700),new Point2(2400,400),new Point2(-2400,400));
        public Ray[] Background;
        public bool[] Active;
        public List<Touch> Touches=new List<Touch>();
        public int MinRange, StartAngle=-135, EndAngle=135, MinWidth, MaxWidth=30000;
        public int Smooth, Hold, Delay, Match=150, Deadband;
        public bool FlipX, FlipY;
        List<Touch> tracks=new List<Touch>();
        int next=1;
        public int Remaining;
        int[] samples;
        double[] means;
        public void Learn(int frames)
        {
            Remaining=frames; Background=null; samples=null;
        }
        void Accumulate(Ray[] scan)
        {
            if(samples==null || samples.Length!=scan.Length)
            {
                samples=new int[scan.Length]; means=new double[scan.Length];
            }
            for(int i=0;i<scan.Length;i++)
                if(scan[i].Mm>0)means[i]+=(scan[i].Mm-means[i])/++samples[i];
            if(--Remaining==0)
            {
                Background=(Ray[])scan.Clone();
                for(int i=0;i<scan.Length;i++)Background[i].Mm=(int)Math.Round(means[i]);
            }
        }
        public void Process(Ray[] scan)
        {
            if(Background!=null && Background.Length!=scan.Length) Background=null;
            Active=new bool[scan.Length];
            if(scan.Length==0 || Remaining>0)
            {
                if(scan.Length>0)Accumulate(scan);
                tracks.Clear();Touches.Clear();return;
            }
            var contacts=new List<Touch>();
            Point2 sum=new Point2(),uv;
            int n=0;
            for(int i=0;i<=scan.Length;i++)
            {
                Ray r=i<scan.Length?scan[i]:new Ray();
                double angle=270.0*i/scan.Length-135;
                bool valid=r.Mm>0 && r.Mm>=MinRange && angle>=StartAngle && angle<=EndAngle && r.Mm<=Range && r.Intensity>=MinIntensity &&
                    (Background==null || Background[i].Mm==0 || r.Mm+Margin<Background[i].Mm) &&
                    Area.Project(r.Position,out uv);
                if(n>0 && (!valid || r.Position.Distance(scan[i-1].Position)>Gap))
                {
                    Point2 center=new Point2(sum.X/n,sum.Y/n);
                    double width=scan[i-n].Position.Distance(scan[i-1].Position);
                    if(width>=MinWidth && width<=MaxWidth && n>=MinPoints && Area.Project(center,out uv))
                        contacts.Add(new Touch{Position=center,Raw=center,UV=uv});
                    n=0; sum=new Point2();
                }
                if(valid)
                {
                    Active[i]=true;
                    sum.X+=r.Position.X; sum.Y+=r.Position.Y; n++;
                }
            }
            // Associate closest pairs first. Match raw centroids so smoothing does not cause ID churn.
            var pairs=new List<Tuple<double,Touch,Touch>>();
            foreach(var t in contacts)
                foreach(var old in tracks)
                {
                    double distance=t.Raw.Distance(old.Raw);
                    if(distance<=Match)pairs.Add(Tuple.Create(distance,t,old));
                }
            pairs.Sort((x,y)=>x.Item1.CompareTo(y.Item1));
            var used=new HashSet<int>();
            foreach(var pair in pairs)
            {
                Touch t=pair.Item2,old=pair.Item3;
                if(t.Id!=0 || !used.Add(old.Id))continue;
                t.Id=old.Id;t.Seen=old.Seen+1;
                double k=t.Raw.Distance(old.Position)<=Deadband?0:1-Smooth/100.0;
                t.Position=new Point2(old.Position.X+(t.Position.X-old.Position.X)*k,
                                      old.Position.Y+(t.Position.Y-old.Position.Y)*k);
            }
            foreach(var t in contacts)if(t.Id==0){t.Id=next++;t.Seen=1;}
            foreach(var old in tracks)
                if(!used.Contains(old.Id) && old.Seen>Delay && ++old.Missed<=Hold)contacts.Add(old);
            tracks=contacts;
            Touches=new List<Touch>();
            foreach(var t in tracks)
            {
                if(t.Seen<=Delay || !Area.Project(t.Position,out uv))continue;
                t.UV=new Point2(FlipX?1-uv.X:uv.X,FlipY?1-uv.Y:uv.Y);
                Touches.Add(t);
            }
        }
        public string Json(long frame)
        {
            var s=new StringBuilder("{\"frame\":").Append(frame).Append(",\"touches\":[");
            for(int i=0;i<Touches.Count;i++)
            {
                var t=Touches[i];
                if(i>0)s.Append(',');
                s.AppendFormat(CultureInfo.InvariantCulture,"{{\"id\":{0},\"x\":{1:F5},\"y\":{2:F5}",t.Id,t.UV.X,t.UV.Y).Append('}');
            }
            return s.Append("]}").ToString();
        }
    }
}
