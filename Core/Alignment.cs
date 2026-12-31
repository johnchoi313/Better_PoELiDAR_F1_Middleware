using System;
using System.Collections.Generic;
using System.Linq;

namespace SxL.Lidar
{
    // Match raw, unfiltered returns in millimeters. All rotations are clockwise.
    public static class Alignment
    {
        sealed class Fit
        {
            public Placement Pose;
            public double Score;
            public int Hits;
            public double Spread;
        }

        static Point2[] Sample(Ray[] scan,int limit)
        {
            var points=new List<Point2>();
            var cells=new HashSet<long>();
            foreach(var ray in scan){
                if(ray.Mm<80 || ray.Mm>20000)continue;
                var p=ray.Position;
                if(cells.Add(Key(p.X,p.Y,45)))points.Add(p);
            }
            if(points.Count<=limit)return points.ToArray();
            return Enumerable.Range(0,limit).Select(i=>points[i*points.Count/limit]).ToArray();
        }
        static long Key(double x,double y,double cell)
        {
            return ((long)Math.Round(x/cell)<<32) | (uint)(int)Math.Round(y/cell);
        }
        static double Angle(double a){return Math.IEEERemainder(a,360);}

        // Vote for translations at every heading. This can recover from a large
        // initial positioning error before local nearest-neighbor refinement.
        static IEnumerable<Placement> Seeds(Point2[] target,Point2[] source)
        {
            var votes=new Dictionary<long,int>();
            for(int degrees=-180;degrees<180;degrees+=2){
                double a=degrees*Math.PI/180,c=Math.Cos(a),s=Math.Sin(a);
                votes.Clear();
                foreach(var p in source){
                    double x=c*p.X+s*p.Y,y=c*p.Y-s*p.X;
                    foreach(var q in target){
                        long key=Key(q.X-x,q.Y-y,150);
                        int count;votes.TryGetValue(key,out count);votes[key]=count+1;
                    }
                }
                foreach(var pair in votes.Where(v=>v.Value>=4).OrderByDescending(v=>v.Value).Take(4))
                    yield return new Placement((pair.Key>>32)*150,unchecked((int)pair.Key)*150,degrees);
            }
        }

        // Weighted 2-D rigid least squares. Downweight distant pairs, then
        // tighten the residual threshold on successive iterations.
        static Fit Match(Point2[] target,Point2[] source,Placement pose,double radius,bool refine)
        {
            double a=pose.Degrees*Math.PI/180,c=Math.Cos(a),s=Math.Sin(a);
            double weight=0,x=0,y=0,u=0,v=0,dot=0,cross=0,xx=0,yy=0,xy=0;
            int hits=0;
            foreach(var p in source){
                double px=c*p.X+s*p.Y+pose.X,py=c*p.Y-s*p.X+pose.Y;
                double best=radius*radius;
                Point2 q=new Point2();
                foreach(var t in target){
                    double dx=px-t.X,dy=py-t.Y,d=dx*dx+dy*dy;
                    if(d<best){best=d;q=t;}
                }
                if(best>=radius*radius)continue;
                double w=1-best/(radius*radius);
                hits++;weight+=w;
                x+=w*p.X;y+=w*p.Y;u+=w*q.X;v+=w*q.Y;
                dot+=w*(p.X*q.X+p.Y*q.Y);cross+=w*(p.Y*q.X-p.X*q.Y);
                xx+=w*p.X*p.X;yy+=w*p.Y*p.Y;xy+=w*p.X*p.Y;
            }
            var fit=new Fit{Pose=pose,Score=weight,Hits=hits};
            if(hits<3 || weight<1)return fit;
            x/=weight;y/=weight;u/=weight;v/=weight;
            xx=xx/weight-x*x;yy=yy/weight-y*y;xy=xy/weight-x*y;
            fit.Spread=(xx+yy-Math.Sqrt((xx-yy)*(xx-yy)+4*xy*xy))/2;
            if(refine){
                a=Math.Atan2(cross-weight*(y*u-x*v),dot-weight*(x*u+y*v));
                c=Math.Cos(a);s=Math.Sin(a);
                fit.Pose=new Placement(u-c*x-s*y,v+s*x-c*y,a*180/Math.PI);
            }
            return fit;
        }

        static bool Near(Placement a,Placement b,double distance,double degrees)
        {
            double dx=a.X-b.X,dy=a.Y-b.Y;
            return dx*dx+dy*dy<distance*distance && Math.Abs(Angle(a.Degrees-b.Degrees))<degrees;
        }

        public static Placement? Solve(Ray[] reference,Ray[] local,Placement initial,Placement? referencePose=null)
        {
            var target=Sample(reference,360);var source=Sample(local,240);
            if(Math.Min(target.Length,source.Length)<12)return null;
            var coarse=Sample(local,80);
            var seeds=Seeds(Sample(reference,100),coarse)
                .Select(p=>Match(target,coarse,p,210,false))
                .OrderByDescending(f=>f.Score);
            var poses=new List<Placement>{initial};
            foreach(var seed in seeds){
                if(!poses.Any(p=>Near(p,seed.Pose,180,4)))poses.Add(seed.Pose);
                if(poses.Count>=20)break;
            }
            var results=new List<Fit>();
            foreach(var seed in poses){
                var pose=seed;
                for(int i=0;i<22;i++){
                    var next=Match(target,source,pose,i<6?220:i<13?130:85,true);
                    if(next.Hits<8)break;
                    if(i>=13 && Near(pose,next.Pose,.1,.001))break;
                    pose=next.Pose;
                }
                var fit=Match(target,source,pose,80,false);
                if(fit.Spread>=100*100 && fit.Score>=Math.Max(10,source.Length*.25))results.Add(fit);
            }
            if(results.Count==0)return null;
            var best=results.OrderByDescending(f=>f.Score).First();
            if(results.Any(f=>f.Score>=best.Score*.95 && !Near(f.Pose,best.Pose,200,5)))return null;
            // Two physically separate scanners cannot occupy the same position.
            if(referencePose.HasValue && Near(best.Pose,referencePose.Value,80,181))return null;
            return best.Pose;
        }
    }
}
