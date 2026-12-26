using System.Drawing;

namespace JiuguiPet;

/// <summary>A top-level window of another app, in global logical pixels (frame/title bar included).</summary>
internal readonly record struct DesktopWindow(long Id, Rectangle Bounds, bool Visible, bool Fullscreen, int Pid);

internal readonly record struct DesktopMonitor(string Name, Rectangle Bounds, Rectangle WorkingArea, bool Primary);

/// <summary>What the pet needs to know about the desktop; implemented per Linux session type.</summary>
internal interface IDesktop
{
    /// <summary>Windows ordered topmost first.</summary>
    List<DesktopWindow> QueryWindows();
    List<DesktopMonitor> QueryMonitors();
    bool IsForegroundFullscreen();
    Point? GetCursorPos();
}

internal static class Desktop
{
    public static IDesktop Current { get; set; } = null!;
}
