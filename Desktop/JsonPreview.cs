using System;
using System.Drawing;
using System.Windows.Forms;
using SxL.Lidar;

partial class App
{
    JsonPreview preview;

    void ShowJson()
    {
        if (preview == null || preview.IsDisposed)
        {
            preview = new JsonPreview(() => udp);
            preview.Show(this);
        }
        else
        {
            preview.WindowState = FormWindowState.Normal;
            preview.Activate();
        }
    }
}

sealed class JsonPreview : Form
{
    readonly Timer refresh = new Timer { Interval = 100 };
    readonly TextBox body = new TextBox();
    readonly CheckBox pause = new CheckBox { Text = "Pause preview", AutoSize = true };
    readonly Label state = new Label { AutoSize = true };
    readonly Func<Output> output;
    string displayed;

    public JsonPreview(Func<Output> currentOutput)
    {
        output = currentOutput;
        Text = "F1   /   UDP JSON";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(600, 420);
        MinimumSize = new Size(380, 240);
        ShowInTaskbar = false;
        Font = new Font("Segoe UI", 10);
        BackColor = Color.FromArgb(24, 35, 49);
        ForeColor = Color.White;
        Padding = new Padding(12);

        var bar = new Panel { Dock = DockStyle.Top, Height = 34 };
        state.ForeColor = Color.FromArgb(81, 225, 199);
        state.Location = new Point(0, 3);
        pause.Dock = DockStyle.Right;
        bar.Controls.AddRange(new Control[] { state, pause });

        body.Multiline = true;
        body.ReadOnly = true;
        body.Dock = DockStyle.Fill;
        body.ScrollBars = ScrollBars.Vertical;
        body.BorderStyle = BorderStyle.None;
        body.BackColor = Color.FromArgb(12, 20, 31);
        body.ForeColor = Color.White;
        body.Font = new Font("Consolas", 10);
        Controls.Add(body);
        Controls.Add(bar);

        // Sample the most recent successful send without slowing the scan loop.
        refresh.Tick += delegate { UpdatePreview(); };
        pause.CheckedChanged += delegate { UpdatePreview(); };
        UpdatePreview();
        refresh.Start();
    }

    void UpdatePreview()
    {
        Output sender = output();
        if (pause.Checked)
        {
            state.Text = sender == null ? "Paused   /   UDP off" : "Preview paused";
            return;
        }

        string json = sender == null ? null : sender.LastJson;
        if (sender == null) state.Text = "UDP off   /   Start UDP to view packets";
        else if (sender.Error != null) state.Text = "UDP retrying   /   Last packet";
        else state.Text = json == null ? "Waiting for a packet" : "Live   /   UDP JSON";

        if (json == displayed) return;
        displayed = json;
        body.Text = json == null ? "" : FormatPacket(json);
    }

    // This protocol only contains numeric values and fixed field names.
    // Insert whitespace without converting numbers or losing trailing zeros.
    internal static string FormatPacket(string json)
    {
        return json.Replace("{\"frame\"", "{\r\n  \"frame\"")
            .Replace(",\"blobs\":[", ",\r\n  \"blobs\":[")
            .Replace("},\"lidars\":[", "\r\n  },\r\n  \"lidars\":[")
            .Replace("[{", "[\r\n    {").Replace("},{", "},\r\n    {")
            .Replace("}]", "}\r\n  ]").Replace(",\"bounds\":{", ",\r\n  \"bounds\":{\r\n    ")
            .Replace(",\"minY\"", ",\r\n    \"minY\"")
            .Replace(",\"width\"", ",\r\n    \"width\"")
            .Replace("]}", "]\r\n}").Replace(":", ": ").Replace(",\"", ", \"");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) refresh.Dispose();
        base.Dispose(disposing);
    }
}
