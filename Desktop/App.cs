using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Windows.Forms;
using System.Drawing;
using System.Globalization;
using System.Linq;
using SxL.Lidar;

partial class App : Form
{
    readonly Map map=new Map{Dock=DockStyle.Fill};
    readonly ToolTip tips;
    Sidebar side;
    void BeginSidebar(DockStyle dock)
    {
        row=4;
        side=new Sidebar{Dock=dock,Width=286,AutoScroll=true,BackColor=Color.FromArgb(24,35,49)};
        var tab=new SidebarTab(side);
        tips.Set("Click to hide or show this sidebar. Tracking continues while it is hidden.",tab);
        Controls.Add(tab);
        Controls.Add(side);
    }
    readonly ScanHeader header=new ScanHeader();
    readonly Panel footer=new Panel{Dock=DockStyle.Bottom,Height=44};
    readonly Label status=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(14,0,0,0)};
    readonly Timer timer=new Timer{Interval=30};
    readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
    readonly Color teal=Color.FromArgb(81,225,199);
    readonly string path;
    readonly bool unattended;
    bool ready;
    string powerWarning="";
    void StartOutput(){
        lastSend=-10000;udp=new Output(Endpoints());
        send.Text="Stop UDP";targetList.Enabled=addTarget.Enabled=false;
    }
    int row=12;
    NumericUpDown minWidth,maxWidth,smooth,sizeSmooth,hold,delay,match,deadband,learn,rate;
    CheckBox flipX,flipY,showBackground;
    long priorFrames;
    long priorRays;
    long sampleStart,lastSend=-10000;
    double fps,pps,ms;

    CheckBox Toggle(string label)
    {
        var c=Place(new CheckBox{Text=label},18,row,244,26);row+=28;return c;
    }
    NumericUpDown intensity,gap,points,margin;
    Button source,calibrate,background,clearBackground,send;
    Detector engine { get { return map.Engine; } }
    Output udp;
    string warning="";
    bool demo=true;
    T Place<T>(T c,int x,int y,int width,int height) where T:Control
    {
        c.SetBounds(x,y,width,height);side.AddField(c,y);return c;
    }
    void Section(string name)
    {
        row+=9;
        side.AddSection(name,row);row+=36;
    }
    void LabelFor(string text)
    {
        Place(new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft},18,row,158,26);
    }
    NumericUpDown Number(string name,int value,int min,int max)
    {
        LabelFor(name);
        var c=Place(new StudioNumber{AccessibleName=name,Minimum=min,Maximum=max,Value=value},179,row,83,26);
        row+=30;return c;
    }
    // Preserve existing millimeter profiles and detector units at the UI boundary.
    sealed class MeterField : StudioNumber {}
    NumericUpDown DistanceField(string name,int value,int min,int max)
    {
        LabelFor(name+" (m)");
        var c=Place(new MeterField{Minimum=min/1000m,Maximum=max/1000m,DecimalPlaces=3,
            Increment=.001m,Value=value/1000m,AccessibleName=name+" (m)"},179,row,83,26);
        row+=30;return c;
    }
    void BoundsRow(string caption,NumericUpDown lower,NumericUpDown upper)
    {
        Place(new Label{Text=caption,TextAlign=ContentAlignment.MiddleLeft},18,row,82,26);
        Place(lower,102,row,70,26);
        Place(new Label{Text="to",Font=SystemFonts.MessageBoxFont,TextAlign=ContentAlignment.MiddleCenter},172,row,20,26);
        Place(upper,192,row,70,26);
        row+=30;
    }
    MeterField MeterLimit(string name,int value)
    {
        return new MeterField{AccessibleName=name+" (m)",Maximum=30,DecimalPlaces=3,Increment=.001m,Value=value};
    }
    static int StoredValue(NumericUpDown field)
    {
        return ((StudioNumber)field).ReadSetting();
    }
    static void RestoreValue(NumericUpDown field,string saved)
    {
        field.Value=int.Parse(saved,CultureInfo.InvariantCulture)/(field is MeterField?1000m:1m);
    }
    Button ActionButton(string text,Action action)
    {
        var c=Place(CreateButton(text,action),18,row,244,33);
        row+=39;return c;
    }
    Button CreateButton(string text,Action action)
    {
        var c=new StudioButton{Text=text,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(38,59,77),Cursor=Cursors.Hand};
        c.FlatAppearance.BorderSize=0;
        c.Click+=delegate{
            warning="";
            try{action();}catch(Exception ex){warning=ex.Message;}
        };
        return c;
    }
    public App(Profile profile,bool automatic=false,bool validationOnly=false)
    {
        tips=FieldHelp.Create(this);
        this.profile=profile;path=profile.DefaultPath;unattended=automatic;
        Text="SxL   /   F1 Studio   /   "+profile.Name+(automatic?"   /   UNATTENDED":"");
        Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font=new Font("Segoe UI",10); AutoScaleMode=AutoScaleMode.None;
        BackColor=Color.FromArgb(18,28,41);ForeColor=Color.WhiteSmoke;
        ClientSize=new Size(Math.Min(1360,Screen.PrimaryScreen.WorkingArea.Width-20),Math.Min(800,Screen.PrimaryScreen.WorkingArea.Height-48)); MinimumSize=new Size(940,560); StartPosition=FormStartPosition.CenterScreen;
        Controls.Add(map);
        BeginSidebar(DockStyle.Left);
        Section("01    SENSOR     /    X, Y (m)");
        PlaneControls();
        Section("02    UDP   /   JSON");
        TargetControls();
        side.FinishColumns();
        FieldHelp.SidebarTips(tips,side);

        BeginSidebar(DockStyle.Right);
        Section("03    BACKGROUND");
        showBackground=Toggle("Show background");showBackground.Checked=true;
        showBackground.CheckedChanged+=delegate{map.ShowBackground=showBackground.Checked;map.Invalidate();};
        margin=DistanceField("Foreground",60,0,2000);
        learn=Number("Learn frames",10,1,300);
        background=ActionButton("Capture all backgrounds",delegate{
            if(map.Sensors.Any(s=>s.Filter.Remaining>0)){
                foreach(var sensor in map.Sensors)sensor.Filter.CancelLearning();
                return;
            }
            if(!map.Sensors.Any(s=>s.Online))throw new Exception("Wait for a live scan first.");
            foreach(var sensor in map.Sensors)
                if(sensor.Online)sensor.Filter.Learn((int)learn.Value);
        });
        clearBackground=ActionButton("Clear all live backgrounds",delegate{
            foreach(var sensor in map.Sensors.Where(s=>s.Online)){
                sensor.Filter.Learn(0);
                if(!demo)sensor.Baseline=null;
            }
            map.Invalidate();
        });
        Section("04    SURFACE");
        SurfaceControls();
        Section("05    FILTERS");
        intensity=Number("Min intensity (0–255)",0,0,255);
        gap=DistanceField("Point fusion",40,1,2000);
        points=Number("Min points",2,1,1000);
        minWidth=MeterLimit("Min width",0);
        maxWidth=MeterLimit("Max width",30);
        BoundsRow("Width (m)",minWidth,maxWidth);
        Section("06    TRACKING");
        merge=DistanceField("Multi-sensor merge",90,1,2000);
        match=DistanceField("Frame match",150,1,5000);
        deadband=DistanceField("Drag filter",15,0,500);
        smooth=Number("Position smoothing (%)",0,0,95);
        sizeSmooth=Number("Size smoothing (%)",0,0,95);
        hold=Number("Hold (frames)",0,0,60);
        delay=Number("Delay (frames)",0,0,60);
        side.FinishColumns();
        FieldHelp.SidebarTips(tips,side);
        Controls.Add(header);Controls.Add(footer);
        SettingsControls();
        tips.Set("Top row shows active sensors, rays, contacts and UDP status.\nBelow are scan speed, frames and points per second, incomplete scans, angular spacing and processing time.",header);
        tips.Set("Connection status, setup instructions and errors appear here.",status);
        SizeChanged+=delegate{ArrangeHeader();};
        ArrangeHeader();
        if(validationOnly)return;
        LoadSettings();ActiveControl=source;
        if(unattended){
            Shown+=delegate{
                if(!Unattended.Awake(true))powerWarning="Windows wake request failed. ";
                Unattended.Log(path,powerWarning+"Starting "+profile.Name);
            };
        }
        if(ready){
            Shown+=delegate{AutoConnect();};
        }else if(suspended){
            demo=false;
            SyncRows();
        }
        timer.Tick+=delegate{UpdateScan();AutoSave(false);};
        Shown+=delegate{timer.Start();AutoSave(true);};
        FormClosing+=delegate{
            AutoSave(true);
            if(unattended)Unattended.Awake(false);
            timer.Stop();StopOutput();
            Shutdown();timer.Dispose();
        };
    }
    void ArrangeHeader()
    {
        // Span the full window on narrow screens, keeping the status text readable.
        bool compact=ClientSize.Width<1192;
        if((Controls.GetChildIndex(header)>2)==compact)return;
        SuspendLayout();
        Controls.SetChildIndex(header,compact?Controls.Count-2:1);
        ResumeLayout();
    }
    static IPAddress Address(string value)
    {
        IPAddress ip;
        if(!IPAddress.TryParse(value,out ip)||ip.AddressFamily!=AddressFamily.InterNetwork)
            throw new ArgumentException("Enter an IPv4 address");
        return ip;
    }
    void StopOutput()
    {
        if(udp==null)return;
        try{udp.Send(new Detector());}catch(SocketException){}
        udp.Dispose();udp=null;targetList.Enabled=addTarget.Enabled=true;send.Text="Start UDP";
    }
    void StopSource()
    {
        StopOutput();
        Shutdown();
        demo=false;SyncRows();fps=pps=0;map.Invalidate();
    }
    IPAddress[] SensorAddresses()
    {
        var ips=map.Sensors.Select(s=>Address(s.Address)).ToArray();
        if(ips.Distinct().Count()!=ips.Length)throw new ArgumentException("Each sensor needs a unique IPv4 address.");
        return ips;
    }
    void AutoConnect()
    {
        warning="";
        if(Live || suspended)return;
        try{
            Switch();
            if(unattended && Live)StartOutput();
        }
        catch(Exception ex){warning="Auto-connect failed. "+ex.Message;SyncRows();}
    }
    void Switch()
    {
        if(Live){StopSource();return;}
        var ips=SensorAddresses();
        StopSource();
        for(int i=0;i<ips.Length;i++)ConnectSensor(map.Sensors[i],ips[i]);
        SelectSensor(map.Selected);
    }
    void UpdateScan()
    {
        engine.MinIntensity=StoredValue(intensity);
        engine.Gap=StoredValue(gap);engine.MinPoints=StoredValue(points);engine.Margin=StoredValue(margin);
        engine.MinWidth=StoredValue(minWidth);engine.MaxWidth=StoredValue(maxWidth);
        engine.Match=StoredValue(match);engine.Deadband=StoredValue(deadband);engine.Smooth=StoredValue(smooth);
        engine.SizeSmooth=StoredValue(sizeSmooth);
        engine.Hold=StoredValue(hold);engine.Delay=StoredValue(delay);
        FinishAlignment();
        ProcessPlane();
        long interval=clock.ElapsedMilliseconds-sampleStart;
        if(device!=null && interval>=1000){
            long frames=device.Frames;long rays=device.Rays;
            fps=1000.0*(frames-priorFrames)/interval;pps=1000.0*(rays-priorRays)/interval;
            priorFrames=frames;priorRays=rays;sampleStart=clock.ElapsedMilliseconds;
        }
        long now=clock.ElapsedMilliseconds;
        if(header.Due(now)){
            SyncRows();
            var input=device;
            header.Publish(now,"SxL   /   F1",
                demo?"DEMO":!Live?"IDLE":map.Sensors.Count(s=>s.Scan.Length>0)+"/"+map.Sensors.Count+" LIVE",
                map.Scan.Length+" rays",engine.Touches.Count+" contacts",
                udp==null?"UDP off":udp.Error==null?"UDP on":"UDP retrying",
                "F1 "+selected.Frequency+" Hz",
                input==null?"— fps":fps.ToString("F1")+" fps",
                input==null?"— pts/s":pps.ToString("N0")+" pts/s",
                input==null?"— incomplete":input.Incomplete+" incomplete",
                map.Scan.Length==0?"—":(270.0/map.Scan.Length).ToString("F3")+"°",
                ms.ToString("F2")+" ms");
        }
        int remaining=map.Sensors.Max(s=>s.Filter.Remaining);
        background.Text=remaining>0?"Cancel learning   ("+remaining+")":"Capture all backgrounds";
        clearBackground.Enabled=remaining==0 && map.Sensors.Any(s=>s.Online && s.Filter.Background!=null);
        var failed=map.Sensors.Where(s=>s.Driver!=null && s.Driver.Error!=null).ToArray();
        var problem=failed.FirstOrDefault(s=>s==selected)??failed.FirstOrDefault();
        status.AutoEllipsis=true;
        status.ForeColor=warning!="" || problem!=null || saveError!=null?Color.Gold:teal;
        status.Text=saveError??(map.Sensors.Any(s=>!s.Limits.Valid) || engine.MinWidth>engine.MaxWidth?"Check filter bounds. Minimum exceeds maximum.":map.Picking?"Drag across the surface to draw a box. Esc cancels.":
            problem!=null?(failed.Length>1?failed.Length+" offline   /   ":"")+problem.Address+"   /   Retrying   /   "+problem.Driver.Error:
            udp!=null && udp.Error!=null?"Retrying UDP   /   "+udp.Error:warning!=""?warning:demo?"Demo    /    Drag numbered sensors to move    •    Drag orange handle to rotate":
            device==null?"Selected F1 disconnected":powerWarning+device.Status);
    }
    NumericUpDown[] Fields(){return new[]{intensity,gap,points,margin};}
    NumericUpDown[] Extra(){return new[]{minWidth,maxWidth,learn,match,deadband,smooth,hold,delay,rate};}
    string[] SettingsLines()
    {
        SensorAddresses();
        var endpoints=Endpoints();
        // Retain the original profile offsets, using sensor 1 for legacy readers.
        var limits=map.Sensors[0].Limits;
        var bounds=WindowState==FormWindowState.Normal?Bounds:RestoreBounds;
        return new[]{map.Sensors[0].Address,endpoints[0].Address.ToString(),endpoints[0].Port.ToString()}
            .Concat(new[]{limits.Far.ToString(CultureInfo.InvariantCulture)})
            .Concat(Fields().Select(c=>StoredValue(c).ToString(CultureInfo.InvariantCulture)))
            .Concat(engine.Area.Corners.SelectMany(p=>new[]{p.X,p.Y}).Select(v=>v.ToString("R",CultureInfo.InvariantCulture)))
            .Concat(new[]{limits.Near,limits.Start,limits.End}.Select(n=>n.ToString(CultureInfo.InvariantCulture)))
            .Concat(Extra().Select(c=>StoredValue(c).ToString(CultureInfo.InvariantCulture))).Concat(new[]{flipX.Checked.ToString(),flipY.Checked.ToString(),map.Meters.Checked.ToString()})
            .Concat(new[]{bounds.X,bounds.Y,bounds.Width,bounds.Height}.Select(n=>n.ToString(CultureInfo.InvariantCulture)))
            .Concat(new[]{StoredValue(merge).ToString(CultureInfo.InvariantCulture),locked.Checked.ToString()}).Concat(map.Sensors.Select(s=>s.Encode()))
            .Concat(new[]{"grid|"+gridVisible.Checked+"|"+xMode.SelectedIndex+"|"+yMode.SelectedIndex})
            .Concat(new[]{"view|"+showBackground.Checked+"|"+StoredValue(sizeSmooth)+"|"+incrementBlobs.Checked+"|"+StoredValue(udpDecimals)})
            .Concat(endpoints.Skip(1).Select(ep=>"udp|"+ep.Address+"|"+ep.Port)).ToArray();
    }
    void ApplySettings(string[] lines)
    {
            if(lines.Length<16)throw new InvalidDataException("Not an F1 Studio settings file.");
            foreach(var item in targets)item.Dispose();
            targets.Clear();AddTarget(lines[1],lines[2]);
            var p=new Point2[4];
            for(int i=0;i<4;i++)p[i]=new Point2(double.Parse(lines[8+i*2],CultureInfo.InvariantCulture),double.Parse(lines[9+i*2],CultureInfo.InvariantCulture));
            var area=new Surface(p);
            var legacy=new ScanLimits(-135,135,0,int.Parse(lines[3]));
            int j=4;foreach(var field in Fields())RestoreValue(field,lines[j++]);
            if(lines.Length>=19+Extra().Length+2){
                legacy=new ScanLimits(int.Parse(lines[17]),int.Parse(lines[18]),int.Parse(lines[16]),legacy.Far);
                j=19;foreach(var c in Extra())RestoreValue(c,lines[j++]);
                flipX.Checked=bool.Parse(lines[j++]);flipY.Checked=bool.Parse(lines[j++]);
                if(lines.Length>j)map.Meters.Checked=bool.Parse(lines[j++]);
                if(lines.Length>=j+4){
                    var bounds=new Rectangle(int.Parse(lines[j]),int.Parse(lines[j+1]),int.Parse(lines[j+2]),int.Parse(lines[j+3]));
                    if(Screen.AllScreens.Any(s=>s.WorkingArea.Contains(new Point(bounds.X+100,bounds.Y+15)))){
                        StartPosition=FormStartPosition.Manual;
                        Bounds=bounds;
                    }
                }
            }
            engine.Area=area;RefreshRanges();targets[0].Host.Text=lines[1];targets[0].Port.Text=lines[2];
            var view=lines.Skip(37).FirstOrDefault(l=>l.StartsWith("view|"));
            var options=view==null?new string[0]:view.Split('|');
            showBackground.Checked=view==null || bool.Parse(options[1]);
            RestoreValue(sizeSmooth,options.Length>2?options[2]:"0");
            incrementBlobs.Checked=options.Length<4 || bool.Parse(options[3]);
            RestoreValue(udpDecimals,options.Length>4?options[4]:"5");
            var grid=lines.Skip(37).FirstOrDefault(l=>l.StartsWith("grid|"));
            if(grid!=null){
                var values=grid.Split('|');
                gridVisible.Checked=bool.Parse(values[1]);
                xMode.SelectedIndex=int.Parse(values[2]);
                // Older profiles stored a manual maximum after each mode.
                yMode.SelectedIndex=int.Parse(values[values.Length==6?4:3]);
            }
            foreach(var entry in lines.Skip(37).Where(l=>l.StartsWith("udp|"))){
                var parts=entry.Split('|');
                AddTarget(parts[1],parts[2]);
            }
            map.Sensors[0].Address=lines[0];map.Sensors[0].Limits=legacy;
            if(lines.Length>=38){
                var sensors=lines.Skip(37).Where(l=>!l.StartsWith("udp|") && !l.StartsWith("grid|") && !l.StartsWith("view|")).Select(l=>Sensor.Decode(l,legacy)).ToList();
                if(sensors.Count==0)throw new System.IO.InvalidDataException("No sensors in settings file.");
                RestoreValue(merge,lines[35]);locked.Checked=bool.Parse(lines[36]);
                map.Sensors.Clear();map.Sensors.AddRange(sensors);
            }
            if(map.Sensors.Count==0)throw new InvalidDataException("No sensors in file.");
            RefreshSensors(0);SensorAddresses();Endpoints();
    }
    [STAThread] static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SxL.Lidar");
        bool legacy=args.FirstOrDefault()=="--unattended";
        bool worker=args.FirstOrDefault()=="--worker";
        if(legacy || worker)args=args.Length==1?new[]{"--slot","1"}:args.Skip(1).ToArray();
        Profile profile;
        try { profile=Profile.Open(root,!worker,args); }
        catch(Exception ex){
            MessageBox.Show(ex.Message,"F1 Studio profiles",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return 2;
        }
        using(profile){
            if(!worker)return Unattended.Watch("--worker "+profile.Arguments,profile.DefaultPath);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            try{
                using(var app=new App(profile,worker))Application.Run(app);
                return 0;
            }catch(Exception ex){
                Unattended.Log(profile.DefaultPath,ex.ToString());
                if(ex is InvalidDataException){
                    MessageBox.Show(ex.Message,"Unattended setup",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                    return 2;
                }
                return 1;
            }
        }
    }
}
