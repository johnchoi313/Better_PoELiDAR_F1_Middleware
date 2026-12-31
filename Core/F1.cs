using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SxL.Lidar
{
    public class Decoder
    {
        int first=-1, previous=-1, count, blocks;
        Ray[] scan;
        public int Incomplete {get;private set;}
        void Discard(){if(blocks>0)Incomplete++;blocks=0;}
        public Ray[] Push(byte[] b)
        {
            if(b.Length<16) { Discard(); return null; }
            int index=b[4], n=b[6]+256*b[7];
            if(n==0 || n>1360 || b.Length<16+3*n) { Discard();return null; }
            // Learn zero- or one-based numbering at the first complete wrap.
            if(previous-index==7) first=index;
            if(index==0) first=0;
            previous=index;
            if(index==first)
            {
                Discard();scan=new Ray[8*n]; count=n;
            }
            else if(blocks==0 || index!=first+blocks || count!=n)
            {
                Discard(); return null;
            }
            for(int i=0;i<n;i++)
            {
                int k=blocks*n+i, j=16+i*2;
                scan[k]=new Ray((270.0*k/scan.Length-135)*Math.PI/180,
                    2*(b[j]+256*b[j+1]),b[16+2*n+i]);
            }
            if(++blocks<8)return null;
            blocks=0;return scan;
        }
    }

    public class F1
    {
        volatile bool stop;
        Thread worker;
        public volatile string Status="Idle";
        public volatile Ray[] Latest;
        public volatile int Frames, Incomplete, Rays;

        public void Start(IPAddress ip)
        {
            if(worker!=null && worker.IsAlive)throw new InvalidOperationException("Already running");
            stop=false;
            worker=new Thread(new ThreadStart(delegate {
                while(!stop)
                {
                    try { Read(ip); }
                    catch(Exception ex) { Status=ex.Message; }
                    Latest=null;
                    for(int i=0;i<20 && !stop;i++)Thread.Sleep(100);
                }
                Status="Stopped";
            }));
            worker.IsBackground=true; worker.Start();
        }
        public void Stop() { stop=true; }
        public bool Wait(int ms) { return worker==null || worker.Join(ms); }

        static void Command(NetworkStream stream,string method,int id)
        {
            string args=id==0?",\"params\":{\"entry\":\"transport.oob.targetPort\"}":"";
            byte[] msg=Encoding.ASCII.GetBytes("{\"jsonrpc\":\"2.0\",\"method\":\""+method+"\""+args+",\"id\":"+id+"}\r\n");
            stream.Write(msg,0,msg.Length);
        }
        void Read(IPAddress ip)
        {
            Status="Connecting to "+ip;
            using(var tcp=new TcpClient())
            {
                var pending=tcp.BeginConnect(ip,2105,null,null);
                using(var wait=pending.AsyncWaitHandle)
                {
                    if(!wait.WaitOne(2000))throw new IOException("TCP connection timed out");
                    tcp.EndConnect(pending);
                }
                if(stop)return;
                tcp.ReceiveTimeout=1500; tcp.SendTimeout=500;
                NetworkStream stream=tcp.GetStream();
                Command(stream,"settings/get",0);
                var line=new StringBuilder();
                while(line.Length<4096)
                {
                    int c=stream.ReadByte();
                    if(c<0 || c=='\n' || c=='}')break;
                    line.Append((char)c);
                }
                Match m=Regex.Match(line.ToString(),"\"result\"\\s*:\\s*\"?(\\d+)");
                int port;
                if(!int.TryParse(m.Groups[1].Value,out port) || port<1 || port>65535)
                    throw new IOException("No valid UDP port in F1 response");
                using(var udp=new UdpClient(port))
                {
                    udp.Client.ReceiveTimeout=250;
                    if(stop)return;
                    Command(stream,"scan/startStreaming",1);
                    try
                    {
                        Status="Listening on UDP "+port;
                        var decoder=new Decoder();
                        int prior=Incomplete;
                        var from=new IPEndPoint(IPAddress.Any,0);
                        var age=System.Diagnostics.Stopwatch.StartNew();
                        while(!stop)
                        {
                            if(age.ElapsedMilliseconds>2000)throw new IOException("No complete scan on UDP "+port);
                            byte[] packet;
                            try { packet=udp.Receive(ref from); }
                            catch(SocketException e){if(e.SocketErrorCode==SocketError.TimedOut)continue;throw;}
                            if(!from.Address.Equals(ip))continue;
                            var frame=decoder.Push(packet);
                            Incomplete=prior+decoder.Incomplete;
                            if(frame!=null){Frames++;Rays+=frame.Length;Latest=frame;age.Restart();Status="Live   /   UDP "+port;}
                        }
                    }
                    finally
                    {
                        Command(stream,"scan/stopStreaming",2);
                        tcp.Client.Shutdown(SocketShutdown.Send);
                        tcp.ReceiveTimeout=150;
                        try { for(int i=0;i<4096 && stream.ReadByte()>=0;i++){} }
                        catch(IOException) {}
                    }
                }
            }
        }
    }

    public class Output : IDisposable
    {
        readonly UdpClient socket=new UdpClient();
        long frame;
        public Output(IPAddress ip,int port) { socket.Connect(ip,port); }
        public void Send(Detector detector)
        {
            byte[] data=Encoding.UTF8.GetBytes(detector.Json(++frame));
            socket.Send(data,data.Length);
        }
        public void Dispose() { socket.Close(); }
    }
}
