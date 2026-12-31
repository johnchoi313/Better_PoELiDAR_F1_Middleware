using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Windows.Forms;
using System.Drawing;
using System.Globalization;
using System.Linq;
using SxL.Lidar;

class App : Form
{
    readonly Map map=new Map{Dock=DockStyle.Fill};
    readonly Panel side=new Panel{Dock=DockStyle.Right,Width=290,AutoScroll=true,BackColor=Color.FromArgb(24,35,49)};
    readonly Label stats=new Label{Dock=DockStyle.Top,Height=48,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(14,0,0,0)};
    readonly Label status=new Label{Dock=DockStyle.Bottom,Height=42,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(14,0,0,0)};
    readonly Timer timer=new Timer{Interval=30};
    readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
    readonly Color teal=Color.FromArgb(81,225,199);
    readonly string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SxL.Lidar","settings.txt");
    int row=12;
    NumericUpDown minRange,startAngle,endAngle,minWidth,maxWidth,smooth,hold,delay,match,deadband,learn,rate;
    CheckBox flipX,flipY;
    int priorFrames,priorRays;
    long sampleStart,lastSend=-10000;
    double fps,pps,ms;
    string configured="—",readAddress="";
    readonly Label performance=new Label{Dock=DockStyle.Top,Height=38,Padding=new Padding(14,0,0,0),ForeColor=Color.LightSteelBlue};
    CheckBox Toggle(string label)
    {
        var c=Place(new CheckBox{Text=label},18,row,246,26);row+=28;return c;
    }
    void Configure()
    {
        var ip=Address(sensor.Text);
        bool live=device!=null;
        if(live){
            if(MessageBox.Show(this,"Pause acquisition and turn off UDP output to access the F1? Acquisition will resume when you close settings.","Device settings",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
            StopSource();
        }
        using(var panel=new DevicePanel(ip)){
            panel.ShowDialog(this);
            configured=panel.Frequency??"—";readAddress=sensor.Text;
        }
        if(live)Switch();
    }
    TextBox sensor,host,port;
    NumericUpDown range,intensity,gap,points,margin;
    Button source,calibrate,background,send;
    Detector engine { get { return map.Engine; } }
    F1 device;
    Output udp;
    Ray[] previous;
    long last;
    string warning="";
    bool demo=true;
    T Place<T>(T c,int x,int y,int width,int height) where T:Control
    {
        c.SetBounds(x,y,width,height);side.Controls.Add(c);return c;
    }
    void Section(string name)
    {
        row+=9;
        Place(new Label{Text=name,ForeColor=teal},18,row,250,22);row+=26;
    }
    void LabelFor(string text)
    {
        Place(new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft},18,row,145,26);
    }
    TextBox Field(string name,string value)
    {
        Place(new Label{Text=name,TextAlign=ContentAlignment.MiddleLeft},18,row,96,26);
        var c=Place(new TextBox{Text=value},117,row,145,26);
        c.BringToFront();row+=33;return c;
    }
    NumericUpDown Number(string name,int value,int min,int max)
    {
        LabelFor(name);
        var c=Place(new NumericUpDown{Minimum=min,Maximum=max,Value=value},166,row,96,26);
        row+=32;return c;
    }
    Button ActionButton(string text,Action action)
    {
        var c=Place(new Button{Text=text,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(38,59,77),Cursor=Cursors.Hand},18,row,244,33);
        c.FlatAppearance.BorderSize=0;
        c.Click+=delegate{
            warning="";
            try{action();}catch(Exception ex){warning=ex.Message;}
        };
        row+=39;return c;
    }
    public App()
    {
        Text="SxL   /   F1 Studio";
        Font=new Font("Segoe UI",10); AutoScaleMode=AutoScaleMode.None;
        BackColor=Color.FromArgb(18,28,41);ForeColor=Color.WhiteSmoke;
        ClientSize=new Size(1110,800); MinimumSize=new Size(830,560); StartPosition=FormStartPosition.CenterScreen;
        Controls.Add(map);Controls.Add(performance);Controls.Add(stats);Controls.Add(status);Controls.Add(side);
        Section("01    SENSOR");
        sensor=Field("F1 address","192.168.10.160");
        source=ActionButton("Connect to F1",Switch);
        ActionButton("Run demo",delegate{StopSource();demo=true;});
        ActionButton("Device settings   /   Scan speed",Configure);
        Section("02    FILTERS");
        range=Number("Max range (mm)",6000,1,30000);
        intensity=Number("Min intensity",0,0,255);
        gap=Number("Point fusion (mm)",40,1,2000);
        points=Number("Min points",2,1,1000);
        margin=Number("Foreground (mm)",60,0,2000);
        background=ActionButton("Capture background",delegate{
            if(map.Scan.Length==0)throw new Exception("Wait for a scan first");
            engine.Learn(engine.Background==null && engine.Remaining==0?(int)learn.Value:0);
        });
        Section("03    SURFACE");
        calibrate=ActionButton("Pick four corners",delegate{
            map.Picking=!map.Picking;map.Picks.Clear();
            calibrate.Text=map.Picking?"Cancel calibration":"Pick four corners";
            map.Cursor=map.Picking?Cursors.Cross:Cursors.Default;
        });
        map.Corner=p=>{
            map.Picks.Add(p);
            if(map.Picks.Count==4){
                try{engine.Area=new Surface(map.Picks.ToArray());}
                catch(ArgumentException ex){warning=ex.Message;}
                map.Picks.Clear();map.Picking=false;map.Cursor=Cursors.Default;
                calibrate.Text="Pick four corners";
            }
            map.Invalidate();
        };
        ActionButton("Reset surface and view",delegate{
            engine.Area=new Detector().Area;map.ResetView();if(map.Picking)calibrate.PerformClick();
        });
        Section("04    UDP   /   JSON");
        host=Field("Destination","127.0.0.1");port=Field("Port","7000");
        rate=Number("UDP cap (0 = max)",0,0,60);
        send=ActionButton("Start UDP",delegate{
            if(udp!=null)StopOutput();
            else{
                int n;
                if(!int.TryParse(port.Text,out n)||n<1||n>65535)throw new Exception("Enter port 1 to 65535");
                lastSend=-10000;udp=new Output(Address(host.Text),n);send.Text="Stop UDP";host.Enabled=port.Enabled=false;
            }
        });
        ActionButton("Save settings",delegate{Save();warning="Settings saved";});
        Section("05    ADVANCED FILTERS");
        minRange=Number("Min range (mm)",0,0,30000);
        startAngle=Number("Start angle (°)",-135,-135,135);
        endAngle=Number("End angle (°)",135,-135,135);
        minWidth=Number("Min width (mm)",0,0,30000);
        maxWidth=Number("Max width (mm)",30000,0,30000);
        learn=Number("Learn frames",10,1,300);
        Section("06    TRACKING");
        match=Number("Match radius (mm)",150,1,5000);
        deadband=Number("Drag filter (mm)",15,0,500);
        smooth=Number("Smoothing (%)",0,0,95);
        hold=Number("Hold (frames)",0,0,60);
        delay=Number("Delay (frames)",0,0,60);
        flipX=Toggle("Invert output X");flipY=Toggle("Invert output Y");
        ActionButton("Save settings",delegate{Save();warning="Settings saved";});
        LoadSettings();ActiveControl=source;
        timer.Tick+=delegate{UpdateScan();};timer.Start();
        FormClosing+=delegate{
            timer.Stop();StopOutput();
            if(device!=null){device.Stop();device.Wait(2600);}
        };
    }
    static IPAddress Address(string value)
    {
        IPAddress ip;
        if(!IPAddress.TryParse(value,out ip)||ip.AddressFamily!=AddressFamily.InterNetwork)
            throw new Exception("Enter an IPv4 address");
        return ip;
    }
    void StopOutput()
    {
        if(udp==null)return;
        try{udp.Send(new Detector());}catch(SocketException){}
        udp.Dispose();udp=null;host.Enabled=port.Enabled=true;send.Text="Start UDP";
    }
    void StopSource()
    {
        StopOutput();
        if(device!=null){device.Stop();device.Wait(2600);device=null;}
        demo=false;source.Text="Connect to F1";sensor.Enabled=true;
        engine.Learn(0);previous=null;priorFrames=priorRays=0;sampleStart=clock.ElapsedMilliseconds;fps=pps=0;Apply(new Ray[0]);
    }
    void Switch()
    {
        if(device!=null){StopSource();return;}
        var ip=Address(sensor.Text);
        StopSource();device=new F1();device.Start(ip);
        source.Text="Disconnect";sensor.Enabled=false;
    }
    void Apply(Ray[] scan)
    {
        var watch=System.Diagnostics.Stopwatch.StartNew();
        map.Scan=scan;engine.Process(scan);ms=watch.Elapsed.TotalMilliseconds;map.Invalidate();
        if(udp!=null && (scan.Length==0 || rate.Value==0 || (clock.ElapsedMilliseconds-lastSend)*rate.Value>=1000)){
            lastSend=clock.ElapsedMilliseconds;
            try{udp.Send(engine);}
            catch(SocketException e){StopOutput();warning=e.Message;}
        }
    }
    void UpdateScan()
    {
        engine.Range=(int)range.Value;engine.MinIntensity=(int)intensity.Value;
        engine.Gap=(int)gap.Value;engine.MinPoints=(int)points.Value;engine.Margin=(int)margin.Value;
        engine.MinRange=(int)minRange.Value;engine.StartAngle=(int)startAngle.Value;engine.EndAngle=(int)endAngle.Value;
        engine.MinWidth=(int)minWidth.Value;engine.MaxWidth=(int)maxWidth.Value;
        engine.Match=(int)match.Value;engine.Deadband=(int)deadband.Value;engine.Smooth=(int)smooth.Value;
        engine.Hold=(int)hold.Value;engine.Delay=(int)delay.Value;engine.FlipX=flipX.Checked;engine.FlipY=flipY.Checked;
        Ray[] current=demo?Map.Demo(clock.Elapsed.TotalSeconds):device==null?null:device.Latest;
        if(current!=null && current!=previous){
            previous=current;last=clock.ElapsedMilliseconds;Apply(current);
        }else if(clock.ElapsedMilliseconds-last>350 && map.Scan.Length>0)Apply(new Ray[0]);
        long interval=clock.ElapsedMilliseconds-sampleStart;
        if(device!=null && interval>=1000){
            int frames=device.Frames,rays=device.Rays;
            fps=1000.0*(frames-priorFrames)/interval;pps=1000.0*(rays-priorRays)/interval;
            priorFrames=frames;priorRays=rays;sampleStart=clock.ElapsedMilliseconds;
        }
        performance.Text=string.Format("F1 {0} Hz    /    {1}    /    {2}    /    {3:F2} ms processing",
            sensor.Text==readAddress?configured:"—",device==null?"No live input":string.Format("{0:F1} fps   {1:N0} pts/s   {2} incomplete",fps,pps,device.Incomplete),
            map.Scan.Length==0?"—":(270.0/map.Scan.Length).ToString("F3")+"°",ms);
        background.Text=engine.Remaining>0?"Cancel learning   ("+engine.Remaining+")":engine.Background==null?"Capture background":"Clear background";
        stats.Text="SxL    /    F1     •     "+(demo?"DEMO":device==null?"IDLE":"SENSOR")+"      "+map.Scan.Length+" rays      "+engine.Touches.Count+" contacts      "+(udp==null?"UDP off":"UDP on");
        status.ForeColor=warning!=""?Color.Gold:teal;
        status.Text=engine.MinRange>engine.Range || engine.StartAngle>engine.EndAngle || engine.MinWidth>engine.MaxWidth?"Check filter bounds. Minimum exceeds maximum.":map.Picking?"Click "+new[]{"top left","top right","bottom right","bottom left"}[map.Picks.Count]+" of the projected area":
            warning!=""?warning:demo?"Simulated scan    /    Gray raw     •     Mint accepted     •     Gold contacts":
            device==null?"Disconnected":device.Status;
    }
    NumericUpDown[] Fields(){return new[]{range,intensity,gap,points,margin};}
    NumericUpDown[] Extra(){return new[]{minRange,startAngle,endAngle,minWidth,maxWidth,learn,match,deadband,smooth,hold,delay,rate};}
    void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllLines(path,new[]{sensor.Text,host.Text,port.Text}
            .Concat(Fields().Select(c=>c.Value.ToString(CultureInfo.InvariantCulture)))
            .Concat(engine.Area.Corners.SelectMany(p=>new[]{p.X,p.Y}).Select(v=>v.ToString("R",CultureInfo.InvariantCulture)))
            .Concat(Extra().Select(c=>c.Value.ToString(CultureInfo.InvariantCulture))).Concat(new[]{flipX.Checked.ToString(),flipY.Checked.ToString(),map.Meters.Checked.ToString()}));
    }
    void LoadSettings()
    {
        if(!File.Exists(path))return;
        try{
            var lines=File.ReadAllLines(path);
            var p=new Point2[4];
            for(int i=0;i<4;i++)p[i]=new Point2(double.Parse(lines[8+i*2],CultureInfo.InvariantCulture),double.Parse(lines[9+i*2],CultureInfo.InvariantCulture));
            var area=new Surface(p);
            int j=3;foreach(var field in Fields())field.Value=int.Parse(lines[j++]);
            if(lines.Length>=16+Extra().Length+2){
                j=16;foreach(var c in Extra())c.Value=int.Parse(lines[j++]);
                flipX.Checked=bool.Parse(lines[j++]);flipY.Checked=bool.Parse(lines[j++]);
                if(lines.Length>j)map.Meters.Checked=bool.Parse(lines[j]);
            }
            engine.Area=area;sensor.Text=lines[0];host.Text=lines[1];port.Text=lines[2];
        }catch(Exception){warning="Could not load saved settings";}
    }
    [STAThread] static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new App());
    }
}
