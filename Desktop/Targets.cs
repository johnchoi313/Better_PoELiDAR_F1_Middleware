using System;
using System.Collections.Generic;
using System.Drawing;
using System.Net;
using System.Windows.Forms;

partial class App
{
    class Destination : Panel
    {
        public readonly TextBox Host=new TextBox{AccessibleName="Destination IPv4",MaxLength=15};
        public readonly TextBox Port=new TextBox{AccessibleName="UDP port",MaxLength=5};
        public readonly Button Remove=new StudioButton{Text="×",AccessibleName="Remove UDP target",FlatStyle=FlatStyle.Flat,
            BackColor=Color.FromArgb(43,65,84),ForeColor=Color.LightSalmon,Cursor=Cursors.Hand};
        public Destination(string host,string port)
        {
            Size=new Size(226,30);
            Host.Text=host;Port.Text=port;
            Host.SetBounds(0,0,132,25);Port.SetBounds(138,0,55,25);
            Remove.FlatAppearance.BorderSize=0;Remove.SetBounds(199,0,27,25);
            Controls.AddRange(new Control[]{Host,Port,Remove});
            var tips=FieldHelp.Create(this);
            tips.Set(FieldHelp.Host,Host);
            tips.Set(FieldHelp.Port,Port);
            tips.Set("Remove this UDP destination. Keep at least one target.",Remove);
            SizeChanged+=delegate{FitRow();};
        }
        public void FitRow()
        {
            Remove.Left=Width-Remove.Width;
            Port.Width=Remove.Left-6-Port.Left;
        }
    }
    readonly List<Destination> targets=new List<Destination>();
    Panel targetList;
    Button addTarget;
    CheckBox incrementBlobs;
    NumericUpDown udpDecimals;
    void TargetControls()
    {
        Place(new Label{Text="Destination IPv4"},18,row,132,22);
        var portLabel=Place(new Label{Text="Port"},156,row,58,22);row+=23;
        targetList=Place(new RowList(),18,row,244,30);row+=34;
        targetList.SizeChanged+=delegate{
            foreach(var target in targets)AlignTarget(target,portLabel);
        };
        portLabel.LocationChanged+=delegate{
            foreach(var target in targets)AlignTarget(target,portLabel);
        };
        portTitle=portLabel;
        AddTarget("127.0.0.1","7000");
        addTarget=ActionButton("Add target",delegate{
            var last=targets[targets.Count-1];
            int n;
            if(!int.TryParse(last.Port.Text,out n)||n<1||n>=65535)n=6999;
            AddTarget(last.Host.Text,(n+1).ToString());
            var added=targets[targets.Count-1];
            targetList.ScrollControlIntoView(added);added.Host.Focus();added.Host.SelectAll();
        });
        addTarget.Width=82;row=addTarget.Top;
        send=ActionButton("Start UDP",delegate{if(udp!=null)StopOutput();else StartOutput();});
        send.Left=105;send.Width=74;row=send.Top;
        var view=ActionButton("View JSON",ShowJson);
        view.Left=184;view.Width=78;
        addTarget.Font=send.Font=view.Font=new Font(Font.FontFamily,9);
        rate=Number("UDP cap (0 = max)",0,0,60);
        udpDecimals=Number("Num decimal places",5,0,9);
        udpDecimals.ValueChanged+=delegate{engine.DecimalPlaces=(int)udpDecimals.Value;};
        incrementBlobs=Toggle("Increment blobs");
        incrementBlobs.Checked=engine.IncrementBlobs;
        incrementBlobs.CheckedChanged+=delegate{
            engine.IncrementBlobs=incrementBlobs.Checked;
            map.Invalidate();
        };
    }
    Label portTitle;
    void AlignTarget(Destination target,Label title)
    {
        target.Port.Left=title.Left-targetList.Left;
        target.Host.Width=target.Port.Left-6;
        target.FitRow();
    }
    void AddTarget(string host,string port)
    {
        var item=new Destination(host,port);
        item.Remove.Click+=delegate{
            if(udp!=null || targets.Count==1)return;
            targets.Remove(item);item.Dispose();LayoutTargets();
        };
        targets.Add(item);targetList.Controls.Add(item);AlignTarget(item,portTitle);LayoutTargets();
    }
    void LayoutTargets()
    {
        targetList.AutoScrollPosition=Point.Empty;
        for(int i=0;i<targets.Count;i++){
            targets[i].Top=i*30;
            targets[i].Remove.Enabled=targets.Count>1;
        }
        ((Sidebar)targetList.Parent).ResizeField(targetList,Math.Min(4,targets.Count)*30);
    }
    internal IPEndPoint[] Endpoints()
    {
        var result=new List<IPEndPoint>();
        foreach(var target in targets){
            int port;
            string label="Target "+(result.Count+1)+"   /   ";
            if(!int.TryParse(target.Port.Text,out port)||port<1||port>65535)
                throw new ArgumentException(label+"Enter port 1 to 65535.");
            IPAddress ip;
            try{ip=Address(target.Host.Text.Trim());}
            catch(ArgumentException ex){throw new ArgumentException(label+ex.Message);}
            var ep=new IPEndPoint(ip,port);
            if(result.Contains(ep))throw new ArgumentException(label+"Duplicate destination "+ep);
            result.Add(ep);
        }
        return result.ToArray();
    }
}
