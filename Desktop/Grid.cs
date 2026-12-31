using System;
using System.Drawing;
using System.Windows.Forms;
using SxL.Lidar;

partial class Map
{
    public bool Picking,GridVisible=true;
    public bool CenteredX { get{return Engine.CenteredX;} set{Engine.CenteredX=value;} }
    public bool CenteredY { get{return Engine.CenteredY;} set{Engine.CenteredY=value;} }
    public Point2 GridSize { get{return Engine.GridSize;} }
    public Action BoxFinished;
    bool boxing;
    Point anchor;
    void BeginBox(Point start)
    {
        boxing=true;anchor=pointer=start;
    }
    Rectangle Box(Point end)
    {
        return Rectangle.FromLTRB(Math.Min(anchor.X,end.X),Math.Min(anchor.Y,end.Y),
                                  Math.Max(anchor.X,end.X),Math.Max(anchor.Y,end.Y));
    }
    public void CancelBox()
    {
        boxing=Picking=false;Cursor=Cursors.Default;Invalidate();
        if(BoxFinished!=null)BoxFinished();
    }
    void EndBox(Point end)
    {
        var rect=Box(end);
        boxing=false;
        if(rect.Width>=8 && rect.Height>=8){
            Engine.Area=new Surface(World(rect.Location),World(new Point(rect.Right,rect.Top)),
                World(new Point(rect.Right,rect.Bottom)),World(new Point(rect.Left,rect.Bottom)));
            CancelBox();
        }
        Invalidate();
    }
    public Point2 GridPosition(Point2 uv)
    {
        return Engine.BoxMeters(Engine.Orient(uv));
    }
    static double TickStep(double target)
    {
        double unit=Math.Pow(10,Math.Floor(Math.Log10(target)));
        return unit*(target<=unit?1:target<=2*unit?2:target<=5*unit?5:10);
    }
    void DrawGrid(Graphics g,PointF[] corners,bool highlightsOnly)
    {
        using(var backing=new SolidBrush(Color.FromArgb(225,11,19,29)))
        using(var bold=highlightsOnly?new Font(Font,FontStyle.Bold):null)
        using(var thin=new Pen(Color.FromArgb(47,80,95)))
        using(var xAxis=new Pen(Color.FromArgb(145,Color.Gold),1.5f))
        using(var yAxis=new Pen(Color.FromArgb(165,Color.DarkOrange),1.5f)){
            for(int dimension=0;dimension<2;dimension++){
                bool x=dimension==0;
                double span=x?GridSize.X:GridSize.Y;
                bool centered=x?CenteredX:CenteredY;
                double min=centered?-span/2:0,max=min+span;
                var start=corners[0];var end=corners[x?1:3];
                double pixels=Math.Sqrt(Math.Pow(end.X-start.X,2)+Math.Pow(end.Y-start.Y,2));
                if(pixels<1 || !(span>0))continue;
                double step=TickStep(26*span/pixels);
                int first=(int)Math.Floor(min/step)+1,last=(int)Math.Ceiling(max/step)-1;
                int stride=Math.Max(1,(int)Math.Ceiling((x?65:28)*span/(pixels*step)));
                for(int i=first-1;i<=last+1;i++){
                    bool low=i<first,high=i>last;
                    bool highlight=low || high || i==0;
                    if(highlightsOnly && !highlight)continue;
                    double value=low?min:high?max:i*step;
                    double t=(value-min)/span;
                    if(x?Engine.FlipX:Engine.FlipY){
                        t=1-t;
                        low=i>last;high=i<first;
                    }
                    var a=ScreenPoint(Engine.Area.Unproject(x?new Point2(t,0):new Point2(0,t)));
                    var b=ScreenPoint(Engine.Area.Unproject(x?new Point2(t,1):new Point2(1,t)));
                    // A zero X tick marks the vertical Y axis, and vice versa.
                    if(!highlightsOnly && !low && !high)g.DrawLine(i==0?(x?yAxis:xAxis):thin,a,b);
                    if(highlight || (i%stride==0 && Math.Min(t,1-t)*pixels>(x?64:28))){
                        string text=value.ToString("0.###");
                        if(highlight!=highlightsOnly)continue;
                        var labelFont=highlight?bold:Font;
                        var ink=x?(highlight?Brushes.Gold:Brushes.LightSteelBlue)
                                 :(highlight?Brushes.DarkOrange:Brushes.PeachPuff);
                        var size=g.MeasureString(text,labelFont);
                        if((x && pixels<2*size.Width+12) || (!x && pixels<68))continue;
                        PointF p,q;
                        if(x){
                            float offset=low?0:high?-size.Width:-size.Width/2;
                            p=new PointF(a.X+offset,a.Y-size.Height-5);
                            q=new PointF(b.X+offset,b.Y+5);
                        }else{
                            p=new PointF(a.X-size.Width-6,a.Y-size.Height/2);
                            q=new PointF(b.X+6,b.Y-size.Height/2);
                        }
                        if(highlight){
                            g.FillRectangle(backing,new RectangleF(p,size));
                            g.FillRectangle(backing,new RectangleF(q,size));
                        }
                        g.DrawString(text,labelFont,ink,p);
                        g.DrawString(text,labelFont,ink,q);
                    }
                }
            }
        }
    }
    void DrawReadout(Graphics g)
    {
        if(boxing){
            var rect=Box(pointer);
            using(var fill=new SolidBrush(Color.FromArgb(40,90,210,245)))g.FillRectangle(fill,rect);
            g.DrawRectangle(Pens.White,rect);
        }
        string hint=Picking?"Drag to draw box    /    Esc cancels":"Wheel zoom    /    Right-drag pan    /    F fit box";
        if(boxing){
            var rect=Box(pointer);
            hint=string.Format("Box    {0:0.###} m × {1:0.###} m",rect.Width/(ScaleMm*1000),rect.Height/(ScaleMm*1000));
        }else if(hovering){
            var world=World(pointer);
            Point2 uv;
            if(GridVisible && Engine.Area.Project(world,out uv)){
                var p=GridPosition(uv);
                hint=string.Format("Grid    X {0:0.###} m     Y {1:0.###} m",p.X,p.Y);
            }
            if(Meters.Checked){
                var pose=Sensors[Selected].Pose;
                string meter=string.Format("X {0:F2} m     Y {1:F2} m     Range {2:F2} m",world.X/1000,world.Y/1000,world.Distance(new Point2(pose.X,pose.Y))/1000);
                g.DrawString(meter,Font,Brushes.Turquoise,14,Height-56);
            }
        }
        g.DrawString(hint,Font,Brushes.LightSteelBlue,14,Height-30);
    }
}
