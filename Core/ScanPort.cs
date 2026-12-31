using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace SxL.Lidar
{
    // One listener per target port. Never mix blocks from different F1s.
    sealed class ScanPort : IDisposable
    {
        static readonly Dictionary<int,Listener> ports=new Dictionary<int,Listener>();
        sealed class Listener
        {
            public readonly UdpClient Socket;
            public readonly Dictionary<IPAddress,ScanPort> Sources=new Dictionary<IPAddress,ScanPort>();
            public Listener(int port)
            {
                Socket=new UdpClient(port);
                new Thread(Receive){IsBackground=true}.Start();
            }
            void Receive()
            {
                var from=new IPEndPoint(IPAddress.Any,0);
                try{
                    while(true){
                        byte[] packet=Socket.Receive(ref from);
                        lock(ports){
                            ScanPort source;
                            if(Sources.TryGetValue(from.Address,out source))source.queue.TryAdd(packet);
                        }
                    }
                }catch(ObjectDisposedException){}
                catch(SocketException){
                    // A timed-out F1 worker will reconnect with a fresh listener.
                    lock(ports){
                        int key=-1;
                        foreach(var pair in ports)if(pair.Value==this)key=pair.Key;
                        if(key!=-1)ports.Remove(key);
                    }
                }
            }
        }
        readonly BlockingCollection<byte[]> queue=new BlockingCollection<byte[]>(64);
        readonly Listener listener;
        readonly IPAddress ip;
        readonly int port;
        public ScanPort(int port,IPAddress ip)
        {
            this.port=port;this.ip=ip;
            lock(ports){
                if(!ports.TryGetValue(port,out listener))ports[port]=listener=new Listener(port);
                if(listener.Sources.ContainsKey(ip))throw new InvalidOperationException("Duplicate F1 address");
                listener.Sources.Add(ip,this);
            }
        }
        public bool Receive(out byte[] packet){return queue.TryTake(out packet,250);}
        public void Dispose()
        {
            lock(ports){
                listener.Sources.Remove(ip);
                if(listener.Sources.Count==0){
                    Listener current;
                    if(ports.TryGetValue(port,out current) && listener==current)ports.Remove(port);
                    listener.Socket.Close();
                }
                queue.Dispose();
            }
        }
    }
}
