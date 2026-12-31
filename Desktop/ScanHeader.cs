using System.Drawing;
using System.Windows.Forms;
using System.Linq;

// Draw the header in one buffered pass. Keep each field at a stable position
// when a counter gains a digit or the processing time changes.
sealed class ScanHeader : Control
{
    string[] fields;
    long nextUpdate;

    public ScanHeader()
    {
        Dock=DockStyle.Top;
        Height=44;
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
        var font=Width<1080?SystemFonts.MessageBoxFont:Font;
        int gap=System.Math.Max(6,System.Math.Min(32,(Width-850)/12));
        int left=14,right=Width-14;
        const TextFormatFlags flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|
            TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis;
        for(int i=0;i<fields.Length;i++){
            bool diagnostic=i>=5;
            int index=diagnostic?fields.Length-1-(i-5):i;
            int width=slots[index];
            var rect=new Rectangle(diagnostic?right-width:left,0,width,Height);
            TextRenderer.DrawText(e.Graphics,fields[index],font,rect,diagnostic?Color.LightSteelBlue:ForeColor,
                diagnostic?flags|TextFormatFlags.Right:flags);
            if(diagnostic)right-=width+gap;
            else left+=width+gap;
        }
    }
    static readonly int[] slots={62,76,74,84,82,64,60,94,108,52,68};
}
