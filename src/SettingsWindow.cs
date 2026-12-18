using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed class SettingsWindow : Form
{
    private const int SystemCommand = 0x0112;
    private const int CloseCommand = 0xF060;
    private const int CloseMessage = 0x0010;

    public SettingsWindow(Icon icon, ToolStripMenuItem[] toggles, Action exit)
    {
        Text = "SidebarBadge";
        Icon = icon;
        Font = SystemFonts.MessageBoxFont;
        ClientSize = new Size(345, 176);
        AutoScaleMode = AutoScaleMode.Font;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Minimized;

        var options = new FlowLayoutPanel {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Padding = new Padding(16, 12, 16, 12)
        };
        foreach (var toggle in toggles)
        {
            var check = new CheckBox { AutoSize = true, Text = toggle.Text, Checked = toggle.Checked };
            check.CheckedChanged += delegate
            {
                if (check.Checked != toggle.Checked)
                    toggle.PerformClick();
            };
            toggle.CheckedChanged += delegate { check.Checked = toggle.Checked; };
            options.Controls.Add(check);
        }
        var hint = new Label {
            AutoSize = true, Margin = new Padding(3, 6, 3, 8),
            Text = "如已固定无影启动器，请先从任务栏取消固定。"
        };
        options.Controls.Add(hint);
        var quit = new Button { Text = "退出 SidebarBadge", AutoSize = true, Padding = new Padding(6, 0, 6, 0) };
        quit.Click += delegate { exit(); };
        options.Controls.Add(quit);
        Controls.Add(options);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    public void Open()
    {
        WindowState = FormWindowState.Normal;
        Show();
        Activate();
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == CloseMessage ||
            (message.Msg == SystemCommand && (message.WParam.ToInt64() & 0xFFF0) == CloseCommand))
        {
            Hide();
            message.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref message);
    }

}
