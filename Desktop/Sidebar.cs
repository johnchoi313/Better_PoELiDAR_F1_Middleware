using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

class StudioNumber : NumericUpDown
{
    // NumericUpDown.Value normally commits partial edits. Scans and autosave
    // must read the last committed number without moving the text caret.
    public int ReadSetting()
    {
        bool editing=UserEdit;
        try{
            UserEdit=false;
            return decimal.ToInt32(decimal.Round(Value*(DecimalPlaces==3?1000m:1m)));
        }finally{UserEdit=editing;}
    }
    protected override void OnTextBoxKeyPress(object source,KeyPressEventArgs e)
    {
        if(DecimalPlaces>0 && e.KeyChar=='.')
            e.KeyChar=System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator[0];
        base.OnTextBoxKeyPress(source,e);
    }
}

sealed class StudioButton : Button
{
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Enabled){
            base.OnPaint(e);
            return;
        }
        // WinForms overrides ForeColor on disabled flat buttons.
        e.Graphics.Clear(Color.FromArgb(13,20,29));
        TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    }
}

sealed class SectionHeader : CheckBox
{
    public SectionHeader(string name)
    {
        Text=name;
        Checked=true;
        Appearance=Appearance.Button;
        FlatStyle=FlatStyle.Flat;
        FlatAppearance.BorderSize=0;
        FlatAppearance.CheckedBackColor=BackColor=Color.FromArgb(30,45,61);
        FlatAppearance.MouseOverBackColor=Color.FromArgb(43,65,84);
        ForeColor=Color.FromArgb(81,225,199);
        TextAlign=ContentAlignment.MiddleLeft;
        Padding=new Padding(6,0,0,0);
        Cursor=Cursors.Hand;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int x=Width-(Width<100?10:17),y=Height/2;
        var points=Checked
            ?new[]{new Point(x-5,y-2),new Point(x,y+3),new Point(x+5,y-2)}
            :new[]{new Point(x-2,y-5),new Point(x+3,y),new Point(x-2,y+5)};
        e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using(var pen=new Pen(ForeColor,1.7f))e.Graphics.DrawLines(pen,points);
    }
}

// A vertical scrollbar takes space only once the fifth row is present.
sealed class RowList : Panel
{
    public RowList(){AutoScroll=true;}
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        foreach(Control row in Controls)
            if(row.Width!=ClientSize.Width)row.Width=ClientSize.Width;
        if(HorizontalScroll.Visible)base.OnLayout(e);
    }
}

sealed class Sidebar : Panel
{
    // Keep logical coordinates separate from the panel's scrolled coordinates.
    sealed class Group
    {
        public SectionHeader Header;
        public int Top;
        public readonly Dictionary<Control,int> Rows=new Dictionary<Control,int>();
    }
    readonly List<Group> groups=new List<Group>();

    // Store the design bounds once so repeated collapses never accumulate rounding errors.
    const int MarginX=10;
    readonly Dictionary<Control,Rectangle> columns=new Dictionary<Control,Rectangle>();
    int fittedWidth;
    public void FinishColumns()
    {
        foreach(Control c in Controls)columns.Add(c,c.Bounds);
        FitColumns();
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        FitColumns();
        if(HorizontalScroll.Visible)base.OnLayout(e);
    }
    void FitColumns()
    {
        int width=ClientSize.Width-2*MarginX;
        if(columns==null || columns.Count==0 || width<=0 || fittedWidth==width)return;
        fittedWidth=width;
        SuspendLayout();
        foreach(var item in columns){
            var b=item.Value;
            int left=(b.Left-18)*width/244;
            int right=(b.Right-18)*width/244;
            item.Key.SetBounds(MarginX+left,item.Key.Top,right-left,item.Key.Height);
        }
        ResumeLayout(true);
    }
    public void AddSection(string name,int top)
    {
        var header=new SectionHeader(name);
        header.SetBounds(18,top,244,29);
        groups.Add(new Group{Header=header,Top=top});
        Controls.Add(header);
        header.CheckedChanged+=delegate{Reflow();};
    }
    public void AddField(Control field,int top)
    {
        groups[groups.Count-1].Rows.Add(field,top);
        Controls.Add(field);
    }
    public void ResizeField(Control field,int height)
    {
        int delta=height-field.Height;
        if(delta==0)return;
        SuspendLayout();
        field.Height=height;
        int top=groups.Find(g=>g.Rows.ContainsKey(field)).Rows[field];
        foreach(var group in groups){
            if(group.Top>top)group.Top+=delta;
            foreach(var control in new List<Control>(group.Rows.Keys))
                if(group.Rows[control]>top)group.Rows[control]+=delta;
        }
        Reflow();
        ResumeLayout(true);
    }
    void Reflow()
    {
        int scroll=-AutoScrollPosition.Y;
        SuspendLayout();
        int removed=0;
        for(int i=0;i<groups.Count;i++){
            var group=groups[i];
            group.Header.Top=group.Top-removed-scroll;
            foreach(var row in group.Rows){
                row.Key.Top=row.Value-removed-scroll;
                row.Key.Visible=group.Header.Checked;
            }
            if(!group.Header.Checked && i+1<groups.Count)
                removed+=groups[i+1].Top-group.Top-group.Header.Height-6;
        }
        ResumeLayout(true);
    }
}
