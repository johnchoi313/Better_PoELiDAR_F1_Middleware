using System.Drawing;
using System.Windows.Forms;

sealed class SidebarTab : Button
{
    readonly Sidebar bar;
    readonly bool left;
    bool hover;
    public SidebarTab(Sidebar panel)
    {
        bar=panel;
        Dock=panel.Dock;
        left=Dock==DockStyle.Left;
        Width=26;
        Cursor=Cursors.Hand;
        FlatStyle=FlatStyle.Flat;
        ResizeRedraw=true;
        Text=left?"SENSORS   /   UDP":"BACKGROUND   /   SURFACE   /   FILTERS   /   TRACKING";
        AccessibleName="Toggle "+Text;
        MouseEnter+=delegate{hover=true;Invalidate();};
        MouseLeave+=delegate{hover=false;Invalidate();};
        Click+=delegate{bar.Visible=!bar.Visible;Invalidate();};
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.Clear(hover?Color.FromArgb(43,65,84):Color.FromArgb(29,46,61));
        var state=g.Save();
        g.TranslateTransform(Width/2f,Height/2f);
        g.RotateTransform(left?-90:90);
        using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,
            FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter}){
            g.DrawString(Text,SystemFonts.MessageBoxFont,Brushes.Turquoise,
                new RectangleF(-Height/2f+28,-Width/2f,Height-56,Width),format);
        }
        g.Restore(state);
        int x=Width/2,dir=bar.Visible==left?-1:1;
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using(var pen=new Pen(Color.Turquoise,1.6f))
            foreach(int y in new[]{16,Height-16})
                g.DrawLines(pen,new[]{new Point(x-dir*2,y-5),new Point(x+dir*2,y),new Point(x-dir*2,y+5)});
        if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle);
    }
}
