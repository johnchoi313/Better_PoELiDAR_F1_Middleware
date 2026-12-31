using System.Drawing;
using System.Windows.Forms;
using System.Linq;

// Draw both rows in one buffered pass. Keep each field at a stable position
// when a counter gains a digit or the processing time changes.
sealed class ScanHeader : Control
{
    string[] fields;
    long nextUpdate;

    public ScanHeader()
    {
        Dock=DockStyle.Top;
        Height=86;
        TabStop=false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque |
            ControlStyles.ResizeRedraw, true);
    }

    public bool Due(long now){return now>=nextUpdate;}
    public void Publish(long now, params string[] values)
    {
        if(!Due(now))return;
        nextUpdate=now+250;
        if(fields!=null && fields.SequenceEqual(values))return;
        fields=values;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if(fields==null)return;
        int[] starts={0,18,37,58,80, 0,15,29,49,70,82};
        int width=System.Math.Max(1,System.Math.Min(Width-18,740));
        for(int i=0;i<fields.Length;i++){
            int x=12+width*starts[i]/100;
            int right=i==4 || i==10?width+12:12+width*starts[i+1]/100;
            var rect=new Rectangle(x,i<5?5:40,right-x,36);
            TextRenderer.DrawText(e.Graphics,fields[i],Font,rect,i<5?ForeColor:Color.LightSteelBlue,
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
        }
    }
}
