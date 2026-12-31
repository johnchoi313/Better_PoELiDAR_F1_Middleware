using System;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.IO;
using System.Windows.Forms;
using SxL.Lidar;

class Checks
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static byte[] Packet(int i)
    {
        var b=new byte[22];b[4]=(byte)i;b[6]=2;b[16]=250;b[18]=100;b[20]=65;return b;
    }
    static void Network()
    {
        var listener=new TcpListener(IPAddress.Loopback,2105);
        var f=new F1();
        listener.Start();
        try{
            f.Start(IPAddress.Loopback);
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
                for(int i=0;i<8;i++)sender.Send(Packet(i),22,new IPEndPoint(IPAddress.Loopback,port));
                Check(SpinWait.SpinUntil(()=>f.Latest!=null,1500),f.Status);
                Check(f.Latest.Length==16 && f.Latest[0].Mm==500 && f.Latest[0].Intensity==65,"decode");
                f.Stop();Check(f.Wait(1200),"stop");
                Check(reader.ReadLine().Contains("scan/stopStreaming"),"stop command");
            }
        }finally{f.Stop();listener.Stop();}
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
        d.Process(empty);Check(d.Touches.Count==2,"hold");
        d.Process(empty);Check(d.Touches.Count==0,"release");
        d.Delay=d.Hold=0;d.MinWidth=500;d.Process(a);Check(d.Touches.Count==0,"width");
        d.MinWidth=0;d.StartAngle=0;d.Process(a);Check(d.Touches.Count==1,"angle");
        d.StartAngle=-135;d.Learn(2);d.Process(a);Check(d.Remaining==1,"learning");
        d.Process(a);d.Process(a);Check(d.Touches.Count==0 && d.Background!=null,"learned");
    }
    [STAThread] static int Main()
    {
        try{
            var decoder=new SxL.Lidar.Decoder();
            for(int i=0;i<8;i++)if(i!=3)Check(decoder.Push(Packet(i))==null,"partial scan");
            Check(decoder.Push(new byte[3])==null,"short packet");
            for(int i=0;i<8;i++)Check((decoder.Push(Packet(i))!=null)==(i==7),"resync");
            var surface=new Surface(new Point2(0,0),new Point2(4,0),new Point2(3,2),new Point2(1,2));
            Point2 uv;
            Check(surface.Project(new Point2(2,4.0/3),out uv)&&uv.Distance(new Point2(.5,.5))<.00001,"perspective");
            var d=new Detector();
            d.Process(Map.Demo(0));Check(d.Touches.Count==2,"demo");
            int id=d.Touches[0].Id;
            d.Process(Map.Demo(.03));Check(d.Touches[0].Id==id,"tracking");
            using(var sink=new UdpClient(new IPEndPoint(IPAddress.Loopback,0)))
            using(var output=new Output(IPAddress.Loopback,((IPEndPoint)sink.Client.LocalEndPoint).Port)){
                sink.Client.ReceiveTimeout=1000;
                var ep=new IPEndPoint(IPAddress.Any,0);output.Send(d);
                string json=Encoding.UTF8.GetString(sink.Receive(ref ep));Console.WriteLine(json);
                Check(json==d.Json(1) && json.Contains("\"y\":0."),"UDP");
                d.Background=Map.Demo(.03);d.Process(Map.Demo(.03));output.Send(d);
                Check(Encoding.UTF8.GetString(sink.Receive(ref ep))=="{\"frame\":2,\"touches\":[]}","clear");
            }
            Network();Settings();Filters();
            Application.EnableVisualStyles();
            using(var app=new App()){
                app.Opacity=0;app.ShowInTaskbar=false;app.Show();System.Threading.Thread.Sleep(40);Application.DoEvents();
                var map=(Map)app.Controls[0];
                map.Meters.Checked=true;map.Scan=Map.Demo(0);map.Engine.Process(map.Scan);
                using(var image=new Bitmap(app.Width,app.Height)){
                    app.DrawToBitmap(image,new Rectangle(0,0,image.Width,image.Height));image.Save("bin/preview.png");
                }
            }
            Console.WriteLine("All checks passed");return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}


