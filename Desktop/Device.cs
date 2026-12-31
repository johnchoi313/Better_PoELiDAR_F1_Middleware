using System;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.IO;
using System.Text;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Threading.Tasks;

class SettingsLink : IDisposable
{
    readonly TcpClient client=new TcpClient();
    readonly JavaScriptSerializer json=new JavaScriptSerializer();
    int id;
    public SettingsLink(IPAddress ip,int port=2105)
    {
        try{
            var result=client.BeginConnect(ip,port,null,null);
            using(var w=result.AsyncWaitHandle)
                if(!w.WaitOne(2200))throw new IOException("Connection timed out");
            client.EndConnect(result);
            client.ReceiveTimeout=1200;client.SendTimeout=700;
        }catch{client.Close();throw;}
    }
    public object Call(string method,string key=null,object value=null)
    {
        var req=new Dictionary<string,object>{{"jsonrpc","2.0"},{"method",method}};
        if(key!=null){
            var args=new Dictionary<string,object>{{"entry",key}};
            if(value!=null)args["value"]=value;
            req["params"]=args;
        }
        req["id"]=++id;
        var bytes=Encoding.UTF8.GetBytes(json.Serialize(req)+"\r\n");
        var stream=client.GetStream();
        stream.Write(bytes,0,bytes.Length);
        var buffer=new byte[32768];
        int depth=0,len=0;
        bool quoted=false,escaped=false;
        do{
            int c=stream.ReadByte();
            if(c<0 || len==buffer.Length)throw new IOException("Incomplete F1 response");
            buffer[len++]=(byte)c;
            if(escaped)escaped=false;
            else if(quoted && c=='\\')escaped=true;
            else if(c=='"')quoted=!quoted;
            else if(!quoted && c=='{')depth++;
            else if(!quoted && c=='}' && --depth==0)break;
        }while(true);
        var response=json.Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(buffer,0,len));
        if(!response.ContainsKey("id") || Convert.ToString(response["id"])!=id.ToString())
            throw new IOException("Unexpected F1 reply ID");
        if(response.ContainsKey("error") && response["error"]!=null)
            throw new InvalidOperationException(json.Serialize(response["error"]));
        object answer;
        if(!response.TryGetValue("result",out answer) || object.Equals(answer,false))
            throw new InvalidOperationException("Command rejected");
        return answer;
    }
    public void Dispose(){client.Close();}
}

