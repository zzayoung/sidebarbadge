using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed class WorkbuddyOverlay : ApplicationContext
{
    private const string StartupEntry = "WorkbuddyOverlay";
    private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private static readonly string[] Modes = { "Codex", "ChatGPT", "ChatGPT Work", "ChatGPT 工作", "Work", "工作", "Chat", "聊天" };
    private readonly CoverWindow cover = new CoverWindow();
    private readonly NotifyIcon tray;
    private readonly System.Windows.Forms.Timer timer;
    private readonly Condition modeButtonCondition;
    private IntPtr window;
    private AutomationElement modeButton;
    private bool paused;
    private int nextWindowSearch;
    private int nextButtonScan;
    private int nextColorSample;
    private Rectangle buttonInWindow;

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--export-badge")
        {
            using (var badge = new Bitmap(330, 123))
            using (var graphics = Graphics.FromImage(badge))
            {
                CoverWindow.DrawBadge(graphics, badge.Size, false);
                badge.Save(args[1], ImageFormat.Png);
            }
            return;
        }

        bool firstInstance;
        using (var instance = new Mutex(true, @"Local\WorkbuddyOverlay", out firstInstance))
        {
            if (!firstInstance)
                return;

            Application.EnableVisualStyles();
            Application.Run(new WorkbuddyOverlay());
        }
    }

    private WorkbuddyOverlay()
    {
        var labels = new System.Collections.Generic.List<Condition>();
        foreach (string mode in Modes)
        {
            labels.Add(new PropertyCondition(AutomationElement.NameProperty, "切换模式，当前模式：" + mode));
            labels.Add(new PropertyCondition(AutomationElement.NameProperty, "Switch mode, current mode: " + mode));
        }
        modeButtonCondition = new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new OrCondition(labels.ToArray()));

        var menu = new ContextMenuStrip();
        var pauseItem = new ToolStripMenuItem("暂停遮罩") { CheckOnClick = true };
        pauseItem.CheckedChanged += delegate
        {
            paused = pauseItem.Checked;
            UpdateCover(null, EventArgs.Empty);
        };
        menu.Items.Add(pauseItem);
        var startupItem = new ToolStripMenuItem("登录 Windows 时启动");
        using (var startup = Registry.CurrentUser.OpenSubKey(StartupKey))
            startupItem.Checked = String.Equals(startup == null ? null : startup.GetValue(StartupEntry) as string,
                "\"" + Application.ExecutablePath + "\"", StringComparison.OrdinalIgnoreCase);
        startupItem.Click += delegate
        {
            using (var startup = Registry.CurrentUser.CreateSubKey(StartupKey))
            {
                if (startupItem.Checked)
                    startup.DeleteValue(StartupEntry, false);
                else
                    startup.SetValue(StartupEntry, "\"" + Application.ExecutablePath + "\"");
            }
            startupItem.Checked = !startupItem.Checked;
        };
        menu.Items.Add(startupItem);
        menu.Items.Add("退出", null, delegate { ExitThread(); });
        tray = new NotifyIcon { Icon = SystemIcons.Application, Text = "WorkBuddy 遮罩", ContextMenuStrip = menu, Visible = true };

        timer = new System.Windows.Forms.Timer { Interval = 15 };
        timer.Tick += UpdateCover;
        timer.Start();
    }

    private void UpdateCover(object sender, EventArgs args)
    {
        if (!IsWindow(window) && (nextWindowSearch == 0 || unchecked(Environment.TickCount - nextWindowSearch) >= 0))
        {
            window = IntPtr.Zero;
            modeButton = null;
            buttonInWindow = Rectangle.Empty;
            nextButtonScan = 0;
            nextColorSample = 0;
            nextWindowSearch = unchecked(Environment.TickCount + 500);
            foreach (var process in Process.GetProcessesByName("ChatGPT"))
            {
                using (process)
                {
                    try
                    {
                        var candidate = process.MainWindowHandle;
                        if (window == IntPtr.Zero && candidate != IntPtr.Zero &&
                            process.MainModule.FileName.IndexOf(@"\WindowsApps\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) >= 0)
                            window = candidate;
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
        }

        int cloakFlags;
        WindowRectangle frame;
        if (!paused && IsWindowVisible(window) && !IsIconic(window) && !IsHungAppWindow(window) &&
            (DwmGetWindowAttribute(window, 14, out cloakFlags, sizeof(int)) != 0 || cloakFlags == 0) &&
            GetWindowRect(window, out frame))
        {
            if (!buttonInWindow.IsEmpty)
            {
                var translated = buttonInWindow;
                translated.Offset(frame.Left, frame.Top);
                cover.Place(window, translated);
            }
            if (nextButtonScan == 0 || unchecked(Environment.TickCount - nextButtonScan) >= 0)
            {
                nextButtonScan = unchecked(Environment.TickCount + 160);
                try
                {
                    if (modeButton == null)
                        modeButton = AutomationElement.FromHandle(window).FindFirst(TreeScope.Descendants, modeButtonCondition);
                    if (modeButton == null)
                        buttonInWindow = Rectangle.Empty;
                    if (modeButton != null)
                    {
                        var button = modeButton.Current;
                        var bounds = button.BoundingRectangle;
                        if (!button.IsOffscreen && button.IsEnabled && !bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0)
                        {
                            WindowRectangle updatedFrame;
                            if (!GetWindowRect(window, out updatedFrame) ||
                                frame.Left != updatedFrame.Left || frame.Top != updatedFrame.Top)
                                return;
                            var rectangle = Rectangle.FromLTRB((int)Math.Floor(bounds.Left), (int)Math.Floor(bounds.Top),
                                (int)Math.Ceiling(bounds.Right), (int)Math.Ceiling(bounds.Bottom));
                            buttonInWindow = rectangle;
                            buttonInWindow.Offset(-frame.Left, -frame.Top);
                            if (nextColorSample == 0 || unchecked(Environment.TickCount - nextColorSample) >= 0)
                            {
                                nextColorSample = unchecked(Environment.TickCount + 350);
                                var color = ReadSidebarColor(window, rectangle);
                                if (!color.IsEmpty && cover.BackColor != color)
                                    cover.BackColor = color;
                            }
                            cover.Place(window, rectangle);
                        }
                        else
                        {
                            modeButton = null;
                            buttonInWindow = Rectangle.Empty;
                        }
                    }
                }
                catch (ElementNotAvailableException) { modeButton = null; buttonInWindow = Rectangle.Empty; }
                catch (COMException) { modeButton = null; buttonInWindow = Rectangle.Empty; }
            }
            if (!buttonInWindow.IsEmpty)
                return;
        }
        else
        {
            buttonInWindow = Rectangle.Empty;
            nextButtonScan = 0;
        }
        if (cover.IsHandleCreated)
            ShowWindow(cover.Handle, 0);
    }

    private static Color ReadSidebarColor(IntPtr window, Rectangle button)
    {
        var point = new Point(button.Right + Math.Max(4, button.Height / 8), button.Top + button.Height / 2);
        if (GetAncestor(WindowFromPoint(point), 2) != window)
            return Color.Empty;
        var dc = GetDC(IntPtr.Zero);
        if (dc == IntPtr.Zero)
            return Color.Empty;
        uint pixel = GetPixel(dc, point.X, point.Y);
        ReleaseDC(IntPtr.Zero, dc);
        return pixel == 0xffffffff ? Color.Empty : Color.FromArgb((int)(pixel & 255), (int)((pixel >> 8) & 255), (int)((pixel >> 16) & 255));
    }

    protected override void ExitThreadCore()
    {
        timer.Dispose();
        tray.ContextMenuStrip.Dispose();
        tray.Dispose();
        cover.Dispose();
        base.ExitThreadCore();
    }

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool IsHungAppWindow(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRectangle
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr handle, out WindowRectangle rectangle);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr handle, uint attribute, out int value, int size);

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point point);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr handle, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr handle, IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern uint GetPixel(IntPtr dc, int x, int y);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr handle, int command);

    private sealed class CoverWindow : Form
    {
        private readonly Bitmap userImage;
        private Rectangle lastBounds;

        public CoverWindow()
        {
            Text = "Workbuddy Overlay";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.FromArgb(240, 246, 250);

            string imagePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cover.png");
            if (File.Exists(imagePath))
            {
                try
                {
                    using (var image = Image.FromFile(imagePath))
                        userImage = new Bitmap(image);
                }
                catch (ArgumentException) { }
                catch (IOException) { }
            }
        }

        public void Place(IntPtr target, Rectangle bounds)
        {
            var handle = Handle;
            const uint previous = 3;
            const uint noZOrder = 0x4, noActivate = 0x10, show = 0x40, noOwnerZOrder = 0x200;
            var aboveTarget = GetWindow(target, previous);
            if (!IsWindowVisible(handle) || aboveTarget != handle)
            {
                // Put the cover just above ChatGPT and below any foreground app.
                if (aboveTarget == handle)
                    aboveTarget = GetWindow(handle, previous);
                if ((GetWindowLong(aboveTarget, -20) & 8) != 0)
                    aboveTarget = IntPtr.Zero;
                SetWindowPos(handle, aboveTarget, bounds.X, bounds.Y, bounds.Width, bounds.Height, noActivate | noOwnerZOrder | show);
            }
            else if (lastBounds != bounds)
            {
                SetWindowPos(handle, IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height, noActivate | noZOrder | noOwnerZOrder);
            }
            lastBounds = bounds;
        }

        protected override void OnHandleCreated(EventArgs args)
        {
            base.OnHandleCreated(args);
            SetLayeredWindowAttributes(Handle, 0, 255, 2);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                const int transparent = 0x20, toolWindow = 0x80, layered = 0x80000, noActivate = 0x08000000;
                var parameters = base.CreateParams;
                parameters.ExStyle |= transparent | toolWindow | layered | noActivate;
                return parameters;
            }
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            var graphics = args.Graphics;
            graphics.Clear(BackColor);
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;

            if (userImage != null)
            {
                float scale = Math.Min((float)ClientSize.Width / userImage.Width, (float)ClientSize.Height / userImage.Height);
                float width = userImage.Width * scale;
                float height = userImage.Height * scale;
                graphics.DrawImage(userImage, (ClientSize.Width - width) / 2, (ClientSize.Height - height) / 2, width, height);
                return;
            }

            DrawBadge(graphics, ClientSize, BackColor.GetBrightness() < 0.5f);
        }

        public static void DrawBadge(Graphics graphics, Size size, bool dark)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float unit = Math.Min(size.Width / 110f, size.Height / 41f);
            if (unit <= 0)
                return;
            float offsetY = (size.Height - 41 * unit) / 2;
            float arrowX = 101 * unit;
            float arrowY = offsetY + 13 * unit;
            Color secondary = dark ? Color.FromArgb(159, 171, 180) : Color.FromArgb(85, 103, 116);
            using (var ink = new SolidBrush(dark ? Color.FromArgb(238, 241, 244) : Color.FromArgb(23, 33, 44)))
            using (var muted = new SolidBrush(secondary))
            using (var arrow = new Pen(secondary, 1.2f * unit) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var title = new Font("Segoe UI", 16f * unit, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var version = new Font("Segoe UI", 11f * unit, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                graphics.DrawString("WorkBuddy", title, ink, 4 * unit, offsetY + unit);
                graphics.DrawString("5.12.3", version, muted, 5 * unit, offsetY + 23 * unit);
                graphics.DrawLines(arrow, new[] {
                    new PointF(arrowX - 3 * unit, arrowY - unit), new PointF(arrowX, arrowY + 2 * unit),
                    new PointF(arrowX + 3 * unit, arrowY - unit)
                });
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr handle, uint relation);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr handle, int index);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll")]
        private static extern bool SetLayeredWindowAttributes(IntPtr handle, uint transparentColor, byte opacity, uint flags);

        protected override void Dispose(bool disposing)
        {
            if (disposing && userImage != null)
                userImage.Dispose();
            base.Dispose(disposing);
        }
    }
}
