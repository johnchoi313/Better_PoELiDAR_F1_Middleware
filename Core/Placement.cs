using System;

namespace SxL.Lidar
{
    public struct Placement
    {
        public double X,Y,Degrees;
        public Placement(double x,double y,double degrees){X=x;Y=y;Degrees=degrees;}
        public Ray[] Transform(Ray[] local)
        {
            if(X==0 && Y==0 && Degrees==0)return local;
            double a=Degrees*Math.PI/180,c=Math.Cos(a),s=Math.Sin(a);
            var world=(Ray[])local.Clone();
            for(int i=0;i<world.Length;i++){
                Point2 p=local[i].Position;
                world[i].Position=new Point2(X+c*p.X+s*p.Y,Y-s*p.X+c*p.Y);
            }
            return world;
        }
    }
}
