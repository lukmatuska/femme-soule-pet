using System.Reflection;
using System.Runtime.InteropServices;

namespace JiuguiPet;

/// <summary>
/// StatusNotifierItem tray icon via libayatana-appindicator (or the older libappindicator3), exporting the
/// pet's own GTK menu. Works with SNI hosts: Hyprland/sway bars, KDE, Xfce, GNOME + AppIndicator extension.
/// Optional: without the library the pet simply has no tray icon.
/// </summary>
internal static class Tray
{
    private const string Lib = "appindicator";
    private const int CategoryApplicationStatus = 0, StatusActive = 1;

    static Tray()
    {
        NativeLibrary.SetDllImportResolver(typeof(Tray).Assembly, (name, _, _) =>
        {
            if (name != Lib) return IntPtr.Zero;
            foreach (string candidate in new[] { "libayatana-appindicator3.so.1", "libappindicator3.so.1" })
                if (NativeLibrary.TryLoad(candidate, out IntPtr handle)) return handle;
            return IntPtr.Zero;
        });
    }

    [DllImport(Lib)] private static extern IntPtr app_indicator_new_with_path(string id, string iconName, int category, string iconThemePath);
    [DllImport(Lib)] private static extern void app_indicator_set_status(IntPtr indicator, int status);
    [DllImport(Lib)] private static extern void app_indicator_set_title(IntPtr indicator, string title);
    [DllImport(Lib)] private static extern void app_indicator_set_menu(IntPtr indicator, IntPtr menu);
    [DllImport(Lib)] private static extern void app_indicator_set_secondary_activate_target(IntPtr indicator, IntPtr menuItem);

    /// <summary>Shows the tray icon; middle-click activates <paramref name="middleClickItem"/>.</summary>
    public static bool TryCreate(Gtk.Menu menu, Gtk.MenuItem middleClickItem, string title)
    {
        try
        {
            // SNI hosts load icons by name from a theme path, so export the embedded app.ico as a PNG once
            string dir = Path.Combine(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? Path.GetTempPath(), "jiuguipet-icons");
            Directory.CreateDirectory(dir);
            using (Stream? ico = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
            {
                if (ico == null) return false;
                using var pixbuf = new Gdk.Pixbuf(ico);
                pixbuf.Save(Path.Combine(dir, "jiuguipet.png"), "png");
            }

            IntPtr indicator = app_indicator_new_with_path("femme-soule-pet", "jiuguipet", CategoryApplicationStatus, dir);
            if (indicator == IntPtr.Zero) return false;
            app_indicator_set_title(indicator, title);
            app_indicator_set_menu(indicator, menu.Handle);
            app_indicator_set_secondary_activate_target(indicator, middleClickItem.Handle);
            app_indicator_set_status(indicator, StatusActive);
            return true;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            Console.Error.WriteLine("No tray icon: install libayatana-appindicator (or libappindicator-gtk3) for one.");
            return false;
        }
    }
}
