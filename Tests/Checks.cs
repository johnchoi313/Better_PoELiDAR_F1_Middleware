using System;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SxL.Lidar;

class Checks
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static byte[] Packet(int i)
    {
        var b=new byte[22];b[4]=(byte)i;b[6]=2;b[16]=250;b[18]=100;b[20]=65;return b;
    }
    static void SeedCounter(object owner,string name,long value)
    {
        owner.GetType().GetField(name,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).SetValue(owner,value);
    }
    static void CounterLimits()
    {
        var d=new Detector{Hold=1};
        var scan=Map.Demo(0);
        SeedCounter(d,"next",int.MaxValue);
        d.Process(scan);
        Check(d.Touches[1].Id==2147483648L && d.Json(1).Contains("\"id\":2147483648,"),"64-bit blob IDs");
        d.Touches[0].Seen=long.MaxValue;
        d.Process(scan);
        Check(d.Touches[0].Seen==long.MaxValue && d.Touches[1].Id==2147483648L,"long-lived tracking");
        d.Process(new Ray[scan.Length]);
        Check(d.Touches.Count==2,"hold at counter limit");
        d.Process(new Ray[scan.Length]);
        Check(d.Touches.Count==0,"release at counter limit");
        d=new Detector{Hold=1};
        d.Process(scan);
        SeedCounter(d,"next",long.MaxValue);
        d.Match=0;
        d.Process(Map.Demo(1));
        Check(d.Touches.Count==4 && d.Touches[0].Id==long.MaxValue && d.Touches[1].Id==3 &&
            d.Touches.Select(t=>t.Id).Distinct().Count()==4,"rollover skips held IDs");
        Check(Counters.Add(long.MaxValue-1,20)==long.MaxValue,"saturating totals");
    }
    static void Network()
    {
        var listener=new TcpListener(IPAddress.Loopback,0);
        var f=new F1();
        SeedCounter(f,"frames",int.MaxValue);
        SeedCounter(f,"incomplete",int.MaxValue);
        listener.Start();
        try{
            f.Start(IPAddress.Loopback,((IPEndPoint)listener.LocalEndpoint).Port);
            Check(SpinWait.SpinUntil(()=>listener.Pending(),3000),"TCP connect");
            using(var client=listener.AcceptTcpClient())
            using(var sender=new UdpClient(new IPEndPoint(IPAddress.Loopback,0)))
            using(var probe=new UdpClient(new IPEndPoint(IPAddress.Loopback,0)))
            {
                int port=((IPEndPoint)probe.Client.LocalEndPoint).Port;probe.Close();
                client.ReceiveTimeout=3000;
                var stream=client.GetStream();var reader=new StreamReader(stream);
                Check(reader.ReadLine().Contains("transport.oob.targetPort"),"query");
                byte[] reply=Encoding.ASCII.GetBytes("{\"jsonrpc\":\"2.0\",\"result\":"+port+",\"id\":0}\r\n");
                stream.Write(reply,0,10);stream.Write(reply,10,reply.Length-10);
                Check(reader.ReadLine().Contains("scan/startStreaming"),"start");
                sender.Send(Packet(0),22,new IPEndPoint(IPAddress.Loopback,port));
                for(int i=0;i<8;i++)sender.Send(Packet(i),22,new IPEndPoint(IPAddress.Loopback,port));
                Check(SpinWait.SpinUntil(()=>f.Latest!=null,1500),f.Status);
                Check(f.Frames==2147483648L && f.Incomplete==2147483648L,"64-bit sensor counters");
                Check(f.Latest.Length==16 && f.Latest[0].Mm==500 && f.Latest[0].Intensity==65,"decode");
                f.Stop();Check(f.Wait(1200),"stop");
                Check(reader.ReadLine().Contains("scan/stopStreaming"),"stop command");
            }
        }finally{f.Stop();listener.Stop();}
    }
    static void Reconnect()
    {
        var server=new TcpListener(IPAddress.Loopback,0);
        var f=new F1();
        server.Start();
        try{
            f.Start(IPAddress.Loopback,((IPEndPoint)server.LocalEndpoint).Port);
            for(int session=0;session<2;session++){
                Check(SpinWait.SpinUntil(()=>server.Pending(),7000),"reconnect after missing scans");
                using(var client=server.AcceptTcpClient())
                using(var sender=new UdpClient(new IPEndPoint(IPAddress.Loopback,0)))
                using(var probe=new UdpClient(new IPEndPoint(IPAddress.Loopback,0))){
                    var ep=(IPEndPoint)probe.Client.LocalEndPoint;probe.Close();
                    client.ReceiveTimeout=3500;
                    var reader=new StreamReader(client.GetStream());
                    Check(reader.ReadLine().Contains("targetPort"),"query after restart");
                    var writer=new StreamWriter(client.GetStream()){AutoFlush=true};
                    writer.WriteLine("{\"result\":"+ep.Port+",\"id\":0}");
                    Check(reader.ReadLine().Contains("startStreaming"),"resume");
                    for(int i=0;i<8;i++)sender.Send(Packet(i),22,ep);
                    Check(SpinWait.SpinUntil(()=>f.Frames==session+1,1000),"received after reconnect");
                    if(session==1)f.Stop();
                    Check(reader.ReadLine().Contains("stopStreaming"),"stop after stall");
                }
            }
        }finally{f.Stop();f.Wait(3000);server.Stop();}
    }
    static void Settings()
    {
        var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        try{
            using(var link=new SettingsLink(IPAddress.Loopback,((IPEndPoint)listener.LocalEndpoint).Port))
            using(var peer=listener.AcceptTcpClient()){
                peer.ReceiveTimeout=2000;
                var stream=peer.GetStream();
                var reader=new StreamReader(stream);
                var writer=new StreamWriter(stream){AutoFlush=true};
                var server=System.Threading.Tasks.Task.Run(delegate{
                    Check(reader.ReadLine().Contains("\"entry\":\"scan.frequency\""),"speed query");
                    writer.WriteLine("{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":10}");
                    string set=reader.ReadLine();
                    Check(set.Contains("settings/set") && set.Contains("\"value\":30"),"numeric speed");
                    writer.WriteLine("{\"id\":2,\"result\":true}");
                    Check(reader.ReadLine().Contains("settings/persist"),"persist");
                    writer.WriteLine("{\"id\":3,\"error\":{\"message\":\"unsupported\"}}");
                    Check(reader.ReadLine().Contains("device/queryInfo"),"info");
                    writer.WriteLine("{\"id\":4,\"result\":{\"firmware\":\"a}b\"}}");
                });
                Check((int)link.Call("settings/get","scan.frequency")==10,"read speed");
                link.Call("settings/set","scan.frequency",30);
                bool rejected=false;
                try{link.Call("settings/persist");}catch(InvalidOperationException){rejected=true;}
                Check(rejected,"error handling");
                Check(link.Call("device/queryInfo")!=null,"nested info");
                server.Wait();
            }
        }finally{listener.Stop();}
    }
    static void Filters()
    {
        var d=new Detector{Delay=1,Hold=1,FlipX=true,Deadband=50};
        var a=Map.Demo(0);
        d.Process(a);Check(d.Touches.Count==0,"activation delay");
        d.Process(a);Check(d.Touches.Count==2 && d.Touches[0].UV.X>.5,"flip");
        var x=d.Touches[0].Position;
        d.Process(Map.Demo(.01));Check(d.Touches[0].Position.Distance(x)<.01,"drag filter");
        var empty=new Ray[a.Length];
        var coords=new Detector{CenteredX=true,FlipY=true};
        coords.Touches.Add(new Touch{Id=1,RadiusMm=125,UV=coords.Orient(new Point2(.25,.75))});
        Check(coords.Json(1).Contains("\"x\":-1.20000,\"y\":0.82500"),"box meters with centered X and flipped Y");
        coords.DecimalPlaces=3;
        Check(coords.Json(long.MaxValue).Contains("\"x\":-1.200,\"y\":0.825,\"size\":0.250,"),"three decimal coordinates");
        coords.DecimalPlaces=1;
        coords.Lidars.Add(new Placement(-2500, 100, 30));
        coords.Lidars.Add(new Placement(0, 400, 90));
        string geometry=coords.Json(1,true);
        Check(geometry.EndsWith("\"lidars\":[{\"lidarnum\":1,\"x\":-2.5,\"y\":-0.3,\"rotation\":30.0},{\"lidarnum\":2,\"x\":0.0,\"y\":0.0,\"rotation\":90.0}],\"blobs\":[]}"),"release geometry outside box");
        Check(geometry.Contains("\"bounds\":{\"minX\":-2.4,\"maxX\":2.4,\"minY\":0.0,\"maxY\":3.3,\"width\":4.8,\"length\":3.3}"),"bounds with one decimal");
        coords.DecimalPlaces=0;
        Check(!coords.Json(1).Contains("."),"whole numbers for every field");
        var flipped=new Detector{FlipX=true,CenteredY=true,DecimalPlaces=0};
        flipped.Lidars.Add(new Placement(1400,1050,30));
        Check(flipped.Json(1).Contains("\"x\":1,\"y\":1,\"rotation\":210"),"flipped X sensor heading");
        flipped.FlipY=true;
        Check(flipped.Json(2).Contains("\"x\":1,\"y\":-1,\"rotation\":330"),"both axes flipped");
        flipped.DecimalPlaces=5;
        flipped.Lidars[0]=new Placement(1400.123456,1050.123456,0.000001);
        Check(flipped.Json(3).Contains("\"x\":0.99988,\"y\":-0.99988,\"rotation\":0.00000"),"round sensor and wrap heading");
        Check(coords.Json(1).Contains("\"x\":-1,\"y\":1,\"size\":0,"),"whole meters");
        coords.DecimalPlaces=9;
        Check(coords.Json(1).Contains("\"x\":-1.200000000,\"y\":0.825000000,\"size\":0.250000000,"),"nine decimals");
        coords.Touches[0].Id=17;
        coords.Touches.Add(new Touch{Id=23});
        Check(coords.Json(2).Contains("\"id\":17,"),"default tracking IDs");
        coords.IncrementBlobs=false;
        Check(coords.Json(3).Contains("\"id\":1,") && coords.Json(3).Contains("\"id\":2,"),"frame IDs");
        coords.Touches.RemoveAt(0);
        Check(coords.Json(4).Contains("\"id\":1,") && coords.Touches[0].Id==23,"renumber without changing tracking");
        coords.IncrementBlobs=true;
        Check(coords.OutputId(0)==23,"resume tracking IDs");
        d.Process(empty);Check(d.Touches.Count==2,"hold");
        d.Process(empty);Check(d.Touches.Count==0,"release");
        d.Delay=d.Hold=0;d.MinWidth=500;d.Process(a);Check(d.Touches.Count==0,"width");
        d.MinWidth=0;d.StartAngle=0;d.Process(a);Check(d.Touches.Count==1,"angle");
        d.StartAngle=-135;d.Learn(2);d.Process(a);Check(d.Remaining==1,"learning");
        d.Process(a);d.Process(a);Check(d.Touches.Count==0 && d.Background!=null,"learned");
        Check(d.IsBackground(0,a[0]) && !d.IsBackground(0,new Ray(0,100,200)),"background classification");
        d.Process(new Ray[0]);Check(d.Background!=null,"preserve background during signal loss");
    }
    static void SharedPort()
    {
        var first=IPAddress.Loopback;var second=IPAddress.Parse("127.0.0.2");
        using(var a=new UdpClient(new IPEndPoint(first,0)))
        using(var b=new UdpClient(new IPEndPoint(second,0)))
        using(var probe=new UdpClient(new IPEndPoint(first,0))){
            var ep=(IPEndPoint)probe.Client.LocalEndPoint;probe.Close();
            using(var one=new ScanPort(ep.Port,first))
            using(var two=new ScanPort(ep.Port,second)){
                b.Send(Packet(2),22,ep);a.Send(Packet(1),22,ep);
                byte[] data;
                Check(one.Receive(out data)&&data[4]==1,"first IP");
                Check(two.Receive(out data)&&data[4]==2,"second IP");
            }
        }
    }
    static void Fusion()
    {
        var a=new Detector();var b=new Detector();var plane=new Detector();
        var origin=Map.DefaultPose(1);
        var scan=Map.Demo(0,origin);
        a.Process(Map.Demo(0));b.Process(origin.Transform(scan));
        Check(a.Touches.Count==2 && b.Touches.Count==2,"both sensors detect targets");
        plane.Fuse(new[]{a,b},100);
        Check(plane.Touches.Count==2,"no duplicates");
        var id=plane.Touches[0].Id;
        a.Process(new Ray[0]);plane.Fuse(new[]{a,b},100);
        Check(plane.Touches.Count==2 && plane.Touches.Exists(t=>t.Id==id),"redundant handoff");
        b.Process(new Ray[0]);plane.Fuse(new[]{a,b},100);
        Check(plane.Touches.Count==0,"release");
        a.Process(new[]{new Ray(0,1000,1),new Ray(0,1040,1)});
        b.Process(new[]{new Ray(0,1080,1),new Ray(0,1120,1)});
        plane.Fuse(new[]{a,b},100);
        Check(a.Touches.Single().RadiusMm==20 && plane.Touches.Single().RadiusMm==60,"ring covers both sensors");
        Check(plane.Json(1).Contains("\"size\":0.12000,\"points\":4}"),"merged diameter and point count");
        plane.SizeSmooth=50;
        plane.Fuse(new[]{a},100);
        Check(plane.Touches.Single().RadiusMm==40 && plane.Touches.Single().Position.Y==1020,"size smoothing only");
        Check(plane.Json(2).Contains("\"size\":0.08000,\"points\":2}"),"smoothed diameter and current count");
        plane.Hold=1;
        plane.Fuse(new Detector[0],100);
        Check(plane.Touches.Single().RadiusMm==40,"hold preserves radius");
        Check(plane.Json(3).Contains("\"size\":0.08000,\"points\":2}"),"held blob measurements");
        plane.Smooth=50;plane.SizeSmooth=0;
        plane.Fuse(new[]{b},100);
        Check(plane.Touches.Single().RadiusMm==20 && plane.Touches.Single().Position.Y==1060,"position smoothing only");
        var p=new Placement(300,100,90).Transform(new[]{new Ray(0,500,10)});
        Check(p[0].Position.Distance(new Point2(800,100))<.01,"clockwise rotation and translation");
    }
    static void Profiles()
    {
        string root=Path.GetFullPath(Path.Combine("bin",Guid.NewGuid().ToString("N")));
        try{
            using(var guard=Profile.Open(root,true))
            using(var worker=Profile.Open(root,"--slot","1"))
            using(var next=Profile.Open(root,true)){
                Check(guard.Name==worker.Name && next.Name=="Instance 2","reserve slot across restarts");
            }
            using(var first=Profile.Open(root))
            using(var app=new App(first))
            using(var named=Profile.Open(root,"--profile","Left Wall")){
                bool blocked=false;
                try{using(Profile.Open(root,"--profile","left wall")){}}
                catch(IOException){blocked=true;}
                Check(blocked,"named profile lock");
                var map=(Map)app.Controls[0];
                map.Sensors.Add(new Sensor("192.168.10.170",new Placement(500,3700,-170)));
                using(var child=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    Application.ExecutablePath,"--child "+Path.GetFileName(root)){UseShellExecute=false,CreateNoWindow=true})){
                    map.Sensors[0].Baseline=new[]{new Ray(0,1234,10)};
                    app.ShowInTaskbar=false;app.Opacity=0;app.Show();
                    var addTarget=app.Controls.OfType<Sidebar>().SelectMany(b=>b.Controls.OfType<Button>()).Single(b=>b.Text=="Add target");
                    addTarget.PerformClick();
                    Check(app.Endpoints().Length==2,"add target");
                    app.Save();app.Save();app.Close();
                    Check(child.WaitForExit(6000)&&child.ExitCode==0,"second process");
                }
                Check(File.ReadAllLines(Path.Combine(root,"settings-2.txt"))[0]=="192.168.10.171","second file");
            }
            using(var profile=Profile.Open(root))
            using(var app=new App(profile)){
                var map=(Map)app.Controls[0];
                Check(app.Endpoints().Length==2 && app.Endpoints()[1].Port==7001,"target reload");
                Check(map.Sensors[0].Tint.ToArgb()==Color.Turquoise.ToArgb(),"sensor color restore");
                Check(map.Sensors[0].Baseline[0].Mm==1234,"background restore");
                Check(map.Sensors.Count==2 && map.Sensors[1].Pose.Degrees==-170 && map.Sensors[0].Address=="192.168.10.160","profile reload");
            }
        }finally{
            foreach(var file in Directory.GetFiles(root))File.Delete(file);
            Directory.Delete(root);
        }
    }
    static void SettingsFiles()
    {
        string root=Path.GetFullPath(Path.Combine("bin",Guid.NewGuid().ToString("N")));
        string custom=Path.Combine(root,"Gallery A.txt");
        try{
            using(var profile=Profile.Open(root))
            using(var app=new App(profile,true)){
                app.Opacity=0;app.ShowInTaskbar=false;app.Show();Application.DoEvents();
                Check(app.Controls.OfType<Sidebar>().Any(b=>b.Controls.OfType<Button>().Any(c=>c.Text=="Start UDP")),"first run UDP off");
                Check(File.Exists(profile.DefaultPath),"first-run autosave");
                var firstMap=(Map)app.Controls[0];
                Check(firstMap.Sensors[0].Driver==null,"new slot does not claim a sensor");
                firstMap.Sensors[0].Address="127.0.0.1";
                app.Save();
                var original=File.ReadAllText(profile.DefaultPath);
                firstMap.Sensors[0].Address="127.0.0.2";
                app.SaveAs(custom);
                var toggle=app.Controls.OfType<Sidebar>().SelectMany(b=>b.Controls.OfType<CheckBox>()).Single(c=>c.Text=="Show background");
                app.Controls.OfType<Sidebar>().SelectMany(b=>b.Controls.OfType<NumericUpDown>()).Single(c=>c.AccessibleName=="Size smoothing (%)").Value=55;
                app.Controls.OfType<Sidebar>().SelectMany(b=>b.Controls.OfType<CheckBox>()).Single(c=>c.Text=="Increment blobs").Checked=false;
                app.Controls.OfType<Sidebar>().SelectMany(b=>b.Controls.OfType<NumericUpDown>()).Single(c=>c.AccessibleName=="Num decimal places").Value=3;
                toggle.Checked=false;
                PumpUntil(()=>File.ReadAllText(custom).Contains("view|False|55|False|3"),"autosave custom path");
                Check(File.ReadAllText(profile.DefaultPath)==original,"default file untouched");
                using(var other=Profile.Open(root,"--profile","Other")){
                    bool blocked=false;
                    try{other.Activate(custom,f=>{});}catch(IOException){blocked=true;}
                    Check(blocked,"exclusive custom file");
                }
                app.Close();
            }
            using(var profile=Profile.Open(root))
            using(var app=new App(profile,true)){
                var map=(Map)app.Controls[0];
                Check(!map.Engine.IncrementBlobs && map.Engine.DecimalPlaces==3,"restore UDP preferences");
                Check(profile.FileName==custom && !map.ShowBackground,"remember custom file");
                app.Opacity=0;app.ShowInTaskbar=false;app.Show();Application.DoEvents();
                var udpButton=app.Controls.OfType<Sidebar>().SelectMany(b=>b.Controls.OfType<Button>()).Single(c=>c.Text=="Stop UDP");
                PumpUntil(()=>map.Engine.SizeSmooth==55,"size smoothing restored");
                var originalDriver=map.Sensors[0].Driver;
                Check(originalDriver!=null && map.Sensors[0].Address=="127.0.0.2","auto-connect remembered profile");
                string malformed=Path.Combine(root,"invalid.txt");
                File.WriteAllText(malformed,"invalid");
                bool refused=false;
                try{app.OpenSettings(malformed);}catch(InvalidDataException){refused=true;}
                Check(refused && profile.FileName==custom && !map.ShowBackground,"invalid file rejected");
                Check(map.Sensors[0].Driver==originalDriver,"invalid file keeps active connection");
                app.OpenSettings(profile.DefaultPath);
                Check(map.Engine.IncrementBlobs && map.Engine.DecimalPlaces==5,"restore tracking ID mode and precision");
                Check(udpButton.Text=="Stop UDP","auto-start UDP after opening settings");
                Check(map.ShowBackground && profile.FileName==profile.DefaultPath,"open original file");
                Check(map.Sensors[0].Driver!=null && map.Sensors[0].Driver!=originalDriver && map.Sensors[0].Address=="127.0.0.1","auto-connect opened profile");
                app.Close();
            }
        }finally{
            foreach(var file in Directory.GetFiles(root))File.Delete(file);
            Directory.Delete(root);
        }
    }
    static void Discovery()
    {
        var root=Path.GetFullPath(Path.Combine("bin",Guid.NewGuid().ToString("N")));
        var self=IPAddress.Parse("192.168.10.50");
        var first=IPAddress.Parse("192.168.10.160");
        var second=IPAddress.Parse("192.168.10.165");
        var hosts=SensorDiscovery.Candidates(new[]{self,IPAddress.Loopback});
        Check(hosts.Length==253 && !hosts.Contains(self) && hosts.First().ToString()=="192.168.10.1" &&
            hosts.Last().ToString()=="192.168.10.254","local subnet only");
        bool refused=false;
        try{SensorDiscovery.Candidates(new[]{IPAddress.Loopback});}catch(InvalidOperationException){refused=true;}
        Check(refused,"require matching network adapter");
        try{
            using(var profile=Profile.Open(root))
            using(var app=new App(profile)){
                app.Opacity=0;app.ShowInTaskbar=false;app.Show();Application.DoEvents();
                var map=(Map)app.Controls[0];
                var bar=app.Controls.OfType<Sidebar>().Single(b=>b.Dock==DockStyle.Left);
                var buttons=bar.Controls.OfType<Button>();
                var ping=buttons.Single(b=>b.Text=="Ping subnet");
                Check(ping.Top>buttons.Single(b=>b.Text=="Connect all").Bottom,"discovery below connection controls");
                app.PingSubnet(hosts,ip=>System.Threading.Tasks.Task.FromResult(ip.Equals(first)||ip.Equals(second)?ip:null)).GetAwaiter().GetResult();
                Check(buttons.Any(b=>b.Text=="Replies (2) ▾" && b.Enabled) && map.Sensors.Count==1,"ping replies do not add sensors");
                app.ChooseReply(first);app.ChooseReply(second);app.ChooseReply(second);
                Check(map.Sensors.Count==2 && map.Selected==1 && map.Sensors[1].Address==second.ToString() &&
                    map.Sensors.All(s=>s.Driver==null),"add once without connecting");
                var pending=new System.Threading.Tasks.TaskCompletionSource<IPAddress>();
                var scan=app.PingSubnet(hosts,ip=>pending.Task);
                ping.PerformClick();pending.SetResult(null);
                PumpUntil(()=>scan.IsCompleted,"cancel discovery");
                Check(ping.Text=="Ping subnet" && !scan.IsFaulted,"scan controls restored");
                app.Close();
            }
        }finally{
            foreach(var file in Directory.GetFiles(root))File.Delete(file);
            Directory.Delete(root);
        }
    }
    static void PumpUntil(Func<bool> done,string message)
    {
        var watch=System.Diagnostics.Stopwatch.StartNew();
        while(!done() && watch.ElapsedMilliseconds<4000){Thread.Sleep(15);Application.DoEvents();}
        Check(done(),message);
    }
    static void RowFailure(App app,Map map)
    {
        var good=map.Sensors[0];var bad=map.Sensors[1];
        var bottom=app.Controls.OfType<Panel>().Single(p=>p.Dock==DockStyle.Bottom).Controls.OfType<Label>().Single();
        var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        try{
            app.SensorPort=((IPEndPoint)listener.LocalEndpoint).Port;
            bad.Row.Controls.OfType<TextBox>().Single().Text="127.0.0.1";
            var button=bad.Row.Controls.OfType<Button>().Single(b=>b.Text=="Connect");
            button.PerformClick();
            var healthy=new F1{Latest=Map.Demo(0)};
            good.Driver=healthy;
            PumpUntil(()=>listener.Pending(),"row initiated connection");
            using(var peer=listener.AcceptTcpClient()){
                var reply=Encoding.ASCII.GetBytes("{\"result\":0}\r\n");
                peer.GetStream().Write(reply,0,reply.Length);
                PumpUntil(()=>bottom.Text.Contains("127.0.0.1") && bottom.Text.Contains("Retrying"),"nonmodal failure");
                Check(good.Online && map.Engine.Touches.Count==2,"other F1 remains active");
                button.PerformClick();
                PumpUntil(()=>bad.Driver==null && !bottom.Text.Contains("Retrying"),"clear error");
                Check(good.Driver==healthy,"independent disconnect");
            }
        }finally{listener.Stop();app.Close();}
    }
    static void Registration()
    {
        var random=new Random(101);
        var local=new Ray[130];
        for(int i=0;i<local.Length;i++)local[i]=new Ray(random.NextDouble()*4-2,random.Next(500,4200),200);
        var exact=new Placement(1750,-812,117.4);
        var world=exact.Transform(local).Skip(25).ToArray();
        var solved=Alignment.Solve(world,local,new Placement());
        Check(solved.HasValue && Math.Abs(solved.Value.X-exact.X)<3 && Math.Abs(solved.Value.Y-exact.Y)<3 &&
            Math.Abs(solved.Value.Degrees-exact.Degrees)<.1,"global alignment");
        var line=Enumerable.Range(1,50).Select(i=>new Ray(0,i*100,1)).ToArray();
        Check(!Alignment.Solve(line,line,new Placement()).HasValue,"reject single wall");
        for(int i=1;i<=3;i++){
            var actual=Map.DefaultPose(i);
            var demo=Alignment.Solve(Map.Demo(0),Map.Demo(0,actual),new Placement(actual.X+180,actual.Y-240,actual.Degrees-12),new Placement());
            Console.WriteLine(demo.HasValue?string.Format("Demo solution {0} {1} {2}",demo.Value.X,demo.Value.Y,demo.Value.Degrees):"Demo rejected");
            Check(demo.HasValue && Math.Abs(demo.Value.X-actual.X)<50 && Math.Abs(demo.Value.Y-actual.Y)<50 &&
                Math.Abs(Math.IEEERemainder(demo.Value.Degrees-actual.Degrees,360))<1,"demo registration");
        }
    }
    static void Recovery()
    {
        using(var sink=new UdpClient(new IPEndPoint(IPAddress.Loopback,0)))
        using(var sender=new Output(IPAddress.Loopback,((IPEndPoint)sink.Client.LocalEndPoint).Port)){
            sink.Client.ReceiveTimeout=1500;
            var detector=new Detector();
            for(int i=0;i<2500;i++)detector.Touches.Add(new Touch{Id=i});
            sender.TrySend(detector,0);
            Check(sender.Error!=null,"forced oversized datagram");
            detector.Touches.Clear();sender.TrySend(detector,1100);
            var ep=new IPEndPoint(IPAddress.Any,0);
            Check(sender.Error==null && sink.Receive(ref ep).Length>0,"UDP recovered");
        }
        string key=Guid.NewGuid().ToString("N");
        string marker=Path.GetFullPath(Path.Combine("bin",key+".txt"));
        try{
            Check(Unattended.Watch("--test-worker "+key,marker)==0 && File.ReadAllText(marker)=="12","worker restart");
        }finally{
            File.Delete(marker);File.Delete(Path.ChangeExtension(marker,".log"));
        }
    }
    static void Stress(){
        var detectors=new[]{new Detector(),new Detector()};
        var plane=new Detector();
        var scans=new Ray[2][][];
        for(int i=0;i<2;i++){
            scans[i]=new Ray[50][];
            for(int j=0;j<50;j++)scans[i][j]=Map.DefaultPose(i).Transform(Map.Demo(j*.02,Map.DefaultPose(i)));
        }
        long before=GC.GetTotalMemory(true);
        for(int n=0;n<20000;n++){
            for(int i=0;i<2;i++)detectors[i].Process(scans[i][n%50]);
            plane.Fuse(detectors,100);
            Check(plane.Touches.Count==2,"stress contacts");
            plane.Json((long)int.MaxValue+n);
        }
        Console.WriteLine("20000 fused frames, managed memory delta after GC: "+(GC.GetTotalMemory(true)-before));
    }
    [STAThread] static int Main(string[] args)
    {
        try{
            if(args.Length==1 && args[0]=="--discovery-only"){
                Application.EnableVisualStyles();Discovery();Console.WriteLine("Simulated discovery checks passed");return 0;
            }
            if(args.Length==2 && args[0]=="--test-worker"){
                string file=Path.Combine("bin",Guid.Parse(args[1]).ToString("N")+".txt");
                if(!File.Exists(file)){File.WriteAllText(file,"1");return 1;}
                File.AppendAllText(file,"2");return 0;
            }
            if(args.Length==2 && args[0]=="--child"){
                using(var profile=Profile.Open(Path.Combine("bin",Guid.Parse(args[1]).ToString("N"))))
                using(var app=new App(profile)){
                    Check(profile.Name=="Instance 2","automatic slot");
                    ((Map)app.Controls[0]).Sensors[0].Address="192.168.10.171";
                    app.Save();
                }
                return 0;
            }
            var decoder=new SxL.Lidar.Decoder();
            for(int i=0;i<8;i++)if(i!=3)Check(decoder.Push(Packet(i))==null,"partial scan");
            Check(decoder.Push(new byte[3])==null,"short packet");
            for(int i=0;i<8;i++)Check((decoder.Push(Packet(i))!=null)==(i==7),"resync");
            var surface=new Surface(new Point2(0,0),new Point2(4,0),new Point2(3,2),new Point2(1,2));
            Point2 uv;
            Check(surface.Unproject(new Point2(.5,.5)).Distance(new Point2(2,4.0/3))<.00001,"grid perspective");
            Check(surface.Project(new Point2(2,4.0/3),out uv)&&uv.Distance(new Point2(.5,.5))<.00001,"perspective");
            var d=new Detector();
            d.Process(Map.Demo(0));Check(d.Touches.Count==2,"demo");
            long id=d.Touches[0].Id;
            d.Process(Map.Demo(.03));Check(d.Touches[0].Id==id,"tracking");
            using(var sink=new UdpClient(new IPEndPoint(IPAddress.Loopback,0)))
            using(var second=new UdpClient(new IPEndPoint(IPAddress.Loopback,0)))
            using(var output=new Output((IPEndPoint)sink.Client.LocalEndPoint,(IPEndPoint)second.Client.LocalEndPoint)){
                second.Client.ReceiveTimeout=1500;
                sink.Client.ReceiveTimeout=1000;
                d.Lidars.Add(new Placement(0, 0, 0));
                var ep=new IPEndPoint(IPAddress.Any,0);output.Send(d);
                string json=Encoding.UTF8.GetString(sink.Receive(ref ep));Console.WriteLine(json);
                Check(output.LastJson==json && string.Concat(JsonPreview.FormatPacket(json).Where(c=>!char.IsWhiteSpace(c)))==json,"preview preserves UDP values");
                Check(Encoding.UTF8.GetString(second.Receive(ref ep))==json,"same frame at both targets");
                Check(json.StartsWith("{\"frame\":1,\"bounds\":{") && json.Contains("},\"lidars\":[{") && json.Contains("}],\"blobs\":[{"),"UDP field order");
                Check(json==d.Json(1) && json.Contains("\"y\":0."),"UDP");
                Check(json.Contains("\"size\":") && json.Contains("\"points\":") && !json.Contains("\"points\":0}"),"UDP blob measurements");
                d.Background=Map.Demo(.03);d.Process(Map.Demo(.03));output.Send(d);
                Check(Encoding.UTF8.GetString(second.Receive(ref ep))==d.Json(2),"second target release");
                Check(Encoding.UTF8.GetString(sink.Receive(ref ep)).EndsWith("\"lidars\":[{\"lidarnum\":1,\"x\":2.40000,\"y\":3.70000,\"rotation\":180.00000}],\"blobs\":[]}"),"clear keeps geometry");
            }
            Application.EnableVisualStyles();
            if(!args.Contains("--ui-only")){
                CounterLimits();Network();Reconnect();Settings();Filters();
                Discovery();SharedPort();Fusion();Profiles();SettingsFiles();Recovery();Registration();Stress();
            }
            using(var header=new ScanHeader()){
                header.Width=924;
                header.BackColor=Color.FromArgb(18,28,41);header.ForeColor=Color.WhiteSmoke;
                header.CreateControl();
                int paints=0;
                header.Invalidated+=delegate{paints++;};
                string[] fields={"SxL / F1","2/2 LIVE","2304 rays","33 contacts","UDP off","F1 — Hz","10 fps","23,017 pts/s","0 incomplete","0.117°","0.08 ms"};
                header.Publish(0,fields);
                using(var shot=new Bitmap(header.Width,header.Height)){
                    header.DrawToBitmap(shot,header.ClientRectangle);
                    shot.Save("bin/header.png");
                }
                Check(!header.Due(249)&&header.Due(250),"header refresh cap");
                header.Publish(250,fields);
                Check(paints==1,"unchanged header skipped");
                var updated=(string[])fields.Clone();updated[3]="9 contacts";
                header.Publish(500,updated);
                Check(paints==2,"changed header repainted");
            }
            string previewRoot=Path.GetFullPath(Path.Combine("bin",Guid.NewGuid().ToString("N")));
            using(var profile=Profile.Open(previewRoot,"--profile","Preview"))
            using(var app=new App(profile)){
                app.Opacity=0;app.ShowInTaskbar=false;app.Show();System.Threading.Thread.Sleep(40);Application.DoEvents();
                var map=(Map)app.Controls[0];
                var meter=app.Controls.OfType<Sidebar>().SelectMany(b=>b.Controls.OfType<NumericUpDown>()).Single(c=>c.AccessibleName=="Point fusion (m)");
                var edit=meter.Controls.OfType<TextBox>().Single();
                meter.Focus();
                edit.Text="0.";
                app.Save();
                Thread.Sleep(70);Application.DoEvents();
                Check(edit.Text=="0." && map.Engine.Gap==40,"scan and autosave preserve unfinished decimal");
                edit.Text="0.075";
                map.Focus();
                PumpUntil(()=>map.Engine.Gap==75,"commit decimal input");
                meter.Value=.040m;
                map.Meters.Checked=true;
                foreach(Control control in app.Controls)
                    foreach(Control btn in control.Controls)
                        if(btn.Text=="+  Add F1")((Button)btn).PerformClick();
                PumpUntil(()=>map.Sensors.Count==2 && map.Engine.Touches.Count==2,"multi-sensor preview");
                var down=typeof(Control).GetMethod("OnMouseDown",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                var move=typeof(Control).GetMethod("OnMouseMove",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                var up=typeof(Control).GetMethod("OnMouseUp",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                int x=map.Width/2,y=(int)(map.Height*.87);
                Action<System.Reflection.MethodInfo,int,int> mouse=(fn,u,v)=>fn.Invoke(map,new object[]{new MouseEventArgs(MouseButtons.Left,1,u,v,0)});
                mouse(down,x,y);mouse(move,x+30,y);mouse(up,x+30,y);
                Check(map.Selected==0 && map.Sensors[0].Pose.X>0,"marker drag");
                mouse(down,x+30,y-48);mouse(move,x+78,y);mouse(up,x+78,y);
                Check(Math.Abs(map.Sensors[0].Pose.Degrees-90)<2,"heading drag");
                var card=map.Sensors[0].Row;
                var numbers=card.Controls.OfType<NumericUpDown>().OrderBy(c=>c.Top).ThenBy(c=>c.Left).ToArray();
                var fields=numbers.Take(3).ToArray();
                Check(numbers.Length==7 && numbers[3].Top==numbers[4].Top && numbers[5].Top==numbers[6].Top,"sensor limits rows");
                numbers[3].Value=-90;numbers[4].Value=75;numbers[5].Value=.25m;numbers[6].Value=5.5m;
                PumpUntil(()=>map.Sensors[0].Filter.StartAngle==-90,"angle filter applied");
                var filter=map.Sensors[0].Filter;
                Check(filter.EndAngle==75 && filter.MinRange==250 && filter.Range==5500 && map.Sensors[1].Filter.Range==6000 && map.Sensors[1].Filter.StartAngle==-135,"independent sensor filters");
                Check(Map.ArmCaption(map.Sensors[0].Limits,true)=="Min -90°" &&
                    Map.ArmCaption(map.Sensors[0].Limits,false)=="Max +75°","arm labels follow sensor limits");
                Check(Map.ArmCaption(new ScanLimits(0,0,0,6000),true)=="Min/Max 0°","coincident arms");
                var encoded=map.Sensors[0].Encode();
                var legacy=new ScanLimits(-45,80,500,4000);
                var restored=Sensor.Decode(encoded,legacy).Limits;
                Check(restored.Start==-90 && restored.End==75 && restored.Near==250 && restored.Far==5500,"sensor limits saved");
                Check(Sensor.Decode(string.Join("|",encoded.Split('|').Take(6)),legacy).Limits.Equals(legacy),"legacy limits inherited");
                Check(fields.Length==3 && fields[0].Value>0 && Math.Abs(fields[2].Value-90)<2,"drag updates card");
                Check(fields.All(c=>c.Top==fields[0].Top) && fields[0].Increment==.001m,"compact meter fields");
                fields[0].Value=-.125m;fields[1].Value=.210m;fields[2].Value=-32.5m;
                var pose=map.Sensors[0].Pose;
                Check(pose.X==-125 && pose.Y==210 && pose.Degrees==-32.5,"numeric position and rotation");
                Check(map.SensorCaption(map.Sensors[0]).StartsWith("(2.275, 3.490) m\n-32.5°"),"sensor outside box");
                map.CenteredX=map.CenteredY=map.Engine.FlipX=map.Engine.FlipY=true;
                Check(map.SensorCaption(map.Sensors[0]).StartsWith("(0.125, -1.840) m\n-32.5°") &&
                    fields[0].Value==-.125m && fields[1].Value==.210m,"box labels follow flips while sidebar remains absolute");
                map.CenteredX=map.CenteredY=map.Engine.FlipX=map.Engine.FlipY=false;
                var locked=card.Parent.Parent.Controls.OfType<CheckBox>().Single(c=>c.AccessibleName=="Lock sensor positions");
                Check(map.Meters.Parent==locked.Parent && map.Meters.Top==locked.Top && map.Meters.Left>=locked.Right,"sensor toggles share row");
                locked.Checked=true;Check(fields.All(c=>!c.Enabled),"lock sensor fields");locked.Checked=false;
                Check(card.Controls.OfType<Button>().Any(c=>c.Text=="Remove" && c.Enabled),"per sensor removal");
                map.Sensors[0].Pose=Map.DefaultPose(0);card.SyncPose();map.SelectSensor(1);
                var previousArea=map.Engine.Area;
                mouse(down,270,250);mouse(move,60,100);mouse(up,60,100);
                Check(map.Engine.Area==previousArea,"unarmed drag leaves box unchanged");
                app.Controls.OfType<Sidebar>().SelectMany(b=>b.Controls.OfType<Button>()).Single(b=>b.Text=="Draw box").PerformClick();
                mouse(down,270,250);mouse(move,60,100);mouse(up,60,100);
                Check(!map.Picking && map.Engine.Area!=previousArea && map.Engine.Area.Corners[0].X<map.Engine.Area.Corners[2].X &&
                    map.Engine.Area.Corners[0].Y>map.Engine.Area.Corners[2].Y,"reverse box drag");
                Check(Math.Abs(map.GridSize.X/map.GridSize.Y-210.0/150)<.001,"drag determines grid size");
                var drawn=map.Engine.Area;
                var key=typeof(Control).GetMethod("OnKeyDown",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                map.Focus();
                key.Invoke(app,new object[]{new KeyEventArgs(Keys.F)});
                var tl=map.ScreenPoint(drawn.Corners[0]);var br=map.ScreenPoint(drawn.Corners[2]);
                Check(map.Engine.Area==drawn && Math.Abs(tl.X+br.X-map.Width)<.01 && Math.Abs(tl.Y+br.Y-map.Height)<.01 &&
                    tl.X>=69 && tl.Y>=84 && (tl.X<71 || tl.Y<86),"F fits and centers the box");
                map.ResetView();
                fields[0].Focus();
                key.Invoke(app,new object[]{new KeyEventArgs(Keys.F)});
                Check(Math.Abs(map.ScreenPoint(drawn.Corners[0]).X-60)<.01,"F ignores numeric editing");
                map.Engine.Area=previousArea;map.CancelBox();
                Check(map.GridPosition(new Point2(1,1)).Distance(new Point2(4.8,3.3))<.001,"physical box in meters");
                var flips=app.Controls.OfType<Sidebar>().SelectMany(b=>b.Controls.OfType<CheckBox>()).Where(c=>c.Text.StartsWith("Flip ")).ToDictionary(c=>c.Text);
                flips["Flip X"].Checked=true;
                Check(map.GridPosition(new Point2(1,1)).Distance(new Point2(0,3.3))<.001,"flip X only");
                flips["Flip X"].Checked=false;
                map.CenteredX=true;
                Check(map.GridPosition(new Point2(0,0)).Distance(new Point2(-2.4,0))<.001,"independent axis ranges");
                map.CenteredY=true;
                Check(map.GridPosition(new Point2(1,1)).Distance(new Point2(2.4,1.65))<.001,"half span centered");
                flips["Flip Y"].Checked=true;
                Check(map.GridPosition(new Point2(1,1)).Distance(new Point2(2.4,-1.65))<.001,"flip centered Y only");
                flips["Flip Y"].Checked=false;
                map.CenteredY=false;
                map.CenteredX=false;
                foreach(int width in new[]{940,1110,1360}){
                    app.ClientSize=new Size(width,width==940?560:800);
                    app.PerformLayout();
                    Control left=null,right=null;
                    foreach(Control panel in app.Controls){
                        if(panel.Dock==DockStyle.Left)left=panel;
                        if(panel.Dock==DockStyle.Right)right=panel;
                    }
                    var topBar=app.Controls.OfType<ScanHeader>().Single();
                    Check(topBar.Width==app.ClientSize.Width && topBar.Height==44 && map.Top==topBar.Bottom,"full-width single line header");
                    var tabs=app.Controls.OfType<SidebarTab>().ToArray();
                    int startWidth=map.Width;
                    Check(tabs.Length==2 && left.Right+tabs[0].Width==map.Left && map.Right+tabs[1].Width==right.Left,"two sidebar tabs");
                    var footer=app.Controls.OfType<Panel>().Single(c=>c.Dock==DockStyle.Bottom);
                    var actions=footer.Controls.OfType<Panel>().Single();
                    var save=actions.Controls.OfType<Button>().Single(c=>c.Text=="Save settings as...");
                    var open=actions.Controls.OfType<Button>().Single(c=>c.Text=="Open settings...");
                    var pathLabel=actions.Controls.OfType<Label>().Single();
                    Check(pathLabel.Text.EndsWith(profile.FileName) && pathLabel.Right<open.Left && open.Right<save.Left && save.Right==actions.Width-10 && footer.Width==app.ClientSize.Width,"footer settings alignment");
                    foreach(var tab in tabs)tab.PerformClick();
                    Check(footer.Visible && actions.Visible && footer.Width==app.ClientSize.Width,"settings stay visible");
                    Check(!left.Visible && !right.Visible && map.Width==startWidth+left.Width+right.Width,"hide both sidebars");
                    foreach(var tab in tabs)tab.PerformClick();
                    Check(left.Visible && right.Visible && map.Width==startWidth,"restore sidebars");
                    foreach(var group in new Control[]{left,right,card})
                        foreach(Control c in group.Controls)
                            if(c is Label || c is NumericUpDown || c is ComboBox || c is ButtonBase || c is TextBox)
                                Check(!string.IsNullOrEmpty(c.AccessibleDescription),"Missing tooltip "+c.Text+" "+c.AccessibleName);
                    Check(left.Controls.Cast<Control>().Any(c=>c.Text=="Connect all") &&
                          right.Controls.Cast<Control>().Any(c=>c.Text=="Width (m)"),"sidebar groups");
                    var signal=right.Controls.OfType<Label>().Single(c=>c.Text=="Min intensity (0–255)");
                    Check(TextRenderer.MeasureText(signal.Text,signal.Font).Width<=signal.Width,"intensity range fits");
                    foreach(var name in new[]{"Position smoothing (%)","Size smoothing (%)","Multi-sensor merge (m)","Frame match (m)"}){
                        var label=right.Controls.OfType<Label>().Single(c=>c.Text==name);
                        Check(TextRenderer.MeasureText(label.Text,label.Font).Width<=label.Width,name+" fits");
                    }
                    var limits=right.Controls.OfType<NumericUpDown>().Where(c=>c.AccessibleName!=null).ToDictionary(c=>c.AccessibleName);
                    foreach(var names in new[]{"Min width (m)|Max width (m)"}){
                        var pair=names.Split('|');
                        var lo=limits[pair[0]];var hi=limits[pair[1]];
                        Check(lo.Top==hi.Top && lo.Right<hi.Left && hi.Right==limits["Point fusion (m)"].Right,"aligned limits");
                    }
                    foreach(var bar in new[]{(Panel)left,(Panel)right}){
                        var headings=bar.Controls.OfType<SectionHeader>().ToArray();
                        Check(headings.Length==(bar==left?2:4),"all sidebar sections have toggles");
                        bar.AutoScrollPosition=new Point(0,200);
                        foreach(var h in headings)h.Checked=false;
                        Check(bar.Controls.Cast<Control>().All(c=>c.Visible==(c is SectionHeader)),"collapse all fields");
                        Check(headings[1].Top==headings[0].Bottom+6 && (headings.Length==2 || headings[2].Top==headings[1].Bottom+6),"reflow");
                        headings[1].Checked=true;
                        Check(!headings[0].Checked && (headings.Length==2 || (!headings[2].Checked && headings[2].Top>headings[1].Bottom+6)),"independent sections");
                        foreach(var h in headings)h.Checked=true;
                        bar.AutoScrollPosition=Point.Empty;
                        Check(bar.Controls.Cast<Control>().All(c=>c.Visible),"restore fields");
                    }
                    Check(!((Panel)left).HorizontalScroll.Visible && !((Panel)right).HorizontalScroll.Visible,"sidebar widths "+string.Join(" / ",new[]{left,right}.Select(bar=>bar.ClientSize.Width+" max "+bar.Controls.Cast<Control>().Max(c=>c.Right)+" scroll "+((Panel)bar).HorizontalScroll.Visible)));
                }
                var list=(Panel)map.Sensors[0].Row.Parent;
                var add=list.Parent.Controls.OfType<Button>().Single(b=>b.Text=="+  Add F1");
                int originalTop=add.Top;
                var connectAll=list.Parent.Controls.OfType<Button>().Single(b=>b.Text=="Connect all");
                Check(connectAll.Top==add.Top && connectAll.Left>add.Right &&
                    connectAll.Width>TextRenderer.MeasureText("Disconnect all",connectAll.Font).Width,"shared sensor action row");
                for(int count=3;count<=4;count++){
                    add.PerformClick();
                    Check(map.Sensors.All(s=>s.Row.Width==list.ClientSize.Width),"full width sensor rows");
                    Check(map.Sensors.Count==count && !list.VerticalScroll.Visible &&
                        map.Sensors.All(s=>s.Row.Top>=0 && s.Row.Bottom<=list.ClientSize.Height),"visible sensor rows");
                    Check(add.Top>list.Bottom && connectAll.Top==add.Top,"controls below list");
                }
                var align=list.Parent.Controls.OfType<Button>().Single(b=>b.Text=="Auto-align");
                Check(align.Top==connectAll.Top && align.Left>connectAll.Right,"alignment button position");
                PumpUntil(()=>map.Sensors.All(s=>s.Online),"all demo inputs active");
                var capture=app.Controls.OfType<Sidebar>().SelectMany(b=>b.Controls.OfType<Button>()).Single(b=>b.Text=="Capture all backgrounds");
                capture.PerformClick();
                Check(map.Sensors.All(s=>s.Filter.Remaining>0),"one click starts all sensors");
                PumpUntil(()=>map.Sensors.All(s=>s.Filter.Background!=null),"all backgrounds captured");
                Check(map.Sensors.Select(s=>s.Filter.Background).Distinct().Count()==4,"separate backgrounds");
                capture.PerformClick();capture.PerformClick();
                Check(map.Sensors.All(s=>s.Filter.Remaining==0 && s.Filter.Background!=null),"cancel keeps previous backgrounds");
                capture.Parent.Controls.OfType<Button>().Single(b=>b.Text=="Clear all live backgrounds").PerformClick();
                Check(map.Sensors.All(s=>s.Filter.Background==null),"clear all live backgrounds");
                map.Sensors[1].Pose=new Placement(140,3900,170);
                var fixedPose=map.Sensors[0].Pose;
                var fixedBox=map.Engine.Area;
                // Use the same scene on each run instead of a timing-dependent moving target.
                for(int i=0;i<map.Sensors.Count;i++)map.Sensors[i].Previous=Map.Demo(0,Map.DefaultPose(i));
                map.Sensors[0].Scan=fixedPose.Transform(map.Sensors[0].Previous);
                align.PerformClick();
                PumpUntil(()=>align.Enabled,"alignment complete");
                Check(map.Sensors[0].Pose.Equals(fixedPose) && map.Engine.Area==fixedBox,"anchor and box preserved");
                Check(Math.Abs(map.Sensors[1].Pose.Y-4100)<60 && Math.Abs(map.Sensors[1].Pose.X)<60,"align button applied");
                var compact=map.Sensors[1].Row;
                var disclosure=compact.Controls.OfType<SectionHeader>().Single();
                disclosure.Checked=false;
                Check(compact.Controls.Cast<Control>().Count(c=>c.Visible)==3 && map.Sensors[1].Online &&
                    list.Height==3*SensorRow.Pitch+42 && map.Sensors[2].Row.Top==compact.Bottom+4,"compact sensor header");
                using(var image=new Bitmap(app.Width,app.Height)){
                    var rightBar=app.Controls.OfType<Sidebar>().Single(b=>b.Dock==DockStyle.Right);
                    var gridToggle=rightBar.Controls.OfType<CheckBox>().Single(c=>c.Text=="Show box grid");
                    gridToggle.Checked=false;
                    foreach(var mode in rightBar.Controls.OfType<ComboBox>())mode.SelectedIndex=1;
                    Check(!map.GridVisible && map.CenteredX && map.CenteredY,"hidden centered grid");
                    app.DrawToBitmap(image,new Rectangle(0,0,image.Width,image.Height));image.Save("bin/preview.png");
                    gridToggle.Checked=true;
                }
                disclosure.Checked=true;
                Check(compact.Height==SensorRow.Pitch-4 && list.Height==4*SensorRow.Pitch,"restore sensor row");
                add.PerformClick();
                Check(!list.HorizontalScroll.Visible && map.Sensors.All(s=>s.Row.Width==list.ClientSize.Width),"full width scrolling rows");
                Check(list.VerticalScroll.Visible && list.Height==4*SensorRow.Pitch,"scroll from fifth sensor");
                map.Sensors.RemoveRange(2,3);app.RefreshSensors(0);
                Check(!list.VerticalScroll.Visible && add.Top==originalTop,"list shrinks after removal");
                var leftBar=(Sidebar)list.Parent;
                leftBar.Controls.OfType<SectionHeader>().First().Checked=false;
                var addUdp=leftBar.Controls.OfType<Button>().Single(b=>b.Text=="Add target");
                var viewJson=leftBar.Controls.OfType<Button>().Single(b=>b.Text=="View JSON");
                Check(viewJson.Top==addUdp.Top && viewJson.Left>addUdp.Right,"JSON button in UDP row");
                viewJson.PerformClick();
                var preview=app.OwnedForms.OfType<JsonPreview>().Single();
                viewJson.PerformClick();
                Check(app.OwnedForms.OfType<JsonPreview>().Count()==1,"reuse preview window");
                preview.Close();
                for(int i=0;i<3;i++)addUdp.PerformClick();
                var targetPanel=leftBar.Controls.OfType<Panel>().Single(p=>p!=list);
                Check(targetPanel.Controls.Count==4 && !targetPanel.VerticalScroll.Visible && targetPanel.Bottom<=addUdp.Top,"four target rows");
                using(var view=new Bitmap(leftBar.Width,leftBar.Height)){
                    leftBar.DrawToBitmap(view,leftBar.ClientRectangle);view.Save("bin/targets.png");
                }
                var last=targetPanel.Controls[3];
                var port=last.Controls.OfType<TextBox>().Single(t=>t.AccessibleName=="UDP port");
                port.Text="7000";
                bool duplicate=false;
                try{app.Endpoints();}catch(ArgumentException){duplicate=true;}
                Check(duplicate,"duplicate target blocked");
                last.Controls.OfType<Button>().Single().PerformClick();
                Check(app.Endpoints().Length==3 && targetPanel.Bottom<=addUdp.Top,"remove target");
                leftBar.Controls.OfType<SectionHeader>().First().Checked=true;
                RowFailure(app,map);
            }
            foreach(var file in Directory.GetFiles(previewRoot))File.Delete(file);
            Directory.Delete(previewRoot);
            Application.DoEvents();Thread.Sleep(250);Application.DoEvents();
            Console.WriteLine("All checks passed");return 0;
        }catch(Exception e){Console.Error.WriteLine(e.ToString().Replace(Environment.NewLine," "));return 1;}
    }
}


