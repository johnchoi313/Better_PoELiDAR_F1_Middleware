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
        public Point2 Unproject(Point2 uv)
        {
            double z=1+g*uv.X+h*uv.Y;
            return new Point2((a*uv.X+b*uv.Y+Corners[0].X)/z,(d*uv.X+e*uv.Y+Corners[0].Y)/z);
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
        public long Id, Seen, Missed;
        public Point2 Position, UV, Raw;
        public double RadiusMm;
        public int PointCount { get; private set; }
        // Reference slices of immutable scans without copying the underlying points.
        internal readonly List<ArraySegment<Ray>> Samples=new List<ArraySegment<Ray>>();
        internal void Measure()
        {
            double max=0;
            PointCount=0;
            foreach(var slice in Samples){
                PointCount+=slice.Count;
                for(int i=slice.Offset;i<slice.Offset+slice.Count;i++){
                    var p=slice.Array[i].Position;
                    double dx=p.X-Raw.X,dy=p.Y-Raw.Y;
                    max=Math.Max(max,dx*dx+dy*dy);
                }
            }
            RadiusMm=Math.Sqrt(max);
        }
    }
    public class Detector
    {
        public int Range=6000, MinIntensity=0, Gap=90, MinPoints=2, Margin=60;
        public Surface Area=new Surface(new Point2(-2400,3700),new Point2(2400,3700),new Point2(2400,400),new Point2(-2400,400));
        public Ray[] Background;
        public bool[] Active;
        public List<Touch> Touches=new List<Touch>();
        public int MinRange, StartAngle=-135, EndAngle=135, MinWidth, MaxWidth=30000;
        public int Smooth, SizeSmooth, Hold, Delay, Match=150, Deadband;
        public bool FlipX, FlipY, CenteredX, CenteredY;
        public Point2 GridSize
        {
            get{
                var c=Area.Corners;
                return new Point2(c[0].Distance(c[1])/1000,c[0].Distance(c[3])/1000);
            }
        }
        public Point2 Orient(Point2 uv)
        {
            return new Point2(FlipX?1-uv.X:uv.X,FlipY?1-uv.Y:uv.Y);
        }
        public Point2 BoxMeters(Point2 oriented)
        {
            var size=GridSize;
            return new Point2((oriented.X-(CenteredX?0.5:0))*size.X,(oriented.Y-(CenteredY?0.5:0))*size.Y);
        }
        List<Touch> tracks=new List<Touch>();
        long next=1;
        bool wrapped;
        long AllocateId()
        {
            // A touch may still be active or held when the sequence restarts.
            while(wrapped && tracks.Exists(t=>t.Id==next))next=Counters.Next(next);
            long id=next;
            next=Counters.Next(next);
            if(next==1)wrapped=true;
            return id;
        }
        public int Remaining;
        int[] samples;
        double[] means;
        public void Learn(int frames)
        {
            Remaining=frames; samples=null; means=null;
            if(frames==0)Background=null;
        }
        public void CancelLearning(){Remaining=0;samples=null;means=null;}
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
        public bool IsBackground(int i,Ray ray)
        {
            return Background!=null && i<Background.Length && Background[i].Mm>0 &&
                ray.Mm+Margin>=Background[i].Mm;
        }
        public void Process(Ray[] scan)
        {
            if(scan.Length>0 && Background!=null && Background.Length!=scan.Length) Background=null;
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
                    !IsBackground(i,r) &&
                    Area.Project(r.Position,out uv);
                if(n>0 && (!valid || r.Position.Distance(scan[i-1].Position)>Gap))
                {
                    Point2 center=new Point2(sum.X/n,sum.Y/n);
                    double width=scan[i-n].Position.Distance(scan[i-1].Position);
                    if(width>=MinWidth && width<=MaxWidth && n>=MinPoints && Area.Project(center,out uv))
                        contacts.Add(new Touch{Position=center,Raw=center,UV=uv,Samples={new ArraySegment<Ray>(scan,i-n,n)}});
                    n=0; sum=new Point2();
                }
                if(valid)
                {
                    Active[i]=true;
                    sum.X+=r.Position.X; sum.Y+=r.Position.Y; n++;
                }
            }
            Track(contacts);
        }

        // Merge detections already registered in the shared plane (millimeters).
        // At most one observation from each sensor contributes to a contact.
        public void Fuse(IEnumerable<Detector> sensors,int radius)
        {
            var groups=new List<Touch>();
            var weights=new List<int>();
            foreach(var sensor in sensors)
            {
                var points=new List<Point2>();
                var pairs=new List<Tuple<double,int,int>>();
                foreach(var touch in sensor.Touches){
                    var p=touch.Position;
                    for(int j=0;j<groups.Count;j++){
                        double distance=p.Distance(groups[j].Position);
                        if(distance<=radius)pairs.Add(Tuple.Create(distance,points.Count,j));
                    }
                    points.Add(p);
                }
                pairs.Sort((x,y)=>x.Item1.CompareTo(y.Item1));
                var matched=new HashSet<int>();
                var taken=new HashSet<int>();
                foreach(var pair in pairs){
                    int i=pair.Item2,j=pair.Item3;
                    if(matched.Contains(i)||taken.Contains(j))continue;
                    matched.Add(i);taken.Add(j);
                    var p=points[i];var q=groups[j].Position;
                    groups[j].Samples.AddRange(sensor.Touches[i].Samples);
                    int n=++weights[j];
                    groups[j].Position=new Point2(q.X+(p.X-q.X)/n,q.Y+(p.Y-q.Y)/n);
                }
                for(int i=0;i<points.Count;i++)if(!matched.Contains(i)){
                    var group=new Touch{Position=points[i]};
                    group.Samples.AddRange(sensor.Touches[i].Samples);
                    groups.Add(group);weights.Add(1);
                }
            }
            foreach(var t in groups)t.Raw=t.Position;
            Track(groups);
        }
        void Track(List<Touch> contacts)
        {
            Point2 uv;
            // Measure at the raw centroid so position lag cannot inflate the radius.
            foreach(var t in contacts)t.Measure();
            // Associate closest pairs first. Match raw centroids so smoothing does not cause ID churn.
            var pairs=new List<Tuple<double,Touch,Touch>>();
            foreach(var t in contacts)
                foreach(var old in tracks)
                {
                    double distance=t.Raw.Distance(old.Raw);
                    if(distance<=Match)pairs.Add(Tuple.Create(distance,t,old));
                }
            pairs.Sort((x,y)=>x.Item1.CompareTo(y.Item1));
            var used=new HashSet<long>();
            foreach(var pair in pairs)
            {
                Touch t=pair.Item2,old=pair.Item3;
                if(t.Id!=0 || !used.Add(old.Id))continue;
                t.Id=old.Id;t.Seen=Counters.Add(old.Seen,1);
                t.RadiusMm+=(old.RadiusMm-t.RadiusMm)*(SizeSmooth/100.0);
                double k=t.Raw.Distance(old.Position)<=Deadband?0:1-Smooth/100.0;
                t.Position=new Point2(old.Position.X+(t.Position.X-old.Position.X)*k,
                                      old.Position.Y+(t.Position.Y-old.Position.Y)*k);
            }
            foreach(var t in contacts)if(t.Id==0){t.Id=AllocateId();t.Seen=1;}
            foreach(var old in tracks)
                if(!used.Contains(old.Id) && old.Seen>Delay && old.Missed<Hold){old.Missed++;contacts.Add(old);}
            tracks=contacts;
            Touches=new List<Touch>();
            foreach(var t in tracks)
            {
                if(t.Seen<=Delay || !Area.Project(t.Position,out uv))continue;
                t.UV=Orient(uv);
                Touches.Add(t);
            }
        }
        // Frame numbering affects presentation only. Tracking always retains its own IDs.
        public bool IncrementBlobs=true;
        public long OutputId(int index){return IncrementBlobs?Touches[index].Id:index+1;}
        int decimalPlaces=5;
        string coordinateFormat="F5";
        public int DecimalPlaces
        {
            get{return decimalPlaces;}
            set{
                if(value<0 || value>9)throw new ArgumentOutOfRangeException("value");
                if(decimalPlaces==value)return;
                decimalPlaces=value;
                coordinateFormat="F"+value.ToString(CultureInfo.InvariantCulture);
            }
        }
        // Updated from the sensor list just before sending, including on release.
        public readonly List<Placement> Lidars = new List<Placement>();

        Point2 ProjectMeters(double x, double y)
        {
            Point2 uv;
            // Sensors may be outside the box. Keep the unclipped coordinates.
            Area.Project(new Point2(x, y), out uv);
            return BoxMeters(Orient(uv));
        }

        string Geometry(double value)
        {
            return value.ToString(coordinateFormat, CultureInfo.InvariantCulture);
        }

        void AppendGeometry(StringBuilder s)
        {
            Point2 min = BoxMeters(new Point2(0, 0));
            Point2 max = BoxMeters(new Point2(1, 1));
            s.Append(",\"bounds\":{\"minX\":").Append(Geometry(min.X))
                .Append(",\"maxX\":").Append(Geometry(max.X))
                .Append(",\"minY\":").Append(Geometry(min.Y))
                .Append(",\"maxY\":").Append(Geometry(max.Y))
                .Append(",\"width\":").Append(Geometry(GridSize.X))
                .Append(",\"length\":").Append(Geometry(GridSize.Y)).Append('}');

            s.Append(",\"lidars\":[");
            for (int i = 0; i < Lidars.Count; i++)
            {
                Placement pose = Lidars[i];
                Point2 origin = ProjectMeters(pose.X, pose.Y);

                // Project a point 1 mm forward too, so axis flips and box rotation
                // affect the heading exactly as they affect the position.
                double angle = pose.Degrees * Math.PI / 180;
                Point2 forward = ProjectMeters(pose.X + Math.Sin(angle), pose.Y + Math.Cos(angle));
                double yaw = Math.Atan2(forward.X - origin.X, forward.Y - origin.Y) * 180 / Math.PI;
                yaw = Math.Round((yaw + 360) % 360, DecimalPlaces, MidpointRounding.AwayFromZero) % 360;

                // A legacy projective surface can have a singularity outside the box.
                // Avoid emitting invalid JSON if a sensor falls on it.
                if (double.IsNaN(yaw) || double.IsNaN(origin.X) || double.IsNaN(origin.Y) ||
                    double.IsInfinity(origin.X) || double.IsInfinity(origin.Y)) continue;
                if (s[s.Length - 1] != '[') s.Append(',');
                s.Append("{\"lidarnum\":").Append(i + 1)
                    .Append(",\"x\":").Append(Geometry(origin.X))
                    .Append(",\"y\":").Append(Geometry(origin.Y))
                    .Append(",\"rotation\":").Append(Geometry(yaw)).Append('}');
            }

            s.Append(']');
        }

        public string Json(long frame, bool release = false)
        {
            var s=new StringBuilder("{\"frame\":").Append(frame);
            AppendGeometry(s);
            s.Append(",\"blobs\":[");
            for(int i=0;!release && i<Touches.Count;i++)
            {
                var t=Touches[i];
                if(i>0)s.Append(',');
                var meters=BoxMeters(t.UV);
                s.Append("{\"id\":").Append(OutputId(i))
                    .Append(",\"x\":").Append(Geometry(meters.X))
                    .Append(",\"y\":").Append(Geometry(meters.Y))
                    .Append(",\"size\":").Append(Geometry(2*t.RadiusMm/1000.0))
                    .Append(",\"points\":").Append(t.PointCount).Append('}');
            }
            return s.Append("]}").ToString();
        }
    }
}
