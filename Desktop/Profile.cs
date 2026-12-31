using System;
using System.IO;
using System.Text.RegularExpressions;

// Hold an exclusive handle for the lifetime of the window. Windows releases
// it on exit, including after a crash. The settings file stays replaceable.
sealed class Profile : IDisposable
{
    public readonly string Name, DefaultPath;
    public string FileName {get; private set;}
    public string LoadError {get; private set;}
    FileStream customLease;
    public readonly string Arguments;
    readonly FileStream lease;

    Profile(string name, string fileName,string arguments,bool reserve)
    {
        Name=name;Arguments=arguments;
        DefaultPath=FileName=fileName;
        // Keep the slot reserved between worker restarts without locking its settings.
        lease=Lock(reserve?fileName+".watch":fileName);
        if(reserve)return;
        try{
            if(File.Exists(DefaultPath+".location")){
                string file=File.ReadAllText(DefaultPath+".location").TrimEnd();
                if(!Path.IsPathRooted(file) || !File.Exists(file))throw new IOException("Saved settings file unavailable. Use Open settings or Save settings as.");
                customLease=Lock(file);
                FileName=file;
            }
        }catch(Exception ex){LoadError=ex.Message;}
    }

    public static Profile Open(string directory, params string[] args)
    {
        return Open(directory,false,args);
    }
    public static Profile Open(string directory,bool reserve,params string[] args)
    {
        int number=0;
        bool fixedSlot=args.Length==2 && args[0]=="--slot" && int.TryParse(args[1],out number) && number>0;
        bool named=args.Length!=0 && !fixedSlot;
        if(named && (args.Length!=2 || args[0]!="--profile" ||
            !Regex.IsMatch(args[1],@"\A[A-Za-z0-9_-][A-Za-z0-9_ -]{0,63}\z") || args[1].EndsWith(" ")))
            throw new ArgumentException("Use --profile \"Left Wall\" with up to 64 letters, digits, spaces, underscores or hyphens.");

        Directory.CreateDirectory(directory);
        for(int slot=fixedSlot?number:1; ;slot++)
        {
            string name=named?args[1]:"Instance "+slot;
            string file=named?"profile-"+name+".txt":slot==1?"settings.txt":"settings-"+slot+".txt";
            try { return new Profile(name,Path.Combine(directory,file),named?"--profile \""+name+"\"":"--slot "+slot,reserve); }
            catch(IOException ex)
            {
                int code=ex.HResult & 0xffff;
                if(code!=32 && code!=33)throw;
                if(named || fixedSlot)throw new IOException("Profile '"+name+"' is already open. Choose another profile or close its window.");
            }
        }
    }

    static FileStream Lock(string file)
    {
        return new FileStream(file+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    }

    public static void Write(string path,string[] lines)
    {
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllLines(temp,lines);
            if(File.Exists(path))File.Replace(temp,path,null);
            else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }

    public void Activate(string file,Action<string> operation)
    {
        file=Path.GetFullPath(file);
        bool original=String.Equals(file,DefaultPath,StringComparison.OrdinalIgnoreCase);
        bool same=String.Equals(file,FileName,StringComparison.OrdinalIgnoreCase);
        FileStream next=null;
        try{
            if(!same && !original)next=Lock(file);
            operation(file);
            if(original)File.Delete(DefaultPath+".location");
            else Write(DefaultPath+".location",new[]{file});
            if(!same){
                if(customLease!=null)customLease.Dispose();
                customLease=next;next=null;
            }
            FileName=file;LoadError=null;
        }finally{if(next!=null)next.Dispose();}
    }
    public void Dispose(){if(customLease!=null)customLease.Dispose();lease.Dispose();}
}
