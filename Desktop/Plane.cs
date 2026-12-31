using System;
using System.Windows.Forms;
using System.Linq;
using System.Globalization;
using System.Drawing;
using SxL.Lidar;

struct ScanLimits
{
    public int Start,End,Near,Far;
    public bool Valid {get{return Start<=End && Near<=Far;}}
    public ScanLimits(int start,int end,int near,int far)
    {
        if(start < -135 || start>135 || end < -135 || end>135 || near<0 || near>30000 || far<1 || far>30000)
            throw new FormatException("Sensor angle or range outside supported limits.");
        Start=start;End=end;Near=near;Far=far;
    }
}

class Sensor
{
    public ScanLimits Limits=new ScanLimits(-135,135,0,6000);
    public string Address;
    public string Frequency="—";
    public Color Tint;
    public SensorRow Row;
    public Placement Pose;
    public F1 Driver;
    public Detector Filter=new Detector();
    public Ray[] Baseline;
    public bool Online,Collapsed;
    public Ray[] Previous,Scan=new Ray[0];
    public long Last;
    public Sensor(string address,Placement pose){Address=address;Pose=pose;}
    public override string ToString(){return Address;}
    Ray[] encodedBaseline;
    string data="";
    public string Encode(){
        if(encodedBaseline!=Baseline){
            data=Baseline==null?"":Convert.ToBase64String(Baseline.SelectMany(r=>BitConverter.GetBytes(r.Mm)).ToArray());
            encodedBaseline=Baseline;
        }
        return string.Format(CultureInfo.InvariantCulture,"{0}|{1:R}|{2:R}|{3:R}",Address,Pose.X,Pose.Y,Pose.Degrees)+"|"+data+"|"+Tint.ToArgb().ToString(CultureInfo.InvariantCulture)
            +string.Format(CultureInfo.InvariantCulture,"|{0}|{1}|{2}|{3}",Limits.Start,Limits.End,Limits.Near,Limits.Far);
    }
    public static Sensor Decode(string line,ScanLimits legacy){
        var a=line.Split('|');
        var v=a.Skip(1).Take(3).Select(x=>double.Parse(x,CultureInfo.InvariantCulture)).ToArray();
        if(v.Length!=3 || v.Any(n=>double.IsNaN(n)||Math.Abs(n)>100000))throw new FormatException();
        var sensor=new Sensor(a[0],new Placement(v[0],v[1],v[2]));
        if(a.Length>4 && a[4].Length>0){
            var bytes=Convert.FromBase64String(a[4]);
            if(bytes.Length%4!=0 || bytes.Length>1360*8*4)throw new FormatException();
            sensor.Baseline=new Ray[bytes.Length/4];
            for(int i=0;i<sensor.Baseline.Length;i++)sensor.Baseline[i].Mm=BitConverter.ToInt32(bytes,4*i);
        }
        if(a.Length>5)sensor.Tint=Color.FromArgb(int.Parse(a[5],CultureInfo.InvariantCulture));
        if(sensor.Tint.A==0)sensor.Tint=Color.Empty;
        sensor.Limits=a.Length<=6?legacy:new ScanLimits(int.Parse(a[6]),int.Parse(a[7]),int.Parse(a[8]),int.Parse(a[9]));
        return sensor;
    }
}

