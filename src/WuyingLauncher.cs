using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

internal sealed class WuyingLauncher
{
    public const string TaskbarId =
        @"Appid: {7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}\liantongyunzhuomian\bin\wuying.exe";
    private static readonly string LauncherPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        @"liantongyunzhuomian\bin\wuying.exe");
    private readonly Dictionary<IntPtr, uint> hidden = new Dictionary<IntPtr, uint>();

    public static Dictionary<IntPtr, uint> FindWindows()
    {
        var windows = new Dictionary<IntPtr, uint>();
        var launchers = new HashSet<uint>();
        foreach (var process in Process.GetProcessesByName("wuying"))
        {
            using (process)
            {
                try
                {
                    if (String.Equals(process.MainModule.FileName, LauncherPath, StringComparison.OrdinalIgnoreCase))
                        launchers.Add((uint)process.Id);
                }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }
        }
        if (launchers.Count == 0)
            return windows;

        EnumWindows(delegate(IntPtr window, IntPtr unused)
        {
            uint processId;
            GetWindowThreadProcessId(window, out processId);
            if (launchers.Contains(processId) && IsWindowVisible(window))
                windows.Add(window, processId);
            return true;
        }, IntPtr.Zero);
        return windows;
    }

    public void Hide(Dictionary<IntPtr, uint> windows)
    {
        foreach (var window in new List<IntPtr>(hidden.Keys))
        {
            if (!StillOwnedBy(window, hidden[window]))
                hidden.Remove(window);
        }
        UpdateTabs(windows, hide: true);
    }

    public void Restore()
    {
        UpdateTabs(hidden, hide: false);
    }

    private void UpdateTabs(Dictionary<IntPtr, uint> windows, bool hide)
    {
        if (windows.Count == 0)
            return;

        ITaskbarList list = null;
        try
        {
            list = (ITaskbarList)Activator.CreateInstance(Type.GetTypeFromCLSID(
                new Guid("56FDF344-FD6D-11D0-958A-006097C9A090")));
            list.HrInit();
            foreach (var window in new List<KeyValuePair<IntPtr, uint>>(windows))
            {
                if (!StillOwnedBy(window.Key, window.Value) || !IsWindowVisible(window.Key))
                {
                    if (!hide)
                        hidden.Remove(window.Key);
                    continue;
                }
                try
                {
                    if (hide)
                    {
                        list.DeleteTab(window.Key);
                        hidden[window.Key] = window.Value;
                    }
                    else
                    {
                        list.AddTab(window.Key);
                        hidden.Remove(window.Key);
                    }
                }
                catch (COMException) { }
            }
        }
        catch (COMException) { }
        finally
        {
            if (list != null)
                Marshal.ReleaseComObject(list);
        }
    }

    private static bool StillOwnedBy(IntPtr window, uint processId)
    {
        uint owner;
        return GetWindowThreadProcessId(window, out owner) != 0 && owner == processId;
    }

    [ComImport, Guid("56FDF342-FD6D-11D0-958A-006097C9A090"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList
    {
        void HrInit();
        void AddTab(IntPtr window);
        void DeleteTab(IntPtr window);
    }

    private delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);
}
