using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Collections.Generic;
using SxL.Lidar;

class Map : Panel
{
    public readonly Detector Engine=new Detector();
    public Ray[] Scan=new Ray[0];
    public readonly List<Point2> Picks=new List<Point2>();
    public bool Picking;
    public Action<Point2> Corner;
    float zoom=1,dx,dy;
    Point drag, pointer;
    bool hovering;
    public readonly CheckBox Meters=new CheckBox{Text="Show meters",AutoSize=true,ForeColor=Color.WhiteSmoke,
        BackColor=Color.FromArgb(24,35,49),Padding=new Padding(7,3,7,3)};
    void Measure(Graphics g,PointF origin,int grid)
    {
        // Keep labels legible as the user zooms, using multiples of the visible grid.
        int step=grid;
        while(step*ScaleMm<68)step*=2;
        float stride=step*ScaleMm;
        using(var bg=new SolidBrush(Color.FromArgb(220,12,20,30)))
        using(var axis=new Pen(Color.FromArgb(90,130,162)))
        {
            g.DrawLine(axis,origin.X,0,origin.X,Height);
            g.DrawLine(axis,0,origin.Y,Width,origin.Y);
            for(float x=origin.X%stride;x<Width-125;x+=stride){
                if(x<58)continue;
                double v=Math.Round((x-origin.X)/ScaleMm/1000,1);
                g.FillRectangle(bg,x-28,3,56,21);
                g.DrawString(v.ToString("0.#")+" m",Font,Brushes.LightSteelBlue,x-23,4);
            }
            for(float y=origin.Y%stride;y<Height-32;y+=stride){
                if(y<28)continue;
                double v=Math.Round((origin.Y-y)/ScaleMm/1000,1);
                g.FillRectangle(bg,2,y-10,56,21);
                g.DrawString(v.ToString("0.#")+" m",Font,Brushes.LightSteelBlue,5,y-9);
            }
            g.DrawString("Y  /  X",Font,Brushes.Turquoise,6,4);
            for(int i=1;i<=20;i++){
                if(i*1000%step!=0 && step>1000)continue;
                float y=origin.Y-i*1000*ScaleMm;
                if(y<40 || y>Height-40 || origin.X<60 || origin.X>Width-60)continue;
                g.FillRectangle(bg,origin.X+4,y-10,52,20);
                g.DrawString(i+" m",Font,Brushes.Turquoise,origin.X+6,y-10);
            }
            if(hovering){
                Point2 p=World(pointer);
                string label=string.Format("X {0:F2} m     Y {1:F2} m     Range {2:F2} m",p.X/1000,p.Y/1000,p.Distance(new Point2())/1000);
                g.FillRectangle(bg,10,Height-60,g.MeasureString(label,Font).Width+12,24);
                g.DrawString(label,Font,Brushes.Turquoise,14,Height-58);
            }
        }
    }
    float ScaleMm { get { return zoom*Math.Min(Width/6800f,Height/5300f); } }
    PointF ScreenPoint(Point2 p)
    {
        return new PointF(Width*.5f+dx+(float)p.X*ScaleMm,Height*.87f+dy-(float)p.Y*ScaleMm);
    }
    Point2 World(Point p)
    {
        return new Point2((p.X-Width*.5f-dx)/ScaleMm,(Height*.87f+dy-p.Y)/ScaleMm);
    }
    public void ResetView(){dx=dy=0; zoom=1;Invalidate();}
    public Map()
    {
        DoubleBuffered=true;ResizeRedraw=true;BackColor=Color.FromArgb(12,20,30);
        Controls.Add(Meters);
        Meters.Location=new Point(Width-137,5);
        Meters.Anchor=AnchorStyles.Top|AnchorStyles.Right;
        Meters.CheckedChanged+=delegate{Invalidate();};
        MouseLeave+=delegate{hovering=false;Invalidate();};
        MouseDown+=(s,e)=>{Focus();drag=e.Location;if(Picking && e.Button==MouseButtons.Left)Corner(World(e.Location));};
        MouseMove+=(s,e)=>{
            pointer=e.Location;hovering=true;if(Meters.Checked)Invalidate();
            if(e.Button==MouseButtons.Right){
                dx+=e.X-drag.X;dy+=e.Y-drag.Y;drag=e.Location;Invalidate();
            }
        };
        MouseWheel+=(s,e)=>{
            var p=World(e.Location);
            zoom=Math.Max(.15f,Math.Min(20f,zoom*(e.Delta>0?1.2f:1/1.2f)));
            var q=ScreenPoint(p);dx+=e.X-q.X;dy+=e.Y-q.Y;Invalidate();
        };
        MouseDoubleClick+=(s,e)=>{if(e.Button==MouseButtons.Right)ResetView();};
    }
    protected override void OnPaint(PaintEventArgs args)
    {
        base.OnPaint(args);
        if(ScaleMm<=0)return;
        Graphics g=args.Graphics;
        var origin=ScreenPoint(new Point2());
        int grid=ScaleMm<.04?2000:ScaleMm<.08?1000:ScaleMm<.35?500:100;
        float spacing=grid*ScaleMm;
        using(var line=new Pen(Color.FromArgb(29,43,58)))
        using(var edge=new Pen(Color.FromArgb(61,195,178),1.5f))
        using(var fill=new SolidBrush(Color.FromArgb(18,51,232,195)))
        using(var muted=new SolidBrush(Color.FromArgb(103,128,152)))
        {
            for(float x=origin.X%spacing;x<Width;x+=spacing)g.DrawLine(line,x,0,x,Height);
            for(float y=origin.Y%spacing;y<Height;y+=spacing)g.DrawLine(line,0,y,Width,y);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            line.Color=Color.FromArgb(42,65,86);
            for(int i=1;i<=(Meters.Checked?20:6);i++){
                float r=i*1000*ScaleMm;
                g.DrawArc(line,origin.X-r,origin.Y-r,r*2,r*2,135,270);
            }
            var poly=Array.ConvertAll(Engine.Area.Corners,ScreenPoint);
            g.FillPolygon(fill,poly);g.DrawPolygon(edge,poly);
            for(int i=0;i<4;i++){
                var p=poly[i];
                g.FillEllipse(Brushes.Turquoise,p.X-3,p.Y-3,6,6);
                g.DrawString(new[]{"TL","TR","BR","BL"}[i],Font,Brushes.Turquoise,p.X+6,p.Y-10);
            }
            for(int i=0;i<Scan.Length;i++){
                if(Scan[i].Mm<=0)continue;
                var p=ScreenPoint(Scan[i].Position);
                bool active=Engine.Active[i];
                float r=active?3:1.6f;
                g.FillEllipse(active?Brushes.Aquamarine:muted,p.X-r,p.Y-r,2*r,2*r);
            }
            foreach(var t in Engine.Touches){
                var p=ScreenPoint(t.Position);
                g.DrawEllipse(Pens.Gold,p.X-13,p.Y-13,26,26);
                g.DrawString("#"+t.Id,Font,Brushes.Gold,p.X+15,p.Y-10);
            }
            for(int i=0;i<Picks.Count;i++){
                var p=ScreenPoint(Picks[i]);
                g.FillEllipse(Brushes.Orange,p.X-5,p.Y-5,10,10);
                g.DrawString((i+1).ToString(),Font,Brushes.Orange,p.X+8,p.Y);
            }
            g.FillPolygon(Brushes.White,new[]{new PointF(origin.X,origin.Y-9),new PointF(origin.X-7,origin.Y+6),new PointF(origin.X+7,origin.Y+6)});
            g.DrawString("F1",Font,Brushes.White,origin.X-9,origin.Y+9);
            if(Meters.Checked)Measure(g,origin,grid);
            string units=Meters.Checked?(grid/1000.0).ToString("0.#")+" m":grid+" mm";
            g.DrawString("Grid  "+units+"      /      Wheel to zoom      /      Right-drag to pan",Font,Brushes.LightSteelBlue,14,Height-30);
        }
    }

    public static Ray[] Demo(double time)
    {
        var scan=new Ray[1440];
        for(int i=0;i<scan.Length;i++)
        {
            double a=(270.0*i/scan.Length-135)*Math.PI/180;
            double x=Math.Sin(a),y=Math.Cos(a);
            double dist=Math.Min(2900/Math.Abs(x), y>0?4100/y:1700);
            for(int k=0;k<2;k++){
                double cx=(k==0?-1:1)*(1100+700*Math.Sin(time+k));
                double cy=2000+1050*Math.Cos(.7*time+k*2);
                double across=cx*y-cy*x,along=cx*x+cy*y;
                if(along>0 && Math.Abs(across)<55)
                    dist=Math.Min(dist,along-Math.Sqrt(55*55-across*across));
            }
            scan[i]=new Ray(a,(int)dist,dist<2800?190:65);
        }
        return scan;
    }
}