partial class App
{
    CheckBox locked;
    Panel list;
    Button add;
    NumericUpDown merge;
    bool busy;
    Button demoButton;
    Sensor selected {get{return map.Sensors[map.Selected];}}
    F1 device {get{return selected.Driver;}}
    bool Live {get{return map.Sensors.Any(s=>s.Driver!=null);}}
    void PlaneControls()
    {
        list=Place(new RowList(),18,row,244,SensorRow.Pitch);
        row+=list.Height+6;
        add=ActionButton("+  Add F1",delegate{
            int k=map.Sensors.Count;
            var ip=Address(selected.Address).GetAddressBytes();
            int next=ip[3];
            do{
                next=next%254+1;
                ip[3]=(byte)next;
                if(!map.Sensors.Any(s=>s.Address==new System.Net.IPAddress(ip).ToString()))break;
                if(map.Sensors.Count>=254)throw new Exception("Enter another subnet first.");
            }while(true);
            map.Sensors.Add(new Sensor(new System.Net.IPAddress(ip).ToString(),Map.DefaultPose(k)));
            RefreshSensors(k);
        });
        add.Width=68;add.Font=SystemFonts.MessageBoxFont;
        row=add.Top;
        source=ActionButton("Connect all",Switch);
        source.Font=SystemFonts.MessageBoxFont;
        source.SetBounds(add.Right+4,add.Top,94,add.Height);
        row=add.Top;
        align=ActionButton("Auto-align",BeginAlignment);
        align.Font=SystemFonts.MessageBoxFont;
        align.SetBounds(source.Right+4,add.Top,74,add.Height);
        DiscoveryControls();
        locked=Place(new CheckBox{Text="Lock positions",AccessibleName="Lock sensor positions"},18,row,126,26);
        Place(map.Meters,148,row,114,26);
        row+=28;
        demoButton=ActionButton("Run demo",delegate{StopSource();demo=true;SyncRows();});
        locked.CheckedChanged+=delegate{map.Locked=locked.Checked;SyncRows();map.Invalidate();};
        map.SelectSensor=SelectSensor;
        RefreshSensors(0);
    }
    static readonly Color[] palette={Color.Turquoise,Color.SkyBlue,Color.FromArgb(255,145,112),
        Color.FromArgb(201,156,255),Color.YellowGreen,Color.HotPink,Color.Orange};
    void RemoveSensor(Sensor s)
    {
        if(busy || s.Driver!=null || map.Sensors.Count<2)return;
        if(MessageBox.Show(this,"Remove "+s.Address+" from this plane?","Remove sensor",
            MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        var current=selected;
        map.Sensors.Remove(s);
        RefreshSensors(current==s?Math.Min(map.Selected,map.Sensors.Count-1):map.Sensors.IndexOf(current));
    }
    internal void RefreshSensors(int i)
    {
        list.SuspendLayout();
        list.AutoScrollPosition=Point.Empty;
        while(list.Controls.Count>0)list.Controls[0].Dispose();
        for(int j=0;j<map.Sensors.Count;j++){
            int index=j;
            var s=map.Sensors[j];
            if(s.Tint.IsEmpty){
                s.Tint=palette.FirstOrDefault(c=>!map.Sensors.Any(other=>other.Tint.ToArgb()==c.ToArgb()));
                if(s.Tint.IsEmpty)s.Tint=palette[j%palette.Length];
            }
            s.Row=new SensorRow(s,j,()=>SelectSensor(index),delegate{
                using(var picker=new ColorDialog{FullOpen=true,Color=s.Tint}){
                    if(picker.ShowDialog(this)==DialogResult.OK){
                        s.Tint=picker.Color;SyncRows();map.Invalidate();
                    }
                }
            },()=>RowAction(s,false),()=>RowAction(s,true),()=>RemoveSensor(s),()=>map.Invalidate(),LayoutSensorRows);
            list.Controls.Add(s.Row);
        }
        LayoutSensorRows();
        list.ResumeLayout(true);
        SelectSensor(i);
    }
    void LayoutSensorRows()
    {
        list.SuspendLayout();
        int height=0;
        foreach(var s in map.Sensors){
            s.Row.Top=height+list.AutoScrollPosition.Y;
            height+=s.Row.Height+4;
        }
        ((Sidebar)list.Parent).ResizeField(list,Math.Min(4*SensorRow.Pitch,height));
        list.ResumeLayout(true);
    }
    void SyncRows()
    {
        foreach(var s in map.Sensors)s.Row.Sync(s==selected,demo,busy,map.Locked,map.Sensors.Count>1);
        add.Enabled=!busy;
        align.Enabled=!busy && !map.Locked && map.Sensors.Count>1;
        locked.Enabled=alignment==null;
        if(source!=null){
            source.Enabled=demoButton.Enabled=!busy;
            source.Text=Live?"Disconnect all":"Connect all";
        }
    }
    void SelectSensor(int i)
    {
        map.Selected=i;
        SyncRows();
        if(list.Visible)list.ScrollControlIntoView(selected.Row);
        priorFrames=device==null?0:device.Frames;priorRays=device==null?0:device.Rays;
        sampleStart=clock.ElapsedMilliseconds;fps=pps=0;
        map.Invalidate();
    }
    internal int SensorPort=F1.DefaultPort;
    void ConnectSensor(Sensor s,System.Net.IPAddress ip)
    {
        s.Filter.Background=s.Baseline;
        s.Driver=new F1();s.Driver.Start(ip,SensorPort);
    }
    void RowAction(Sensor s,bool configure)
    {
        if(busy)return;
        warning="";
        busy=true;SyncRows();
        try{
            var ip=Address(s.Address);
            if(map.Sensors.Any(other=>other!=s && other.Driver!=null && Address(other.Address).Equals(ip)))
                throw new ArgumentException("This address is already connected.");
            var old=s.Driver;
            if(old==null){FinishAction(s,ip,configure,false);return;}
            old.Stop();
            // Poll on the UI thread so other scanners and the map stay responsive.
            var pending=new Timer{Interval=40};
            var wait=System.Diagnostics.Stopwatch.StartNew();
            pending.Tick+=delegate{
                if(!IsDisposed && !Disposing && !old.Wait(0) && wait.ElapsedMilliseconds<5000)return;
                pending.Dispose();
                if(IsDisposed || Disposing)return;
                FinishAction(s,ip,configure,true);
            };
            pending.Start();
        }catch(Exception ex){warning=s.Address+"  /  "+ex.Message;busy=false;SyncRows();}
    }
    void FinishAction(Sensor s,System.Net.IPAddress ip,bool configure,bool wasLive)
    {
        try{
            if(wasLive){
                s.Driver=null;s.Online=false;s.Scan=new Ray[0];s.Previous=null;s.Filter=new Detector();
                if(!Live)engine.Process(new Ray[0]);
                else engine.Fuse(map.Sensors.Select(x=>x.Filter),StoredValue(merge));
                if(udp!=null)SendFrame(clock.ElapsedMilliseconds);
                map.Invalidate();
            }
            if(configure){
                try{
                    using(var panel=new DevicePanel(ip)){
                        panel.ShowDialog(this);
                        s.Frequency=panel.Frequency??"—";
                    }
                }finally{if(wasLive && !IsDisposed)ConnectSensor(s,ip);}
            }else if(!wasLive){
                if(demo)StopSource();
                ConnectSensor(s,ip);
            }else if(!Live)StopOutput();
        }catch(Exception ex){warning=s.Address+"  /  "+ex.Message;}
        finally{
            busy=false;
            if(!IsDisposed && !Disposing)SelectSensor(map.Selected);
        }
    }
    void Shutdown()
    {
        foreach(var s in map.Sensors)if(s.Driver!=null)s.Driver.Stop();
        foreach(var s in map.Sensors){
            if(s.Driver!=null)s.Driver.Wait(2600);
            s.Online=false;s.Driver=null;s.Filter=new Detector();s.Previous=null;s.Scan=new Ray[0];
        }
        engine.Process(new Ray[0]);
    }
    void ProcessPlane()
    {
        var watch=System.Diagnostics.Stopwatch.StartNew();
        long now=clock.ElapsedMilliseconds;
        bool changed=false;
        int fresh=0;
        for(int i=0;i<map.Sensors.Count;i++){
            Sensor s=map.Sensors[i];
            var current=demo?Map.Demo(now/1000.0,Map.DefaultPose(i)):s.Driver==null?null:s.Driver.Latest;
            var f=s.Filter;
            if(current!=null && current!=s.Previous){
                s.Previous=current;s.Last=now;
                f.Area=engine.Area;f.Range=s.Limits.Far;f.MinIntensity=engine.MinIntensity;
                f.Gap=engine.Gap;f.MinPoints=engine.MinPoints;f.Margin=engine.Margin;
                f.MinRange=s.Limits.Near;f.StartAngle=s.Limits.Start;f.EndAngle=s.Limits.End;
                f.MinWidth=engine.MinWidth;f.MaxWidth=engine.MaxWidth;
                s.Scan=s.Pose.Transform(current);
                f.Process(s.Scan);changed=true;
                if(!demo)s.Baseline=f.Background;
            }else if(s.Scan.Length>0 && (current==null || now-s.Last>350)){
                f.CancelLearning();
                s.Scan=new Ray[0];f.Process(s.Scan);changed=true;
            }
            if(s.Scan.Length>0)fresh++;
            if(s.Online!=(s.Scan.Length>0)){
                s.Online=s.Scan.Length>0;
                if(unattended)Unattended.Log(path,s.Address+(s.Online?" receiving":" stream lost"));
            }
        }
        if(!changed){
            if(Live && udp!=null && fresh==0 && now-lastSend>=1000){
                lastSend=now;SendFrame(now);
            }
            return;
        }
        if(fresh==0)engine.Process(new Ray[0]);
        else engine.Fuse(map.Sensors.Select(s=>s.Filter),StoredValue(merge));
        ms=watch.Elapsed.TotalMilliseconds;
        map.Invalidate();
        if(udp!=null && (fresh==0 || StoredValue(rate)==0 || (now-lastSend)*StoredValue(rate)>=1000)){
            lastSend=now;
            SendFrame(now);
        }
    }
    void UpdateLidarOutput()
    {
        engine.Lidars.Clear();
        foreach (Sensor sensor in map.Sensors)
        {
            engine.Lidars.Add(sensor.Pose);
        }
    }
    void SendFrame(long now)
    {
        UpdateLidarOutput();
        string before=udp.Error;
        udp.TrySend(engine,now);
        if(unattended && before!=udp.Error)
            Unattended.Log(path,udp.Error==null?"UDP recovered":"UDP retrying: "+udp.Error);
    }
}
