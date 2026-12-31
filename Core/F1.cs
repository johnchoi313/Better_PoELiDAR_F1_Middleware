using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SxL.Lidar
{
    static class Counters
    {
        // Totals saturate. Sequence numbers wrap to one, keeping zero reserved.
        public static long Add(long total,long delta){return total>=long.MaxValue-delta?long.MaxValue:total+delta;}
        public static long Next(long value){return value==long.MaxValue?1:value+1;}
    }

    public class Decoder
    {
        int first=-1, previous=-1, count, blocks;
        Ray[] scan;
        public long Incomplete {get;private set;}
        void Discard(){if(blocks>0)Incomplete=Counters.Add(Incomplete,1);blocks=0;}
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
        public volatile string Error;
        public volatile Ray[] Latest;
        // One receive thread writes the totals. UI readers also need atomic access on x86.
        long frames,incomplete,rays;
        public long Frames { get { return Interlocked.Read(ref frames); } }
        public long Incomplete { get { return Interlocked.Read(ref incomplete); } }
        public long Rays { get { return Interlocked.Read(ref rays); } }

        internal const int DefaultPort=2105;
        public void Start(IPAddress ip) { Start(ip,DefaultPort); }
        internal void Start(IPAddress ip,int port)
        {
            if(worker!=null && worker.IsAlive)throw new InvalidOperationException("Already running");
            stop=false;
            worker=new Thread(new ThreadStart(delegate {
                while(!stop)
                {
                    try { Read(ip,port); }
                    catch(Exception ex) { Error=Status=ex.Message; }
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
        void Read(IPAddress ip,int portNumber)
        {
            Status="Connecting to "+ip;
            using(var tcp=new TcpClient())
            {
                var pending=tcp.BeginConnect(ip,portNumber,null,null);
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
                var deadline=System.Diagnostics.Stopwatch.StartNew();
                while(!stop && line.Length<4096 && deadline.ElapsedMilliseconds<2000)
                {
                    int c=stream.ReadByte();
                    if(c<0 || c=='\n' || c=='}')break;
                    line.Append((char)c);
                }
                Match m=Regex.Match(line.ToString(),"\"result\"\\s*:\\s*\"?(\\d+)");
                int port;
                if(!int.TryParse(m.Groups[1].Value,out port) || port<1 || port>65535)
                    throw new IOException("No valid UDP port in F1 response");
                using(var udp=new ScanPort(port,ip))
                {
                    if(stop)return;
                    Command(stream,"scan/startStreaming",1);
                    try
                    {
                        Status="Listening on UDP "+port;
                        var decoder=new Decoder();
                        long prior=Incomplete;
                        var age=System.Diagnostics.Stopwatch.StartNew();
                        while(!stop)
                        {
                            if(age.ElapsedMilliseconds>2000)throw new IOException("No complete scan on UDP "+port);
                            byte[] packet;
                            if(!udp.Receive(out packet))continue;
                            var frame=decoder.Push(packet);
                            Interlocked.Exchange(ref incomplete,Counters.Add(prior,decoder.Incomplete));
                            if(frame!=null){
                                Interlocked.Exchange(ref frames,Counters.Add(Frames,1));
                                Interlocked.Exchange(ref rays,Counters.Add(Rays,frame.Length));
                                Latest=frame;Error=null;age.Restart();Status="Live   /   UDP "+port;
                            }
                        }
                    }
                    finally
                    {
                        Command(stream,"scan/stopStreaming",2);
                        tcp.Client.Shutdown(SocketShutdown.Send);
                        tcp.ReceiveTimeout=150;
                        deadline.Restart();
                        try { for(int i=0;i<4096 && deadline.ElapsedMilliseconds<200 && stream.ReadByte()>=0;i++){} }
                        catch(IOException) {}
                    }
                }
            }
        }
    }

    public class Output : IDisposable
    {
        sealed class Target
        {
            public IPEndPoint Address;
            public UdpClient Socket;
            public long RetryAt;
            public string Error;
        }
        readonly Target[] targets;
        public string LastJson { get; private set; }
        public string Error {get;private set;}
        long frame;
        public Output(IPAddress ip,int port):this(new IPEndPoint(ip,port)){}
        public Output(params IPEndPoint[] addresses)
        {
            if(addresses.Length==0)throw new ArgumentException("Specify a UDP destination.");
            targets=Array.ConvertAll(addresses,ep=>new Target{Address=ep});
        }
        public void TrySend(Detector detector,long now,bool release=false)
        {
            frame=Counters.Next(frame);
            string json=detector.Json(frame,release);
            var data=Encoding.UTF8.GetBytes(json);
            Error=null;
            foreach(var target in targets){
                if(now>=target.RetryAt){
                    try{
                        if(target.Socket==null){
                            target.Socket=new UdpClient();
                            target.Socket.Client.SendTimeout=150;
                        }
                        target.Socket.Send(data,data.Length,target.Address);
                        LastJson=json;
                        target.Error=null;
                    }catch(SocketException e){
                        target.Error=target.Address+"   /   "+e.Message;
                        target.RetryAt=now+1000;
                        if(target.Socket!=null)target.Socket.Close();
                        target.Socket=null;
                    }
                }
                if(Error==null)Error=target.Error;
            }
        }
        public void Send(Detector detector,bool release=false)
        {
            foreach(var target in targets)target.RetryAt=0;
            TrySend(detector,0,release);
        }
        public void Dispose()
        {
            foreach(var target in targets)if(target.Socket!=null)target.Socket.Close();
        }
    }
}
