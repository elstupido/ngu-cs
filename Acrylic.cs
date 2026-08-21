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
    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public Glass AccentState;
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
    /// Put <paramref name="material"/> behind <paramref name="window"/>.
    /// <paramref name="tint"/> is ABGR — the alpha is how strongly the tint is
    /// laid over whatever the material is doing.
    /// </summary>
    /// <remarks>
    /// The tint alpha does different work in each material, and this is the
    /// whole reason to have a knob rather than a constant: in
    /// <see cref="Glass.Acrylic"/> it is how much colour sits over the frost, in
    /// <see cref="Glass.Sheet"/> it is the opacity of the pane itself, and in
    /// <see cref="Glass.Off"/> and <see cref="Glass.Blur"/> it does nothing at
    /// all. There is no single number that reads the same across them.
    /// </remarks>
    public static bool Apply(Window window, Glass material, uint tint)
    {
        var hwnd = new WindowInteropHelper(window).EnsureHandle();

        var accent = new AccentPolicy
        {
            AccentState = material,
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

/// <summary>
/// What DWM puts inside the window rectangle, behind everything WPF draws.
/// </summary>
/// <remarks>
/// The five <c>ACCENT_STATE</c> values <see cref="Acrylic.Apply"/> takes, named
/// for what they look like rather than for what the header calls them. Same
/// mechanism throughout — only the material changes — so moving between them
/// costs one call and no window styles.
/// </remarks>
public enum Glass
{
    /// <summary>
    /// No material at all: the extended frame, and the desktop through it.
    /// </summary>
    /// <remarks>
    /// See-through rather than black because the frame is extended across the
    /// client area — on Windows 8 and later that is not the old Aero glass, it
    /// is nothing, so a window that paints no background is simply not there.
    /// </remarks>
    Off = 0,

    /// <summary>Flat tint, opaque. The alpha in the tint is ignored.</summary>
    Solid = 1,

    /// <summary>Flat tint that honours its alpha: coloured glass, no blur.</summary>
    Sheet = 2,

    /// <summary>Gaussian blur of what is behind, the Windows 10 way. No tint.</summary>
    Blur = 3,

    /// <summary>Blur, noise and tint together: the frosted material.</summary>
    Acrylic = 4,
}
