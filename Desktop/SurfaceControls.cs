using System;
using System.Windows.Forms;
using SxL.Lidar;

partial class App
{
    CheckBox gridVisible;
    ComboBox xMode,yMode;
    void SurfaceControls()
    {
        calibrate=ActionButton("Draw box",delegate{
            if(map.Picking){map.CancelBox();return;}
            map.Picking=true;map.Cursor=Cursors.Cross;calibrate.Text="Cancel drawing";
        });
        map.BoxFinished=delegate{calibrate.Text="Draw box";RefreshRanges();};
        KeyPreview=true;
        KeyDown+=(s,e)=>{
            if(e.KeyData==Keys.F && !(ActiveControl is TextBoxBase) &&
                !(ActiveControl is UpDownBase) && !(ActiveControl is ComboBox)){
                map.FitBox();e.SuppressKeyPress=true;
            }
            if(e.KeyCode==Keys.Escape){map.CancelBox();e.Handled=true;}
        };
        calibrate.Width=119;
        calibrate.Font=System.Drawing.SystemFonts.MessageBoxFont;
        row=calibrate.Top;
        var reset=ActionButton("Reset box && view",delegate{
            engine.Area=new Detector().Area;map.CancelBox();map.ResetView();
        });
        reset.SetBounds(calibrate.Right+6,calibrate.Top,119,33);
        reset.Font=calibrate.Font;
        gridVisible=Toggle("Show box grid");gridVisible.Checked=true;
        Axis("X",out xMode,out flipX);
        Axis("Y",out yMode,out flipY);
        flipX.CheckedChanged+=delegate{engine.FlipX=flipX.Checked;map.Invalidate();};
        flipY.CheckedChanged+=delegate{engine.FlipY=flipY.Checked;map.Invalidate();};
        RefreshRanges();
        gridVisible.CheckedChanged+=UpdateGrid;
    }
    void Axis(string axis,out ComboBox mode,out CheckBox flip)
    {
        Place(new Label{Text=axis},18,row+3,18,23);
        mode=Place(new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName=axis+" grid range"},36,row,154,25);
        mode.Font=System.Drawing.SystemFonts.MessageBoxFont;
        mode.DropDownWidth=220;
        flip=Place(new CheckBox{Text="Flip "+axis},196,row,66,25);
        mode.SelectedIndexChanged+=UpdateGrid;row+=33;
    }
    static void SetRanges(ComboBox mode,double meters)
    {
        int selection=Math.Max(0,mode.SelectedIndex);
        mode.Items.Clear();
        mode.Items.Add(string.Format("0 to {0:0.###} m",meters));
        mode.Items.Add(string.Format("−{0:0.###} to {0:0.###} m",meters/2));
        mode.SelectedIndex=selection;
    }
    void RefreshRanges()
    {
        var size=map.GridSize;
        SetRanges(xMode,size.X);
        SetRanges(yMode,size.Y);
    }
    void UpdateGrid(object sender,EventArgs args)
    {
        map.GridVisible=gridVisible.Checked;
        map.CenteredX=xMode.SelectedIndex==1;map.CenteredY=yMode.SelectedIndex==1;
        map.Invalidate();
    }
}
