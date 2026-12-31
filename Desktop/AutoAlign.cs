using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using SxL.Lidar;

partial class App
{
    Button align;
    Task<Placement?[]> alignment;

    void BeginAlignment()
    {
        if(busy || map.Locked)return;
        var sensors=map.Sensors;
        if(!sensors[0].Online || !sensors.Skip(1).Any(s=>s.Online)){
            warning="Auto-align needs scans from Sensor 1 and at least one other sensor.";
            return;
        }
        // Scans are immutable after publication. Sensor 1 is already in world
        // coordinates. The other sensors must start from their local returns.
        var reference=sensors[0].Scan;
        var frames=sensors.Select(s=>s.Online?s.Previous:null).ToArray();
        var poses=sensors.Select(s=>s.Pose).ToArray();
        alignment=Task.Run(delegate{
            var result=new Placement?[frames.Length];
            for(int i=1;i<frames.Length;i++)
                if(frames[i]!=null)result[i]=Alignment.Solve(reference,frames[i],poses[i],poses[0]);
            return result;
        });
        busy=true;map.Locked=true;SyncRows();
        warning="Aligning to Sensor 1…";
    }
    void FinishAlignment()
    {
        if(alignment==null || !alignment.IsCompleted)return;
        try{
            var result=alignment.Result;
            int count=0;
            for(int i=1;i<result.Length;i++){
                var s=map.Sensors[i];
                if(!map.Sensors[0].Online || !s.Online || !result[i].HasValue)continue;
                s.Pose=result[i].Value;
                s.Row.SyncPose();
                s.Previous=null;
                count++;
            }
            if(count>0)engine.Process(new Ray[0]);
            int skipped=result.Length-1-count;
            warning="Aligned "+count+" to Sensor 1."+(skipped==0?"":"  "+skipped+" unchanged. Check overlap and connections.");
            map.Invalidate();
        }catch(Exception e){warning="Auto-align failed. "+e.GetBaseException().Message;}
        finally{
            alignment=null;busy=false;map.Locked=locked.Checked;SyncRows();
        }
    }
}
