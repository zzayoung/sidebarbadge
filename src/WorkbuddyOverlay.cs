using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed class WorkbuddyOverlay : ApplicationContext
{
    private const string StartupEntry = "WorkbuddyOverlay";
    private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private static readonly string[] Modes = { "Codex", "ChatGPT", "ChatGPT Work", "ChatGPT 工作", "Work", "工作", "Chat", "聊天" };
    private readonly NotifyIcon tray;
    private readonly System.Windows.Forms.Timer timer;
    private readonly AppTitle[] titles;
    private readonly TaskbarCovers taskbar = new TaskbarCovers();
    private bool paused;
    private bool scanTaskbar = true;
    private int nextScan;
    private int nextTaskbarScan;
    private Task<ScanResult> pendingScan;

    private sealed class ScanResult
    {
        public int Started;
        public AppTitle.Position[] Titles;
        public List<TaskbarCovers.Button> Taskbar;
    }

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
        var labels = new List<Condition>();
        foreach (string mode in Modes)
        {
            labels.Add(new PropertyCondition(AutomationElement.NameProperty, "切换模式，当前模式：" + mode));
            labels.Add(new PropertyCondition(AutomationElement.NameProperty, "Switch mode, current mode: " + mode));
        }
        var chatGptTitle = new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new OrCondition(labels.ToArray()));
        var geminiTitle = new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Hyperlink),
            new PropertyCondition(AutomationElement.ClassNameProperty, "side-nav-sparkle-button"));
        var geminiCaption = new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text),
            new PropertyCondition(AutomationElement.NameProperty, "Gemini"));
        titles = new[] {
            new AppTitle("ChatGPT", @"\WindowsApps\OpenAI.Codex_", chatGptTitle, new CoverWindow("Workbuddy Overlay", true)),
            new AppTitle("Gemini", @"\Local\Google\Gemini\", geminiTitle, new CoverWindow("Workbuddy Overlay - Gemini", false), geminiCaption,
                new CoverWindow("SidebarBadge Gemini Caption", false, solid: true))
        };

        var menu = new ContextMenuStrip();
        var pauseItem = new ToolStripMenuItem("暂停遮罩") { CheckOnClick = true };
        pauseItem.CheckedChanged += delegate
        {
            paused = pauseItem.Checked;
            UpdateCover(null, EventArgs.Empty);
            timer.Enabled = !paused;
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

        timer = new System.Windows.Forms.Timer { Interval = 90 };
        timer.Tick += UpdateCover;
        timer.Start();
    }

    private void UpdateCover(object sender, EventArgs args)
    {
        if (pendingScan != null && pendingScan.IsCompleted)
        {
            var result = pendingScan.GetAwaiter().GetResult();
            pendingScan = null;
            if (!paused)
            {
                for (int i = 0; i < titles.Length; i++)
                    titles[i].Apply(result.Titles[i], result.Started);
                if (result.Taskbar != null)
                    taskbar.Apply(result.Taskbar);
            }
        }

        foreach (var title in titles)
            title.Follow(paused);
        if (paused)
        {
            taskbar.Hide();
            scanTaskbar = true;
            nextScan = 0;
            return;
        }

        int now = Environment.TickCount;
        if (pendingScan != null || !IsDue(now, nextScan))
            return;

        nextScan = unchecked(now + 240);
        bool scanButtons = scanTaskbar || IsDue(now, nextTaskbarScan);
        if (scanButtons)
        {
            scanTaskbar = false;
            nextTaskbarScan = unchecked(now + 500);
        }
        pendingScan = Task.Run(() =>
        {
            var result = new ScanResult { Started = Environment.TickCount, Titles = new AppTitle.Position[titles.Length] };
            for (int i = 0; i < titles.Length; i++)
                result.Titles[i] = titles[i].Scan();
            if (scanButtons)
                result.Taskbar = taskbar.Scan();
            return result;
        });
    }

    private static bool IsDue(int now, int deadline)
    {
        return deadline == 0 || unchecked(now - deadline) >= 0;
    }

    private sealed class AppTitle
    {
        private readonly string processName;
        private readonly string installPath;
        private readonly Condition anchorCondition;
        private readonly Condition captionCondition;
        private readonly CoverWindow cover;
        private readonly CoverWindow captionCover;
        private IntPtr window;
        private IntPtr moveHook;
        private IntPtr dragHook;
        private readonly WinEventCallback moveCallback;
        private readonly System.Windows.Forms.Timer releaseTimer;
        private bool dragLayer;
        private bool paused;
        private Rectangle buttonInWindow;
        private Rectangle captionInWindow;
        private Rectangle lastFrame;
        private int lastMove;

        // Accessibility lookups are confined to the background scan.
        private IntPtr scanWindow;
        private AutomationElement anchor;
        private AutomationElement captionElement;
        private int nextWindowSearch;

        public sealed class Position
        {
            public IntPtr Window;
            public Rectangle Badge, Caption;
            public Color BadgeColor, CaptionColor;
        }

        public AppTitle(string processName, string installPath, Condition anchorCondition, CoverWindow cover,
            Condition captionCondition = null, CoverWindow captionCover = null)
        {
            this.processName = processName;
            this.installPath = installPath;
            this.anchorCondition = anchorCondition;
            this.cover = cover;
            this.captionCondition = captionCondition;
            this.captionCover = captionCover;
            moveCallback = WindowMoved;
            releaseTimer = new System.Windows.Forms.Timer { Interval = 120 };
            releaseTimer.Tick += delegate
            {
                ClearDragLayer();
                Follow(paused);
            };
        }

        public void Dispose()
        {
            StopFollowing();
            releaseTimer.Dispose();
            cover.Dispose();
            if (captionCover != null)
                captionCover.Dispose();
        }

        private void StopFollowing()
        {
            if (moveHook != IntPtr.Zero)
                UnhookWinEvent(moveHook);
            if (dragHook != IntPtr.Zero)
                UnhookWinEvent(dragHook);
            moveHook = IntPtr.Zero;
            dragHook = IntPtr.Zero;
            ClearDragLayer();
        }

        public void Apply(Position position, int scanStarted)
        {
            if (position == null)
                return;
            if (window == position.Window && lastMove != 0 && unchecked(scanStarted - lastMove) < 140)
                return;
            if (window != position.Window)
            {
                StopFollowing();
                window = position.Window;
                lastFrame = Rectangle.Empty;
                lastMove = 0;
                uint processId;
                if (GetWindowThreadProcessId(window, out processId) != 0)
                {
                    moveHook = SetWinEventHook(LocationChange, LocationChange, IntPtr.Zero, moveCallback, processId, 0, 0);
                    dragHook = SetWinEventHook(MoveSizeStart, MoveSizeEnd, IntPtr.Zero, moveCallback, processId, 0, 0);
                }
            }
            buttonInWindow = position.Badge;
            captionInWindow = position.Caption;
            if (!position.BadgeColor.IsEmpty && cover.BackColor != position.BadgeColor)
                cover.BackColor = position.BadgeColor;
            if (!position.CaptionColor.IsEmpty && captionCover.BackColor != position.CaptionColor)
                captionCover.BackColor = position.CaptionColor;
        }

        private void WindowMoved(IntPtr hook, uint eventId, IntPtr handle, int objectId, int childId, uint thread, uint time)
        {
            if (paused || handle != window || objectId != 0 || childId != 0)
                return;
            if (eventId == MoveSizeStart)
            {
                releaseTimer.Stop();
                dragLayer = GetForegroundWindow() == window;
            }
            else if (eventId == MoveSizeEnd && dragLayer)
            {
                // The shell can raise the app after the final movement event.
                releaseTimer.Start();
            }
            Follow(false);
        }

        private void ClearDragLayer()
        {
            releaseTimer.Stop();
            dragLayer = false;
        }

        public void Follow(bool isPaused)
        {
            paused = isPaused;
            if (dragLayer && (paused || GetForegroundWindow() != window))
                ClearDragLayer();
            WindowRectangle frame;
            if (!paused && !buttonInWindow.IsEmpty && GetVisibleFrame(window, out frame))
            {
                var bounds = Rectangle.FromLTRB(frame.Left, frame.Top, frame.Right, frame.Bottom);
                if (lastFrame != Rectangle.Empty && bounds != lastFrame)
                    lastMove = Environment.TickCount;
                lastFrame = bounds;
                PlaceTitle(frame);
                return;
            }
            cover.HideCover();
            if (captionCover != null)
                captionCover.HideCover();
        }

        public Position Scan()
        {
            int now = Environment.TickCount;
            if (!IsWindow(scanWindow) && IsDue(now, nextWindowSearch))
            {
                scanWindow = IntPtr.Zero;
                anchor = null;
                captionElement = null;
                nextWindowSearch = unchecked(now + 850);
                foreach (var process in Process.GetProcessesByName(processName))
                {
                    using (process)
                    {
                        try
                        {
                            var candidate = process.MainWindowHandle;
                            if (scanWindow == IntPtr.Zero && candidate != IntPtr.Zero &&
                                process.MainModule.FileName.IndexOf(installPath, StringComparison.OrdinalIgnoreCase) >= 0)
                                scanWindow = candidate;
                        }
                        catch (InvalidOperationException) { }
                        catch (System.ComponentModel.Win32Exception) { }
                    }
                }
            }

            WindowRectangle frame;
            if (!GetVisibleFrame(scanWindow, out frame))
                return IsWindow(scanWindow) ? null : new Position();

            try
            {
                if (anchor == null)
                    anchor = AutomationElement.FromHandle(scanWindow).FindFirst(TreeScope.Descendants, anchorCondition);
                var bounds = System.Windows.Rect.Empty;
                if (anchor != null)
                {
                    var button = anchor.Current;
                    if (!button.IsOffscreen && button.IsEnabled)
                        bounds = button.BoundingRectangle;
                }

                bool hasAnchor = !bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0;
                var caption = FindCaption(frame);
                if (!hasAnchor)
                {
                    anchor = null;
                    bounds = System.Windows.Rect.Empty;
                    if (!caption.IsEmpty)
                    {
                        double height = Math.Max(28, caption.Height * 1.9);
                        bounds = new System.Windows.Rect(caption.Left - 4,
                            Math.Max(frame.Top + 2, caption.Top + (caption.Height - height) / 2),
                            Math.Max(caption.Width + 8, height * 2.68), height);
                    }
                }
                WindowRectangle after;
                if (!GetWindowRect(scanWindow, out after) || frame.Left != after.Left || frame.Top != after.Top ||
                    frame.Right != after.Right || frame.Bottom != after.Bottom)
                    return null;

                var result = new Position { Window = scanWindow };
                if (bounds.IsEmpty)
                    return result;

                result.Badge = ToRectangle(bounds);
                result.BadgeColor = ReadSidebarColor(scanWindow, result.Badge);
                result.Badge.Offset(-frame.Left, -frame.Top);
                if (hasAnchor && !caption.IsEmpty)
                {
                    result.Caption = ToRectangle(caption);
                    result.Caption.Inflate(3, 2);
                    result.CaptionColor = ReadSidebarColor(scanWindow, result.Caption);
                    result.Caption.Offset(-frame.Left, -frame.Top);
                }
                return result;
            }
            catch (ElementNotAvailableException) { anchor = null; captionElement = null; }
            catch (COMException) { anchor = null; captionElement = null; }
            return null;
        }

        private System.Windows.Rect FindCaption(WindowRectangle frame)
        {
            if (captionCondition == null)
                return System.Windows.Rect.Empty;
            if (captionElement != null)
            {
                var current = ReadCaption(captionElement, frame);
                if (!current.IsEmpty)
                    return current;
                captionElement = null;
            }
            var captions = AutomationElement.FromHandle(scanWindow).FindAll(TreeScope.Descendants, captionCondition);
            foreach (AutomationElement element in captions)
            {
                var bounds = ReadCaption(element, frame);
                if (!bounds.IsEmpty)
                {
                    captionElement = element;
                    return bounds;
                }
            }
            return System.Windows.Rect.Empty;
        }

        private static System.Windows.Rect ReadCaption(AutomationElement element, WindowRectangle frame)
        {
            var caption = element.Current;
            var bounds = caption.BoundingRectangle;
            if (!caption.IsOffscreen && !bounds.IsEmpty && bounds.Left >= frame.Left && bounds.Left <= frame.Left + 85 &&
                bounds.Top >= frame.Top && bounds.Top <= frame.Top + 30)
                return bounds;
            return System.Windows.Rect.Empty;
        }

        private void PlaceTitle(WindowRectangle frame)
        {
            var target = window;
            if (captionCover != null)
            {
                if (captionInWindow.IsEmpty)
                    captionCover.HideCover();
                else
                {
                    var caption = captionInWindow;
                    caption.Offset(frame.Left, frame.Top);
                    captionCover.Place(window, caption, dragLayer);
                    target = captionCover.Handle;
                }
            }
            var badge = buttonInWindow;
            badge.Offset(frame.Left, frame.Top);
            cover.Place(target, badge, dragLayer);
        }

        private static Rectangle ToRectangle(System.Windows.Rect bounds)
        {
            return Rectangle.FromLTRB((int)Math.Floor(bounds.Left), (int)Math.Floor(bounds.Top),
                (int)Math.Ceiling(bounds.Right), (int)Math.Ceiling(bounds.Bottom));
        }
    }

    private static bool GetVisibleFrame(IntPtr window, out WindowRectangle frame)
    {
        frame = new WindowRectangle();
        int cloakFlags;
        return IsWindowVisible(window) && !IsIconic(window) && !IsHungAppWindow(window) &&
            (DwmGetWindowAttribute(window, 14, out cloakFlags, sizeof(int)) != 0 || cloakFlags == 0) &&
            GetWindowRect(window, out frame);
    }

    private static Color ReadSidebarColor(IntPtr window, Rectangle button)
    {
        var point = new Point(button.Right + Math.Max(4, button.Height / 8), button.Top + button.Height / 2);
        if (GetAncestor(WindowFromPoint(point), 2) != window)
            return Color.Empty;
        return ReadScreenColor(point);
    }

    private sealed class TaskbarCovers
    {
        private static readonly Dictionary<string, string> AppLetters = new Dictionary<string, string> {
            { "Appid: OpenAI.Codex_2p2nqsd0c76g0!App", "C" },
            { "Appid: com.google.gemini.windows", "G" },
            { "Appid: electron.app.Antigravity", "A" }
        };
        private readonly Dictionary<string, CoverWindow> covers = new Dictionary<string, CoverWindow>();
        private readonly Condition buttonCondition;
        private readonly CacheRequest buttonProperties = new CacheRequest();
        public sealed class Button
        {
            public IntPtr Bar;
            public string Letter;
            public Rectangle Bounds;
            public Color Color;
        }

        public TaskbarCovers()
        {
            var ids = new List<Condition>();
            foreach (var id in AppLetters.Keys)
                ids.Add(new PropertyCondition(AutomationElement.AutomationIdProperty, id));
            buttonCondition = new AndCondition(
                new PropertyCondition(AutomationElement.ClassNameProperty, "Taskbar.TaskListButtonAutomationPeer"),
                new OrCondition(ids.ToArray()));
            buttonProperties.AutomationElementMode = AutomationElementMode.None;
            buttonProperties.Add(AutomationElement.AutomationIdProperty);
            buttonProperties.Add(AutomationElement.BoundingRectangleProperty);
            buttonProperties.Add(AutomationElement.IsOffscreenProperty);
        }

        public List<Button> Scan()
        {
            var buttons = new List<Button>();
            ScanBar(FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null), buttons);
            var bar = IntPtr.Zero;
            while ((bar = FindWindowEx(IntPtr.Zero, bar, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
                ScanBar(bar, buttons);
            return buttons;
        }

        public void Apply(List<Button> buttons)
        {
            var shown = new HashSet<string>();
            foreach (var button in buttons)
            {
                var key = button.Bar.ToString() + "/" + button.Letter;
                CoverWindow cover;
                if (!covers.TryGetValue(key, out cover))
                {
                    cover = new CoverWindow("SidebarBadge Taskbar " + button.Letter, false, button.Letter);
                    covers.Add(key, cover);
                }
                if (cover.BackColor != button.Color)
                    cover.BackColor = button.Color;
                cover.PlaceTaskbar(button.Bar, button.Bounds);
                shown.Add(key);
            }
            foreach (var pair in covers)
                if (!shown.Contains(pair.Key))
                    pair.Value.HideCover();
        }

        public void Hide()
        {
            foreach (var cover in covers.Values)
                cover.HideCover();
        }

        private void ScanBar(IntPtr bar, List<Button> found)
        {
            if (!IsWindowVisible(bar) || IsHungAppWindow(bar))
                return;
            try
            {
                var root = AutomationElement.FromHandle(bar);
                AutomationElementCollection buttons;
                using (buttonProperties.Activate())
                    buttons = root.FindAll(TreeScope.Descendants, buttonCondition);
                foreach (AutomationElement element in buttons)
                {
                    var button = element.Cached;
                    var bounds = button.BoundingRectangle;
                    if (button.IsOffscreen || bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0)
                        continue;
                    double slotWidth = Math.Min(bounds.Width, bounds.Height);
                    int size = (int)Math.Round(slotWidth * 0.68);
                    var center = new Point((int)Math.Round(bounds.Left + slotWidth / 2), (int)Math.Round(bounds.Top + bounds.Height / 2));
                    if (size < 12 || GetAncestor(WindowFromPoint(center), 2) != bar)
                        continue;
                    var sample = new Point((int)bounds.Left + Math.Max(3, (int)(slotWidth * 0.1)), center.Y);
                    var color = ReadScreenColor(sample);
                    if (color.IsEmpty)
                        continue;

                    found.Add(new Button {
                        Bar = bar,
                        Letter = AppLetters[button.AutomationId],
                        Bounds = new Rectangle(center.X - size / 2, center.Y - size / 2, size, size),
                        Color = color
                    });
                }
            }
            catch (ElementNotAvailableException) { }
            catch (COMException) { }
        }

        public void Dispose()
        {
            foreach (var cover in covers.Values)
                cover.Dispose();
        }
    }

    private static Color ReadScreenColor(Point point)
    {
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
        foreach (var title in titles)
            title.Dispose();
        taskbar.Dispose();
        base.ExitThreadCore();
    }

    private const uint MoveSizeStart = 0x000A, MoveSizeEnd = 0x000B, LocationChange = 0x800B;
    private delegate void WinEventCallback(IntPtr hook, uint eventId, IntPtr window, int objectId, int childId, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventCallback callback,
        uint processId, uint threadId, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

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

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string name);

    private sealed class CoverWindow : Form
    {
        private readonly Bitmap userImage;
        private readonly bool drawArrow;
        private readonly string folderLetter;
        private readonly bool solid;
        private Rectangle lastBounds;

        public CoverWindow(string name, bool drawArrow, string folderLetter = null, bool solid = false)
        {
            Text = name;
            this.drawArrow = drawArrow;
            this.folderLetter = folderLetter;
            this.solid = solid;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.FromArgb(240, 246, 250);

            string imagePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cover.png");
            if (!solid && folderLetter == null && File.Exists(imagePath))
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

        public void HideCover()
        {
            if (IsHandleCreated && IsWindowVisible(Handle))
                ShowWindow(Handle, 0);
        }

        public void PlaceTaskbar(IntPtr bar, Rectangle bounds)
        {
            var handle = Handle;
            const uint next = 2;
            const uint noZOrder = 0x4, noActivate = 0x10, show = 0x40, noOwnerZOrder = 0x200;
            bool aboveBar = false;
            for (var below = GetWindow(handle, next); below != IntPtr.Zero; below = GetWindow(below, next))
            {
                if (below == bar)
                {
                    aboveBar = true;
                    break;
                }
            }
            bool raise = !aboveBar || (GetWindowLong(handle, -20) & 8) == 0 || !IsWindowVisible(handle);
            if (raise || lastBounds != bounds)
            {
                SetWindowPos(handle, new IntPtr(-1), bounds.X, bounds.Y, bounds.Width, bounds.Height,
                    noActivate | noOwnerZOrder | show | (raise ? 0 : noZOrder));
                lastBounds = bounds;
            }
        }

        public void Place(IntPtr target, Rectangle bounds, bool dragLayer)
        {
            var handle = Handle;
            const uint previous = 3;
            const uint noSize = 0x1, noMove = 0x2, noZOrder = 0x4, noActivate = 0x10, show = 0x40, noOwnerZOrder = 0x200;
            bool topmost = (GetWindowLong(handle, -20) & 8) != 0;
            if (dragLayer)
            {
                bool raise = !topmost || !IsWindowVisible(handle);
                if (raise || lastBounds != bounds)
                    SetWindowPos(handle, new IntPtr(-1), bounds.X, bounds.Y, bounds.Width, bounds.Height,
                        noActivate | noOwnerZOrder | show | (raise ? 0 : noZOrder));
                lastBounds = bounds;
                return;
            }
            if (topmost)
                SetWindowPos(handle, new IntPtr(-2), 0, 0, 0, 0, noSize | noMove | noActivate | noOwnerZOrder);
            var aboveTarget = GetWindow(target, previous);
            if (!IsWindowVisible(handle) || aboveTarget != handle)
            {
                // Keep the badge in the target's z-order band without sharing its input queue.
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
            if (solid)
                return;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;

            if (folderLetter != null)
            {
                DrawFolder(graphics);
                return;
            }
            if (userImage != null)
            {
                float scale = Math.Min((float)ClientSize.Width / userImage.Width, (float)ClientSize.Height / userImage.Height);
                float width = userImage.Width * scale;
                float height = userImage.Height * scale;
                graphics.DrawImage(userImage, (ClientSize.Width - width) / 2, (ClientSize.Height - height) / 2, width, height);
                return;
            }

            DrawBadge(graphics, ClientSize, BackColor.GetBrightness() < 0.5f, drawArrow);
        }

        private void DrawFolder(Graphics graphics)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            graphics.ScaleTransform(ClientSize.Width / 36f, ClientSize.Height / 36f);
            using (var back = new SolidBrush(Color.FromArgb(223, 156, 32)))
            using (var front = new LinearGradientBrush(new RectangleF(3, 11, 30, 19),
                Color.FromArgb(255, 219, 118), Color.FromArgb(240, 174, 44), LinearGradientMode.Vertical))
            using (var badge = new SolidBrush(Color.FromArgb(34, 44, 56)))
            using (var ink = new SolidBrush(Color.White))
            using (var font = new Font("Segoe UI", 9f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var align = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                graphics.FillPolygon(back, new[] { new Point(3, 26), new Point(3, 8), new Point(5, 6),
                    new Point(14, 6), new Point(18, 10), new Point(31, 10), new Point(33, 12), new Point(33, 26) });
                graphics.FillPolygon(front, new[] { new Point(3, 13), new Point(5, 11), new Point(31, 11),
                    new Point(33, 13), new Point(33, 27), new Point(30, 30), new Point(6, 30), new Point(3, 27) });
                graphics.FillEllipse(badge, 23, 22, 12, 12);
                graphics.DrawString(folderLetter, font, ink, new RectangleF(23, 22, 12, 12), align);
            }
        }

        public static void DrawBadge(Graphics graphics, Size size, bool dark, bool drawArrow = true)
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
                if (drawArrow)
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
