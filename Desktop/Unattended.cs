using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class Unattended
{
    [DllImport("kernel32.dll")]
    static extern uint SetThreadExecutionState(uint flags);
    public static bool Awake(bool on)
    {
        return SetThreadExecutionState(on?0x80000003u:0x80000000u)!=0;
    }

    public static void Log(string path,string message)
    {
        try{
            string log=Path.ChangeExtension(path,".log");
            if(File.Exists(log) && new FileInfo(log).Length>1024*1024)File.WriteAllText(log,"");
            File.AppendAllText(log,DateTime.UtcNow.ToString("o")+"  "+message+Environment.NewLine);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }

    // Reuse the same executable. The supervisor owns only the child it started.
    public static int Watch(string arguments,string path)
    {
        int delay=2;
        while(true){
            var uptime=Stopwatch.StartNew();
            try{
                using(var worker=Process.Start(new ProcessStartInfo(Application.ExecutablePath,arguments){UseShellExecute=false})){
                    var stalled=new Stopwatch();
                    while(!worker.WaitForExit(5000)){
                        worker.Refresh();
                        if(worker.Responding)stalled.Reset();
                        else if(!stalled.IsRunning)stalled.Start();
                        else if(stalled.Elapsed.TotalSeconds>=60){
                            Log(path,"Window unresponsive for 60 seconds. Restarting.");
                            worker.Kill();
                            worker.WaitForExit();
                            break;
                        }
                    }
                    if(worker.ExitCode==0 || worker.ExitCode==2)return worker.ExitCode;
                    Log(path,"Worker exited with "+worker.ExitCode);
                }
            }catch(Exception e){Log(path,e.Message);}
            if(uptime.Elapsed.TotalMinutes>=5)delay=2;
            Thread.Sleep(delay*1000);delay=Math.Min(60,delay*2);
        }
    }

    public static void Shortcut(string arguments,string name)
    {
        using(var dialog=new SaveFileDialog{FileName="F1 Studio - "+name+".lnk",Filter="Windows shortcut|*.lnk",
            DereferenceLinks=false,Title="Save unattended launcher (choose Startup for launch at sign-in)"}){
            if(dialog.ShowDialog()!=DialogResult.OK)return;
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic shortcut=shell.CreateShortcut(dialog.FileName);
            shortcut.TargetPath=Application.ExecutablePath;
            shortcut.Arguments="--unattended "+arguments;
            shortcut.WorkingDirectory=Path.GetDirectoryName(Application.ExecutablePath);
            shortcut.Save();
        }
    }
}
