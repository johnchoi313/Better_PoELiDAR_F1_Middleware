using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

static class SensorDiscovery
{
    const string Prefix="192.168.10.";
    internal static IPAddress[] Candidates(IEnumerable<IPAddress> local)
    {
        var own=new HashSet<IPAddress>(local.Where(ip=>ip.AddressFamily==AddressFamily.InterNetwork));
        if(!own.Any(ip=>ip.ToString().StartsWith(Prefix,StringComparison.Ordinal)))
            throw new InvalidOperationException("No active adapter on 192.168.10.x. Check the Ethernet cable and PC address.");
        return Enumerable.Range(1,254).Select(i=>IPAddress.Parse(Prefix+i)).Where(ip=>!own.Contains(ip)).ToArray();
    }
    internal static IPAddress[] LocalCandidates()
    {
        return Candidates(NetworkInterface.GetAllNetworkInterfaces()
            .Where(n=>n.OperationalStatus==OperationalStatus.Up && n.Supports(NetworkInterfaceComponent.IPv4))
            .SelectMany(n=>n.GetIPProperties().UnicastAddresses).Select(a=>a.Address));
    }
    internal static async Task<IPAddress> PingOne(IPAddress ip)
    {
        try{
            using(var ping=new Ping()){
                var reply=await ping.SendPingAsync(ip,1000).ConfigureAwait(false);
                if(reply.Status==IPStatus.Success && ip.Equals(reply.Address))return ip;
            }
        }catch(PingException){return null;}
        return null;
    }
}

partial class App
{
    Button pingButton,repliesButton;
    readonly List<IPAddress> replies=new List<IPAddress>();
    CancellationTokenSource discovery;
    void DiscoveryControls()
    {
        pingButton=ActionButton("Ping subnet",delegate{
            if(discovery!=null){discovery.Cancel();return;}
            StartDiscovery();
        });
        pingButton.Width=119;
        row=pingButton.Top;
        repliesButton=ActionButton("Replies (0) ▾",ShowReplies);
        repliesButton.SetBounds(pingButton.Right+6,pingButton.Top,119,33);
        repliesButton.Enabled=false;
        pingButton.Font=repliesButton.Font=SystemFonts.MessageBoxFont;
        Disposed+=delegate{CancelDiscovery();};
    }
    void CancelDiscovery()
    {
        if(discovery!=null)discovery.Cancel();
    }
    async void StartDiscovery()
    {
        try{
            var addresses=SensorDiscovery.LocalCandidates();
            await PingSubnet(addresses,SensorDiscovery.PingOne);
        }catch(Exception e){
            if(!IsDisposed){
                warning=e.Message;
                repliesButton.Text="Check network";
                repliesButton.Enabled=false;
                tips.Set(e.Message,pingButton);
            }
        }
    }
    internal async Task PingSubnet(IPAddress[] addresses,Func<IPAddress,Task<IPAddress>> ping)
    {
        if(discovery!=null)return;
        using(var current=new CancellationTokenSource()){
            discovery=current;
            tips.Set("Ping 192.168.10.1 through .254, skipping this PC. Click again to cancel.",pingButton);
            replies.Clear();
            repliesButton.Text="Replies (0) ▾";
            repliesButton.Enabled=false;
            try{
                const int batch=16;
                for(int i=0;i<addresses.Length;i+=batch){
                    pingButton.Text="Cancel "+(i*100/addresses.Length)+"%";
                    var results=await Task.WhenAll(addresses.Skip(i).Take(batch).Select(ping));
                    if(current.IsCancellationRequested || IsDisposed)return;
                    replies.AddRange(results.Where(ip=>ip!=null));
                    repliesButton.Text="Replies ("+replies.Count+") ▾";
                    repliesButton.Enabled=replies.Count>0;
                }
                warning=replies.Count==0?"No ping replies on 192.168.10.x. Some devices ignore ping.":
                    replies.Count+" ping replies. Open Replies to select an address.";
            }finally{
                discovery=null;
                if(!IsDisposed)pingButton.Text="Ping subnet";
            }
        }
    }
    void ShowReplies()
    {
        var menu=new ContextMenuStrip();
        menu.Items.Add("Ping replies • device type unknown").Enabled=false;
        foreach(var ip in replies){
            var item=menu.Items.Add(ip.ToString()+(SensorIndex(ip)>=0?"   •   Listed":"   •   Add"));
            item.Click+=delegate{ChooseReply(ip);};
        }
        menu.Closed+=delegate{if(!IsDisposed)BeginInvoke(new Action(menu.Dispose));else menu.Dispose();};
        menu.Show(repliesButton,new Point(0,repliesButton.Height));
    }
    int SensorIndex(IPAddress ip)
    {
        return map.Sensors.FindIndex(s=>{
            IPAddress existing;
            return IPAddress.TryParse(s.Address,out existing) && existing.Equals(ip);
        });
    }
    internal void ChooseReply(IPAddress ip)
    {
        if(busy){warning="Wait for the sensor operation to finish.";return;}
        int index=SensorIndex(ip);
        if(index>=0){SelectSensor(index);return;}
        index=map.Sensors.Count;
        map.Sensors.Add(new Sensor(ip.ToString(),Map.DefaultPose(index)));
        RefreshSensors(index);
        warning="Added "+ip+". Click Connect to check for an F1.";
    }
}
