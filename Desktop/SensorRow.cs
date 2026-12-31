using System;
using System.Drawing;
using System.Windows.Forms;

sealed class SensorRow : Panel
{
    public const int Pitch=158;
    readonly ToolTip tips;
    readonly Sensor sensor;
    readonly TextBox address;
    readonly Button swatch,connect,settings,remove;
    readonly NumericUpDown x,y,rotation;
    readonly Label[] labels=new Label[3];
    readonly StudioNumber[] limits=new StudioNumber[4];
    readonly Label[] separators=new Label[2];
    bool syncing;
    readonly SectionHeader state;
    public SensorRow(Sensor s,int index,Action select,Action changeColor,Action toggle,Action configure,Action removeSensor,Action refreshMap,Action layoutRows)
    {
        tips=FieldHelp.Create(this);
        sensor=s;
        DoubleBuffered=true;
        SetBounds(0,index*Pitch,226,Pitch-4);
        swatch=MakeButton((index+1).ToString(),7,6,26,26);
        swatch.AccessibleName="Sensor "+(index+1)+" color";
        address=new TextBox{Text=s.Address,MaxLength=15,AccessibleName="Sensor "+(index+1)+" IPv4 address"};
        address.SetBounds(39,7,126,25);
        Controls.Add(address);
        state=new SectionHeader("Off"){Checked=!s.Collapsed,Font=SystemFonts.MessageBoxFont,
            Padding=Padding.Empty,AccessibleName="Sensor "+(index+1)+" details"};
        state.SetBounds(166,6,60,26);Controls.Add(state);
        x=Coordinate("X (m)",0,100,3,select);
        y=Coordinate("Y (m)",1,100,3,select);
        rotation=Coordinate("Rotation °",2,360,1,select);
        SyncPose();
        x.ValueChanged+=delegate{if(!syncing){s.Pose.X=(double)decimal.Round(x.Value*1000m);refreshMap();}};
        y.ValueChanged+=delegate{if(!syncing){s.Pose.Y=(double)decimal.Round(y.Value*1000m);refreshMap();}};
        rotation.ValueChanged+=delegate{if(!syncing){s.Pose.Degrees=(double)rotation.Value;refreshMap();}};
        AddLimits(0,"Angle (°)",s.Limits.Start,s.Limits.End,select);
        AddLimits(1,"Range (m)",s.Limits.Near,s.Limits.Far,select);
        limits[0].ValueChanged+=delegate{s.Limits.Start=limits[0].ReadSetting();refreshMap();};
        limits[1].ValueChanged+=delegate{s.Limits.End=limits[1].ReadSetting();refreshMap();};
        limits[2].ValueChanged+=delegate{s.Limits.Near=limits[2].ReadSetting();refreshMap();};
        limits[3].ValueChanged+=delegate{s.Limits.Far=limits[3].ReadSetting();refreshMap();};
        connect=MakeButton("Connect",7,119,82,29);
        settings=MakeButton("Settings",93,119,62,29);
        remove=MakeButton("Remove",159,119,60,29);
        remove.ForeColor=Color.LightSalmon;
        remove.Click+=delegate{removeSensor();};
        Click+=delegate{select();};
        state.CheckedChanged+=delegate{
            SetExpanded(state.Checked);
            layoutRows();
            select();
        };
        address.Enter+=delegate{select();};
        address.MouseDown+=delegate{select();};
        address.TextChanged+=delegate{
            s.Address=address.Text.Trim();s.Baseline=null;s.Frequency="—";
        };
        swatch.Click+=delegate{select();changeColor();};
        connect.Click+=delegate{select();toggle();};
        settings.Click+=delegate{select();configure();};
        tips.Set("Click the sensor number to change its color on the map.",swatch);
        tips.Set("IPv4 address of this LiDAR. Disconnect it before editing.",address);
        tips.Set("Current scan status. Click to expand or collapse this sensor.",state);
        tips.Set("Absolute X in meters. Positive X moves right. The map label uses box coordinates.",labels[0],x);
        tips.Set("Absolute Y in meters. Positive Y moves up. The map label uses box coordinates.",labels[1],y);
        tips.Set("Sensor heading in degrees. Zero points up on the map. Positive angles turn clockwise.",labels[2],rotation);
        tips.Set("Start or stop receiving scans from this LiDAR. Disconnect to stop retries.",connect);
        tips.Set("Read or change the physical LiDAR’s scan speed and network settings.",settings);
        tips.Set("Disconnect first, then remove this sensor from the setup.",remove);
        SetExpanded(state.Checked);
        SizeChanged+=delegate{FitRow();};
        FitRow();
    }
    void SetExpanded(bool expanded)
    {
        sensor.Collapsed=!expanded;
        SuspendLayout();
        foreach(Control c in Controls)
            if(c!=swatch && c!=address && c!=state)c.Visible=expanded;
        Height=expanded?Pitch-4:38;
        ResumeLayout(true);
    }
    void AddLimits(int index,string caption,int low,int high,Action select)
    {
        int top=64+index*27;
        bool meters=index==1;
        var title=new Label{Text=caption,Font=SystemFonts.MessageBoxFont,ForeColor=Color.LightSteelBlue,TextAlign=ContentAlignment.MiddleLeft};
        title.SetBounds(5,top,65,23);Controls.Add(title);
        var sep=separators[index]=new Label{Text="to",Font=SystemFonts.MessageBoxFont,TextAlign=ContentAlignment.MiddleCenter};
        sep.SetBounds(0,top,20,23);Controls.Add(sep);
        for(int i=0;i<2;i++){
            var field=limits[2*index+i]=new StudioNumber{
                AccessibleName=meters?(i==0?"Min range (m)":"Max range (m)"):(i==0?"Start angle (°)":"End angle (°)"),
                Font=SystemFonts.MessageBoxFont,Minimum=meters?(i==0?0:.001m):-135,Maximum=meters?30:135,
                DecimalPlaces=meters?3:0,Increment=meters?.001m:1m,Value=(i==0?low:high)/(meters?1000m:1m)};
            field.Enter+=delegate{select();};
            Controls.Add(field);
        }
        tips.Set(meters?"Nearest and farthest accepted return in meters from this LiDAR.":"Start and end angles relative to this LiDAR’s heading.\nUse −90° to 90° for the forward half of the plane.",title,sep,limits[index*2],limits[index*2+1]);
    }
    void FitRow()
    {
        int right=Width-7;
        state.SetBounds(right-64,6,64,26);
        address.Width=state.Left-4-address.Left;
        int usable=Width-14;
        var fields=new[]{x,y,rotation};
        for(int i=0;i<3;i++){
            int left=7+i*(usable+4)/3;
            int end=7+(i+1)*(usable+4)/3-4;
            labels[i].Left=left-2;
            fields[i].SetBounds(left+12,37,end-left-12,24);
        }
        int half=(right-70-20)/2;
        for(int i=0;i<2;i++){
            int top=64+i*27;
            limits[2*i].SetBounds(70,top,half,23);
            separators[i].Left=70+half;
            limits[2*i+1].SetBounds(90+half,top,right-90-half,23);
        }
        int first=System.Math.Max(80,(usable-8)/3);
        int second=(usable-8-first)/2;
        connect.Width=first;
        settings.SetBounds(connect.Right+4,119,second,29);
        remove.SetBounds(settings.Right+4,119,right-settings.Right-4,29);
    }
    NumericUpDown Coordinate(string label,int index,int limit,int decimals,Action select)
    {
        var title=new Label{Text=decimals==3?label.Substring(0,1):"°",TextAlign=ContentAlignment.MiddleCenter,ForeColor=Color.LightSteelBlue,Font=SystemFonts.MessageBoxFont};
        labels[index]=title;
        title.SetBounds(0,36,15,24);
        var field=new StudioNumber{AccessibleName=label,Minimum=-limit,Maximum=limit,
            DecimalPlaces=decimals,Increment=decimals==3?.001m:1m,Font=SystemFonts.MessageBoxFont};
        field.Enter+=delegate{select();};
        Controls.Add(title);Controls.Add(field);
        return field;
    }
    public void SyncPose()
    {
        syncing=true;
        try{
            x.Value=Math.Max(x.Minimum,Math.Min(x.Maximum,(decimal)Math.Round(sensor.Pose.X)/1000m));
            y.Value=Math.Max(y.Minimum,Math.Min(y.Maximum,(decimal)Math.Round(sensor.Pose.Y)/1000m));
            rotation.Value=(decimal)Math.Round(sensor.Pose.Degrees,1);
        }finally{syncing=false;}
    }
    Button MakeButton(string caption,int x,int y,int width,int height)
    {
        var button=new StudioButton{Text=caption,Font=SystemFonts.MessageBoxFont,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(43,65,84),Cursor=Cursors.Hand};
        button.FlatAppearance.BorderSize=0;
        button.SetBounds(x,y,width,height);Controls.Add(button);
        return button;
    }
    public void Sync(bool selected,bool demo,bool busy,bool locked,bool multiple)
    {
        bool running=sensor.Driver!=null;
        BackColor=selected?Color.FromArgb(39,59,76):Color.FromArgb(17,27,39);
        swatch.BackColor=sensor.Tint;
        swatch.ForeColor=sensor.Tint.GetBrightness()>.46?Color.Black:Color.White;
        address.ReadOnly=running || busy || sensor.Collapsed;
        connect.Enabled=settings.Enabled=!busy;
        x.Enabled=y.Enabled=rotation.Enabled=!locked;
        remove.Enabled=multiple && !running && !busy;
        connect.Text=running?"Disconnect":"Connect";
        state.Text=demo?"Demo":!running?"Off":sensor.Online?"Live":sensor.Driver.Error!=null?"Retry":"Wait";
        state.ForeColor=running && !sensor.Online?Color.Gold:Color.LightSteelBlue;
    }
}
