using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class App
{
    readonly Profile profile;
    string[] saved,pending;
    string saveError;
    long checkAt;
    bool suspended;
    sealed class PathLabel : Label
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,ForeColor,
                TextFormatFlags.PathEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|
                TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
        }
    }
    readonly PathLabel fileLabel=new PathLabel{AccessibleName="Settings path"};
    const string FileFilter="F1 Studio settings (*.txt)|*.txt";

    void SettingsControls()
    {
        var open=CreateButton("Open settings...",delegate{
            if(busy)throw new InvalidOperationException("Wait for the sensor operation to finish.");
            using(var picker=new OpenFileDialog{Title="Open settings",Filter=FileFilter,
                InitialDirectory=Path.GetDirectoryName(profile.FileName),RestoreDirectory=true}){
                if(picker.ShowDialog(this)!=DialogResult.OK)return;
                if((Live || udp!=null) && MessageBox.Show(this,
                    unattended?"Switch sensors and start UDP using the new file?":"Switching profiles stops UDP and connects the sensors in the new file. Continue?",
                    "Open settings",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                OpenSettings(picker.FileName);
            }
        });
        var saveAs=CreateButton("Save settings as...",delegate{
            using(var picker=new SaveFileDialog{Title="Save settings as",Filter=FileFilter,
                InitialDirectory=Path.GetDirectoryName(profile.FileName),FileName=Path.GetFileName(profile.FileName),
                DefaultExt="txt",AddExtension=true,OverwritePrompt=true,RestoreDirectory=true}){
                if(picker.ShowDialog(this)==DialogResult.OK)SaveAs(picker.FileName);
            }
        });
        open.Font=saveAs.Font=SystemFonts.MessageBoxFont;
        tips.Set("Open a saved setup and connect its sensors. Future changes autosave there.",open);
        tips.Set("Save this setup to a file you choose. Future changes autosave to that file.",saveAs);
        fileLabel.ForeColor=teal;
        var settings=new Panel{Dock=DockStyle.Right};
        settings.Controls.AddRange(new Control[]{fileLabel,open,saveAs});
        footer.Controls.Add(status);
        footer.Controls.Add(settings);
        Action arrange=delegate{
            settings.Width=Math.Max(280,footer.ClientSize.Width*2/3);
            saveAs.SetBounds(settings.Width-142,6,132,32);
            open.SetBounds(saveAs.Left-122,6,116,32);
            fileLabel.SetBounds(6,0,open.Left-18,footer.Height);
        };
        footer.ClientSizeChanged+=delegate{arrange();};
        arrange();
    }

    void ShowFile()
    {
        fileLabel.Text=(suspended?"Paused   /   ":"Autosave   /   ")+profile.FileName;
        tips.Set((suspended?"Autosave paused.":"Changes are automatically saved here.")+"\n"+profile.FileName,fileLabel);
        Text="SxL   /   F1 Studio   /   "+profile.Name+(unattended?"   /   UNATTENDED":"")+"   /   "+profile.FileName;
    }
    void LoadSettings()
    {
        try{
            if(profile.LoadError!=null)throw new IOException(profile.LoadError);
            if(File.Exists(profile.FileName)){
                ApplySettings(File.ReadAllLines(profile.FileName));
                saved=SettingsLines();ready=true;
            }
        }catch(Exception ex){
            suspended=true;
            saveError="Autosave paused. "+ex.Message+" Use Open settings or Save settings as.";
        }
        ShowFile();
    }
    internal void SaveAs(string file)
    {
        var lines=SettingsLines();
        profile.Activate(file,dest=>Profile.Write(dest,lines));
        saved=lines;pending=null;saveError=null;suspended=false;
        ShowFile();warning="Settings saved to "+profile.FileName;
    }
    internal void OpenSettings(string file)
    {
        if(!suspended && !string.Equals(profile.FileName,file,StringComparison.OrdinalIgnoreCase))
            AutoSave(true);
        string[] lines=null;
        profile.Activate(file,src=>{
            // Validate in a separate form so a malformed file cannot disturb acquisition.
            using(var check=new App(profile,false,true)){
                check.ApplySettings(File.ReadAllLines(src));
                lines=check.SettingsLines();
            }
        });
        StopSource();map.CancelBox();
        ApplySettings(lines);
        map.ResetView();saved=SettingsLines();pending=null;saveError=null;suspended=false;
        ShowFile();AutoConnect();
    }
    internal void Save()
    {
        if(suspended)throw new InvalidOperationException("Choose a valid settings file first.");
        Commit(SettingsLines());
    }
    void Commit(string[] lines)
    {
        if(saved==null || !saved.SequenceEqual(lines))Profile.Write(profile.FileName,lines);
        saved=lines;pending=null;saveError=null;
    }
    void AutoSave(bool flush)
    {
        if(suspended || (!flush && (clock.ElapsedMilliseconds<checkAt || busy)))return;
        checkAt=clock.ElapsedMilliseconds+400;
        try{
            var lines=SettingsLines();
            if(saved!=null && saved.SequenceEqual(lines)){pending=null;saveError=null;return;}
            if(flush || (pending!=null && pending.SequenceEqual(lines)))Commit(lines);
            else pending=lines;
        }catch(Exception ex){
            pending=null;
            saveError="Not saved   /   "+ex.Message;
        }
    }
}