class DevicePanel : Form
{
    static readonly string[] Keys={"scan.frequency","identity.serial","transport.oob.targetAddress",
        "transport.oob.targetPort","connectivity.network.ipv4.subnet","connectivity.network.ipv4.address"};
    static readonly string[] Names={"LiDAR speed (Hz)","Serial number","Target IPv4","Target UDP port","Subnet mask","Device IPv4"};
    readonly Control[] fields=new Control[6];
    readonly string[] original=new string[6];
    readonly IPAddress address;
    readonly TextBox report=new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical};
    readonly Button read=new StudioButton{Text="Read settings"}, apply=new StudioButton{Text="Apply changes"}, persist=new StudioButton{Text="Save to device"};
    bool busy;
    public string Frequency;
    public DevicePanel(IPAddress ip)
    {
        var tips=FieldHelp.Create(this);
        string[] help={
            "Number of scans per second. Higher rates can reduce the number of points per scan.",
            "Unique identifier reported by this LiDAR. Read-only.",
            "PC network address that receives raw scans from this sensor. Use the Ethernet adapter’s IPv4 address.",
            "Port on the PC receiving raw scans. This is separate from the JSON touch output port.",
            "Determines which addresses the LiDAR treats as local. An incorrect mask can interrupt communication.",
            "The LiDAR’s own IPv4 address. After changing it, update the address in its sensor row."};
        address=ip;
        Text="F1   /   Device settings";
        Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        ClientSize=new Size(480,525);FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=MinimizeBox=false;StartPosition=FormStartPosition.CenterParent;
        Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(24,35,49);ForeColor=Color.WhiteSmoke;
        Add(new Label{Text="F1    /    "+ip+"     •     Sensor configuration",ForeColor=Color.Turquoise},20,18,440,30);
        for(int i=0;i<6;i++){
            var label=new Label{Text=Names[i]};
            Add(label,20,60+37*i,172,26);
            var speed=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
            speed.Items.AddRange(new object[]{"10","15","20","25","30"});
            fields[i]=i==0?(Control)speed:new TextBox();
            fields[i].Enabled=false;
            Add(fields[i],196,56+37*i,260,26);
            tips.Set(help[i],label,fields[i]);
        }
        Add(new Label{Text="Hardware writes are experimental. Network changes can disconnect this sensor. Save makes device settings persistent."},20,280,440,54);
        Add(read,20,338,138,36);Add(apply,170,338,138,36);Add(persist,320,338,138,36);
        Add(report,20,390,438,115);
        tips.Set("Read current settings from the connected sensor.",read);
        tips.Set("Review and send changed values to this sensor.",apply);
        tips.Set("Store the applied settings on this sensor so they survive a power cycle.",persist);
        tips.Set("Device responses and configuration errors appear here.",report);
        foreach(Control c in Controls)
            if(c is Label && c.AccessibleDescription==null)tips.Set("These controls change the physical LiDAR. Record its current network settings before editing.",c);
        apply.Enabled=persist.Enabled=false;
        Shown+=delegate{Run(0);};
        read.Click+=delegate{Run(0);};apply.Click+=delegate{Run(1);};persist.Click+=delegate{Run(2);};
        FormClosing+=(s,e)=>e.Cancel=busy;
    }
    void Add(Control c,int x,int y,int w,int h)
    {
        c.SetBounds(x,y,w,h);
        if(c is Button){c.BackColor=Color.FromArgb(38,59,77);((Button)c).FlatStyle=FlatStyle.Flat;}
        Controls.Add(c);
    }
    static string Format(object v){return Convert.ToString(v,CultureInfo.InvariantCulture);}
    static object Parse(int i,string text)
    {
        int n;
        if(i==0 || i==3){
            if(!int.TryParse(text,out n)||n<1||n>65535)throw new ArgumentException("Invalid "+Names[i]);
            return n;
        }
        IPAddress ip;
        if(!IPAddress.TryParse(text,out ip)||ip.AddressFamily!=AddressFamily.InterNetwork||ip.ToString()!=text)
            throw new ArgumentException("Invalid "+Names[i]);
        if(i==4){
            string mask=string.Concat(ip.GetAddressBytes().Select(b=>Convert.ToString(b,2).PadLeft(8,'0')));
            if(mask.Contains("01")||!mask.Contains('1'))throw new ArgumentException("Invalid subnet mask");
        }
        return text;
    }
    async void Run(int mode)
    {
        if(busy)return;
        var changes=new Dictionary<int,object>();
        if(mode==1){
            try{
                for(int i=0;i<6;i++)
                    if(fields[i].Enabled && fields[i].Text!=original[i])changes.Add(i,Parse(i,fields[i].Text));
            }catch(Exception e){report.Text=e.Message;return;}
            if(changes.Count==0){report.Text="No changes.";return;}
        }
        if(mode!=0){
            string question=mode==2?"Persist all current settings on the F1? Unapplied edits are excluded.":
                "Apply to sensor "+address+"?\n"+string.Join("\n",changes.Select(x=>Names[x.Key]+"   "+original[x.Key]+" → "+x.Value))+
                "\nNetwork changes can interrupt access. Changes are sent individually.";
            if(MessageBox.Show(this,question,"Confirm device write",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        }
        busy=true;
        read.Enabled=apply.Enabled=persist.Enabled=false;
        foreach(var field in fields)field.Enabled=false;
        report.Text=mode==0?"Reading sensor…":"Sending command…";
        var log=new StringBuilder();
        var values=new string[6];
        try{
            await Task.Run(delegate{
                using(var link=new SettingsLink(address)){
                    if(mode==2){link.Call("settings/persist");log.AppendLine("Save acknowledged.");}
                    foreach(var i in changes.Keys.OrderBy(k=>k)){
                        link.Call("settings/set",Keys[i],changes[i]);
                        log.AppendLine(Names[i]+" acknowledged.");
                    }
                    for(int i=0;i<6;i++){
                        try{
                            string v=Format(link.Call("settings/get",Keys[i]));
                            if(i==0){
                                double hz=double.Parse(v,CultureInfo.InvariantCulture);
                                v=Format(Math.Round(hz/5)*5);
                                if(Math.Abs(hz-double.Parse(v))>=2) v=Format(hz);
                            }
                            values[i]=v;
                            if(changes.ContainsKey(i))log.AppendLine(Names[i]+(v==Format(changes[i])?" verified.":" differs on readback."));
                        }catch(InvalidOperationException e){log.AppendLine(Names[i]+" unavailable. "+e.Message);}
                    }
                    try{log.AppendLine("Device info   "+new JavaScriptSerializer().Serialize(link.Call("device/queryInfo")));}
                    catch(Exception e){log.AppendLine("Device info unavailable. "+e.Message);}
                }
            });
        }catch(Exception e){log.AppendLine(e.Message+(mode==0?"":" Check the device before retrying. Some changes may have taken effect."));}
        finally{
            for(int i=0;i<6;i++){
                original[i]=values[i];
                if(i==0)((ComboBox)fields[i]).SelectedItem=values[i];
                else fields[i].Text=values[i]??"Unavailable";
                fields[i].Enabled=i!=1 && !string.IsNullOrEmpty(values[i]) && fields[i].Text==values[i];
            }
            Frequency=values[0];report.Text=log.ToString();
            read.Enabled=true;apply.Enabled=persist.Enabled=fields.Any(f=>f.Enabled);
            busy=false;
        }
    }
}
