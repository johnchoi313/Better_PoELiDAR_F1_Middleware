using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Collections.Generic;
using SxL.Lidar;

partial class Map : Panel
{
    public readonly Detector Engine=new Detector();
    public readonly List<Sensor> Sensors=new List<Sensor>{new Sensor("192.168.10.160",new Placement())};
    public int Selected;
    public Action<int> SelectSensor;
    public bool ShowBackground=true;
    public bool Locked {get;set;}
    public Ray[] Scan { get{return Sensors[Selected].Scan;} }
    public static Placement DefaultPose(int i){
        return new Placement((i/2)*650,i%2==0?0:4100,i%2==0?0:180);
    }
    PointF Marker(int i){
        Placement t=Sensors[i].Pose;
        return ScreenPoint(new Point2(t.X,t.Y));
    }
    PointF HeadingHandle(int i){
        var p=Marker(i);
        double a=Sensors[i].Pose.Degrees*Math.PI/180;
        return new PointF(p.X+48*(float)Math.Sin(a),p.Y-48*(float)Math.Cos(a));
    }
    static bool Hit(Point p,PointF q){
        return (p.X-q.X)*(p.X-q.X)+(p.Y-q.Y)*(p.Y-q.Y)<169;
    }
    bool rotating,moving;
    void BeginDrag(MouseEventArgs e){
        Focus();drag=e.Location;
        if(e.Button!=MouseButtons.Left)return;
        if(Picking){BeginBox(e.Location);return;}
        if(!Locked && Hit(e.Location,HeadingHandle(Selected))){rotating=true;return;}
        for(int i=Sensors.Count-1;i>=0;i--){
            if(!Hit(e.Location,Marker(i)))continue;
            SelectSensor(i);moving=!Locked;return;
        }
    }
    void DragPose(Point p){
        var s=Sensors[Selected];
        if(rotating){
            var center=Marker(Selected);
            s.Pose.Degrees=Math.Atan2(p.X-center.X,center.Y-p.Y)*180/Math.PI;
        }else{
            s.Pose.X+=(p.X-drag.X)/ScaleMm;
            s.Pose.Y-=(p.Y-drag.Y)/ScaleMm;
        }
        s.Row.SyncPose();
        drag=p;Invalidate();
    }
    float zoom=1,dx,dy;
    Point drag, pointer;
    bool hovering;
    public readonly CheckBox Meters=new CheckBox{Text="Show meters",AccessibleName="Show sensor meters"};
    float ScaleMm { get { return zoom*Math.Min(Width/6800f,Height/5300f); } }
    internal PointF ScreenPoint(Point2 p)
    {
        return new PointF(Width*.5f+dx+(float)p.X*ScaleMm,Height*.87f+dy-(float)p.Y*ScaleMm);
    }
    Point2 World(Point p)
    {
        return new Point2((p.X-Width*.5f-dx)/ScaleMm,(Height*.87f+dy-p.Y)/ScaleMm);
    }
    public void ResetView(){dx=dy=0; zoom=1;Invalidate();}
    public void FitBox()
    {
        if(boxing || moving || rotating || Width<=140 || Height<=170)return;
        var corners=Engine.Area.Corners;
        double left=corners[0].X,right=left,bottom=corners[0].Y,top=bottom;
        foreach(var p in corners){
            left=Math.Min(left,p.X);right=Math.Max(right,p.X);
            bottom=Math.Min(bottom,p.Y);top=Math.Max(top,p.Y);
        }
        // Keep equal scale on both axes and leave space for labels and readouts.
        double scale=Math.Min((Width-140)/(right-left),(Height-170)/(top-bottom));
        zoom=(float)(scale/Math.Min(Width/6800f,Height/5300f));
        dx=-(float)((left+right)*.5)*ScaleMm;
        dy=Height*.5f-Height*.87f+(float)((bottom+top)*.5)*ScaleMm;
        Invalidate();
    }
    public Map()
    {
        SetStyle(ControlStyles.Selectable,true);
        DoubleBuffered=true;ResizeRedraw=true;BackColor=Color.FromArgb(12,20,30);
        Meters.CheckedChanged+=delegate{Invalidate();};
        MouseLeave+=delegate{hovering=false;Invalidate();};
        MouseDown+=(s,e)=>BeginDrag(e);
        MouseCaptureChanged+=delegate{moving=rotating=boxing=false;Invalidate();};
        MouseUp+=(s,e)=>{if(boxing && e.Button==MouseButtons.Left)EndBox(e.Location);moving=rotating=false;};
        MouseMove+=(s,e)=>{
            pointer=e.Location;hovering=true;if(Meters.Checked || boxing || GridVisible)Invalidate();
            if(e.Button==MouseButtons.Left && (moving||rotating))DragPose(e.Location);
            if(!boxing && e.Button==MouseButtons.Right){
                dx+=e.X-drag.X;dy+=e.Y-drag.Y;drag=e.Location;Invalidate();
            }
        };
        MouseWheel+=(s,e)=>{
            if(boxing)return;
            var p=World(e.Location);
            zoom=Math.Max(Math.Min(zoom,.15f),Math.Min(Math.Max(zoom,20f),zoom*(e.Delta>0?1.2f:1/1.2f)));
            var q=ScreenPoint(p);dx+=e.X-q.X;dy+=e.Y-q.Y;Invalidate();
        };
        MouseDoubleClick+=(s,e)=>{if(e.Button==MouseButtons.Right)ResetView();};
    }
    protected override void OnPaint(PaintEventArgs args)
    {
        base.OnPaint(args);
        if(ScaleMm<=0)return;
        Graphics g=args.Graphics;
        using(var line=new Pen(Color.FromArgb(29,43,58)))
        using(var edge=new Pen(Color.FromArgb(61,195,178),1.5f))
        using(var fill=new SolidBrush(Color.FromArgb(18,51,232,195)))
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var reserved=DrawCoverage(g);
            var poly=Array.ConvertAll(Engine.Area.Corners,ScreenPoint);
            g.FillPolygon(fill,poly);
            if(GridVisible)DrawGrid(g,poly,false);
            g.DrawPolygon(edge,poly);
            for(int i=0;i<4;i++){
                var p=poly[i];
                g.FillEllipse(Brushes.Turquoise,p.X-3,p.Y-3,6,6);
            }
            for(int k=0;k<Sensors.Count;k++){
                var s=Sensors[k];
                using(var tint=new SolidBrush(s.Tint))
                for(int i=0;i<s.Scan.Length;i++){
                    if(s.Scan[i].Mm<=0)continue;
                    var p=ScreenPoint(s.Scan[i].Position);
                    bool background=s.Filter.IsBackground(i,s.Scan[i]);
                    if(background && !ShowBackground)continue;
                    bool active=s.Filter.Active[i] && !background;
                    float r=active?3:1.6f;
                    g.FillEllipse(background?Brushes.Gray:tint,p.X-r,p.Y-r,2*r,2*r);
                }
            }
            DrawContacts(g);
            for(int i=0;i<Sensors.Count;i++){
                PointF p=Marker(i),h=HeadingHandle(i);
                var tint=Sensors[i].Tint;
                line.Color=tint;line.Width=2;
                g.DrawLine(line,p,h);
                using(var color=new SolidBrush(tint))g.FillEllipse(color,p.X-10,p.Y-10,20,20);
                if(i==Selected)g.DrawEllipse(Pens.White,p.X-12,p.Y-12,24,24);
                g.DrawString((i+1).ToString(),Font,tint.GetBrightness()>.46?Brushes.Black:Brushes.White,p.X-6,p.Y-9);
                if(i==Selected && !Locked){
                    g.FillEllipse(Brushes.Orange,h.X-7,h.Y-7,14,14);
                    g.DrawString("Rotate",Font,Brushes.Orange,h.X+10,h.Y-10);
                }
            }
            DrawSensorLabels(g,reserved);
            DrawGrid(g,poly,true);
            DrawReadout(g);
        }
    }

    internal string SensorCaption(Sensor sensor)
    {
        var pose=sensor.Pose;
        // Project also returns coordinates beyond the box for sensors mounted outside it.
        Point2 uv;
        Engine.Area.Project(new Point2(pose.X,pose.Y),out uv);
        var meters=GridPosition(uv);
        return string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "({0:0.000}, {1:0.000}) m\n{2:0.0}°   /   {3:0.###} m max",
            meters.X,meters.Y,
            Math.Round(pose.Degrees,1),sensor.Limits.Far/1000.0);
    }

    void DrawSensorLabels(Graphics g,List<RectangleF> reserved)
    {
        var font=SystemFonts.MessageBoxFont;
        foreach(var touch in Engine.Touches){
            var point=ScreenPoint(touch.Position);
            reserved.Add(new RectangleF(point.X-48,point.Y-31,96,43));
        }
        using(var bg=new SolidBrush(Color.FromArgb(222,10,19,29)))
        for(int i=0;i<Sensors.Count;i++){
            var p=Marker(i);
            if(!ClientRectangle.Contains(Point.Round(p)))continue;
            string text=SensorCaption(Sensors[i]);
            var size=g.MeasureString(text,font);
            float w=size.Width+8,h=size.Height+4;
            var best=RectangleF.Empty;
            float bestCost=float.MaxValue;
            // Prefer the side of the marker with enough space for both lines.
            for(int side=0;side<4;side++){
                float x=side==0?p.X+16:side==1?p.X-w-16:p.X-w/2;
                float y=side==2?p.Y-h-16:side==3?p.Y+16:p.Y-h/2;
                var rect=new RectangleF(Math.Max(0,Math.Min(Width-w,x)),Math.Max(0,Math.Min(Height-h,y)),w,h);
                float cost=Math.Abs(rect.X-x)+Math.Abs(rect.Y-y);
                foreach(var other in reserved){
                    var overlap=RectangleF.Intersect(rect,other);
                    cost+=overlap.Width*overlap.Height;
                }
                if(cost<bestCost){bestCost=cost;best=rect;}
                if(cost==0)break;
            }
            reserved.Add(best);
            g.FillRectangle(bg,best);
            using(var ink=new SolidBrush(Sensors[i].Tint))
                g.DrawString(text,font,ink,best.X+4,best.Y+2);
        }
    }

    void DrawContacts(Graphics g)
    {
        foreach(var touch in Engine.Touches){
            var p=ScreenPoint(touch.Position);
            float r=Math.Max(6f,(float)touch.RadiusMm*ScaleMm+4f);
            g.DrawEllipse(Pens.Gold,p.X-r,p.Y-r,2*r,2*r);
        }
        using(var backing=new SolidBrush(Color.FromArgb(200,10,19,29)))
        using(var centered=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
        for(int index=0;index<Engine.Touches.Count;index++){
            var touch=Engine.Touches[index];
            var p=ScreenPoint(touch.Position);
            var m=Engine.BoxMeters(touch.UV);
            string text=string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "({0:0.00}, {1:0.00})",m.X,m.Y);
            var size=g.MeasureString(text,Font);
            var label=new RectangleF(p.X-size.Width/2-2,p.Y-size.Height/2-1,size.Width+4,size.Height+2);
            string id="#"+Engine.OutputId(index);
            var tag=g.MeasureString(id,Font);
            var badge=new RectangleF(p.X-tag.Width/2-2,label.Top-tag.Height,tag.Width+4,tag.Height);
            g.FillRectangle(backing,badge);
            g.DrawString(id,Font,Brushes.Gold,badge,centered);
            g.FillRectangle(backing,label);
            g.DrawString(text,Font,Brushes.Gold,label,centered);
        }
    }

    // One asymmetric room shared by all simulated scanners. Each half-plane
    // is a wall, with two oblique sections to disambiguate opposite views.
    static readonly double[,] walls={
        {1,0,3350},{-1,0,3000},{0,1,4850},{0,-1,850},
        {1,.42,4380},{-.65,-1,1780},{-.9,1,6120}
    };
    public static Ray[] Demo(double time,Placement pose=default(Placement))
    {
        var scan=new Ray[1440];
        for(int i=0;i<scan.Length;i++)
        {
            double a=(270.0*i/scan.Length-135)*Math.PI/180;
            double bearing=a+pose.Degrees*Math.PI/180;
            double x=Math.Sin(bearing),y=Math.Cos(bearing);
            double dist=10000;
            for(int w=0;w<walls.GetLength(0);w++){
                double nx=walls[w,0],ny=walls[w,1];
                double projection=x*nx+y*ny;
                if(projection>0)dist=Math.Min(dist,(walls[w,2]-pose.X*nx-pose.Y*ny)/projection);
            }
            if(dist<=0)dist=0;
            for(int k=0;k<2;k++){
                double cx=(k==0?-1:1)*(1100+700*Math.Sin(time+k));
                double cy=2000+1050*Math.Cos(.7*time+k*2);
                cx-=pose.X;cy-=pose.Y;
                double across=cx*y-cy*x,along=cx*x+cy*y;
                if(along>0 && Math.Abs(across)<55)
                    dist=Math.Min(dist,along-Math.Sqrt(55*55-across*across));
            }
            scan[i]=new Ray(a,(int)dist,dist<2800?190:65);
        }
        return scan;
    }
}
