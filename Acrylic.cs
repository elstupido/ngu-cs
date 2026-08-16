using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Ngu;

/// <summary>
/// Asks DWM to blur whatever is behind the window.
/// </summary>
/// <remarks>
/// This is the undocumented <c>SetWindowCompositionAttribute</c> route rather
/// than the documented <c>DWMWA_SYSTEMBACKDROP_TYPE</c>, for one reason: the
/// documented one refuses to do anything on a window with
/// <c>AllowsTransparency</c>, which is a layered window and has no composited
/// surface for DWM to put a backdrop under. This one is what every third-party
/// app has used since Windows 10 and it is worth finding out whether it behaves
/// differently, because the alternative is giving up either the frosted glass or
/// the ellipse.
/// </remarks>
internal static class Acrylic
{
    private enum AccentState
    {
        Disabled = 0,
        EnableGradient = 1,
        EnableTransparentGradient = 2,
        EnableBlurBehind = 3,
        EnableAcrylicBlurBehind = 4,
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public AccentState AccentState;
        public int AccentFlags;
        /// <summary>ABGR, and the alpha is the tint strength.</summary>
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(
        IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd, int attribute, ref int value, int size);

    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwcpRound = 2;

    /// <summary>
    /// Ask Windows to round the window's own corners.
    /// </summary>
    /// <remarks>
    /// Has to be DWM rather than a rounded <c>Border</c> in the XAML: the
    /// acrylic material is behind the whole window rectangle, so a rounded shape
    /// drawn *inside* it would still have square acrylic corners poking out.
    /// Only the compositor can round what the compositor is filling.
    /// </remarks>
    public static void RoundCorners(Window window)
    {
        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        var pref = DwmwcpRound;
        DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref pref, sizeof(int));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left, Right, Top, Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    /// <summary>
    /// Extend the glass frame across the whole client area.
    /// </summary>
    /// <remarks>
    /// Without this the acrylic is behind the window but nothing of it can be
    /// seen: a WPF window that is not <c>AllowsTransparency</c> paints an opaque
    /// surface over the entire client area, so the material sits underneath a
    /// solid black rectangle. Extending the frame with a margin of -1 tells DWM
    /// the whole client area is frame, and the backdrop comes through wherever
    /// WPF has not painted something on top of it.
    /// </remarks>
    public static void ExtendFrame(Window window)
    {
        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        DwmExtendFrameIntoClientArea(hwnd, ref margins);
    }

    private const int WcaAccentPolicy = 19;

    /// <summary>
    /// Turn on acrylic for <paramref name="window"/>. <paramref name="tint"/> is
    /// ABGR — alpha is how strongly the tint is laid over the blur.
    /// </summary>
    public static bool Apply(Window window, uint tint)
    {
        var hwnd = new WindowInteropHelper(window).EnsureHandle();

        var accent = new AccentPolicy
        {
            AccentState = AccentState.EnableAcrylicBlurBehind,
            GradientColor = tint,
        };

        var size = Marshal.SizeOf<AccentPolicy>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = WcaAccentPolicy,
                Data = ptr,
                SizeOfData = size,
            };
            return SetWindowCompositionAttribute(hwnd, ref data) != 0;
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }
}
