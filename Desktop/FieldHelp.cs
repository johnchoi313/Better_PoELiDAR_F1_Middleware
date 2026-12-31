using System.Collections.Generic;
using System.Windows.Forms;

// Each form or replaceable row owns its tips for the lifetime of its controls.
static class FieldHelp
{
    public static ToolTip Create(Control owner)
    {
        var tips=new ToolTip{ShowAlways=true,AutoPopDelay=20000,InitialDelay=450,ReshowDelay=100,UseAnimation=false};
        owner.Disposed+=delegate{tips.Dispose();};
        return tips;
    }
    public static void Set(this ToolTip tips,string help,params Control[] controls)
    {
        foreach(var control in controls){
            tips.SetToolTip(control,help);
            control.AccessibleDescription=help;
            // The editor and spinner receive mouse events separately.
            if(control is NumericUpDown)
                foreach(Control child in control.Controls)tips.SetToolTip(child,help);
        }
    }
    public const string Host="IPv4 address of the computer receiving touch data.\nUse 127.0.0.1 for a listener on this PC.";
    public const string Port="UDP port used by the receiving app. Set both apps to the same port.";
    const string Width="Straight-line distance between a blob’s first and last points.\nRejects blobs outside these limits before combining sensors.";
    const string Grid="Choose where zero falls on this axis, at the edge or in the middle.\nThis also changes the coordinates sent over UDP.";
    static readonly Dictionary<string,string> descriptions=new Dictionary<string,string>{
        {"01    SENSOR     /    X, Y (m)","Connect and position LiDARs on the shared plane. Click to collapse or expand."},
        {"02    UDP   /   JSON","Send touch IDs and box coordinates in meters to one or more apps."},
        {"03    BACKGROUND","Learn the empty scene so stationary surfaces don’t produce touches."},
        {"04    SURFACE","Define the active touch area and the coordinate system used for UDP."},
        {"05    FILTERS","Choose which points and blobs qualify as touches across all sensors."},
        {"06    TRACKING","Combine detections, keep touch IDs stable and control response time."},
        {"+  Add F1","Add a sensor to this plane. Check its IP address before connecting."},
        {"Ping subnet","Ping 192.168.10.1 through .254, skipping this PC. Click again to cancel.\nDevices that ignore ping will not appear."},
        {"Replies (0) ▾","Show responding addresses. Click one to select its row or add it.\nA ping reply does not identify a LiDAR."},
        {"Connect all","Connect all sensors or disconnect active ones. Unavailable sensors retry automatically."},
        {"Auto-align","Estimate positions using overlapping scans, keeping sensor 1 fixed.\nUnlock positions and use at least two live sensors. Check the result before locking."},
        {"Lock positions","Prevent changes to sensor positions and rotations while tracking continues."},
        {"Show meters","Show distances on the sensor rings and the pointer’s position and range in meters."},
        {"Run demo","Disconnect live sensors and stop UDP, then simulate moving touches."},
        {"Show background","Show learned background returns in gray. Hiding them does not change tracking."},
        {"Foreground (m)","A point must be closer than the learned background by more than this distance.\nFor example, 0.060 m ignores changes of 6 cm or less."},
        {"Learn frames","Number of scans averaged per sensor during background capture.\nAt 10 Hz, 10 frames take about one second."},
        {"Capture all backgrounds","Clear the area first. Each live sensor learns its own background.\nClick again to cancel learning."},
        {"Clear all live backgrounds","Remove learned backgrounds from all live sensors. Offline sensors keep theirs."},
        {"Draw box","Click, then drag on the map to set the touch area. Esc cancels.\nPress F in the map to fit the box in view."},
        {"Reset box && view","Replace the box with the default 4.8 × 3.3 m area and reset zoom and pan.\nDouble right-click the map to reset only the view."},
        {"Show box grid","Show grid lines and intermediate values. Zero and end labels stay visible."},
        {"X",Grid},{"Y",Grid},{"X grid range",Grid},{"Y grid range",Grid},
        {"Flip X","Reverse left and right on the grid and in UDP coordinates."},
        {"Flip Y","Reverse up and down on the grid and in UDP coordinates."},
        {"Min intensity (0–255)","Ignore weaker reflections. Zero accepts all strengths.\nHigher values may miss dark clothing or shoes."},
        {"Point fusion (m)","Largest gap between consecutive valid points in one blob.\nLower it to separate nearby touches. Missing points always split a blob."},
        {"Min points","Fewest consecutive points needed for a blob. Raising this rejects noise\nbut can miss small or distant objects."},
        {"Width (m)",Width},{"to",Width},{"Min width (m)",Width},{"Max width (m)",Width},
        {"Multi-sensor merge (m)","Combine nearby detections from different sensors into one touch.\nIncrease for duplicates, decrease if separate touches merge."},
        {"Frame match (m)","Maximum movement between tracking updates for a touch to keep its ID.\nIncrease if fast movement causes new IDs."},
        {"Drag filter (m)","Keep the reported position still until movement exceeds this distance.\nHigher values reduce jitter but can make slow drags jump."},
        {"Position smoothing (%)","Smooth touch coordinates on screen and over UDP.\nAt 50%, each update moves halfway toward the detection. Zero disables smoothing."},
        {"Size smoothing (%)","Smooth the displayed circle and UDP diameter. Higher values respond more slowly.\nThis does not change touch coordinates or point counts."},
        {"Hold (frames)","Keep an existing touch at its last position through this many missed updates.\nZero releases immediately. Increase to reduce dropouts."},
        {"Delay (frames)","Wait this many extra consecutive detections before reporting a new touch.\nZero reports immediately. Increase to reject brief false touches."},
        {"Destination IPv4",Host},{"Port",Port},
        {"Add target","Send the same touch data to another address and port."},
        {"Start UDP","Start or stop sending JSON touch data to every target. Stop to edit the list."},
        {"View JSON","Inspect the latest outgoing packet. Pausing the preview keeps UDP running."},
        {"Num decimal places","Decimal places for UDP bounds, LiDAR positions and rotations, blob positions and diameters (0–9).\nThree places report meters to the nearest millimeter. Tracking precision stays the same."},
        {"Increment blobs","On assigns each new blob a unique tracking ID.\nOff numbers blobs from 1 each frame. IDs can change when blobs appear or disappear."},
        {"UDP cap (0 = max)","Maximum tracking updates per second per target. Zero sends every update.\nThis does not change the LiDAR scan speed."},
    };
    public static void SidebarTips(ToolTip tips,Sidebar bar)
    {
        foreach(Control c in bar.Controls){
            if(c is Panel)continue;
            string key=c is NumericUpDown || c is ComboBox?c.AccessibleName:c.Text;
            string help;
            if(key!=null && descriptions.TryGetValue(key,out help))tips.Set(help,c);
        }
    }
}
