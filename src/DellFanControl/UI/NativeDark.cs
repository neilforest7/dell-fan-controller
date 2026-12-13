using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DellFanControl.UI;

/// <summary>
/// Opts the process into Win11 dark mode so native chrome (scrollbars, menus, tooltips)
/// is drawn dark instead of blinding white. Ordinals are undocumented; failures are ignored.
/// </summary>
internal static class NativeDark
{
    [DllImport("uxtheme.dll", EntryPoint = "#135", SetLastError = true)]
    private static extern int SetPreferredAppMode(int appMode);

    [DllImport("uxtheme.dll", EntryPoint = "#136", SetLastError = true)]
    private static extern void FlushMenuThemes();

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hWnd, string subApp, string subIdList);

    /// <summary>Darkens the native scrollbars of a scrollable container.</summary>
    public static void DarkenScrollbars(Control control)
    {
        if (control == null || !control.IsHandleCreated) return;
        try { SetWindowTheme(control.Handle, "DarkMode_Explorer", null); } catch { }
    }

    public static void Init()
    {
        try
        {
            if (Environment.OSVersion.Version.Build < 22000) return; // Win11 only
            SetPreferredAppMode(2); // ForceDark
            FlushMenuThemes();
        }
        catch { /* older Windows: keep light chrome */ }
    }
}
