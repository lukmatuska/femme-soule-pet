using System.Runtime.InteropServices;

namespace JiuguiPet;

internal static class Program
{
    private const int SIGUSR1 = 10, SIGUSR2 = 12;

    [DllImport("libc", SetLastError = true)]
    private static extern int kill(int pid, int sig);

    private static int Main(string[] args)
    {
        L10n.InitFromArgs(args);
        bool wantClickThroughToggle = args.Contains("--toggle-click-through");
        bool autostart = args.Contains("--autostart"); // started by the session: never toggle an already running pet

        bool hyprland = HyprlandDesktop.IsAvailable && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
        bool x11 = !hyprland && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"));
        if (!hyprland && !x11)
        {
            Console.Error.WriteLine("Femme Soule Pet (Linux) needs Hyprland or an X11 session (DISPLAY is not set).");
            return 1;
        }
        if (x11 && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
            Console.Error.WriteLine("Warning: this Wayland compositor is not supported natively; running through XWayland (perching only sees X11 windows).");

        // Single instance: an exclusive lock file. A second launch pokes the running one instead:
        //   JiuguiPet                         -> toggle show/hide (there is no tray icon on Linux)
        //   JiuguiPet --toggle-click-through  -> toggle click-through (the only way back once it is on)
        //   JiuguiPet --autostart             -> exit quietly (used by the systemd unit / XDG autostart entry)
        string runDir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? Path.GetTempPath();
        string lockPath = Path.Combine(runDir, "jiuguipet.lock");
        string pidPath = Path.Combine(runDir, "jiuguipet.pid");
        FileStream lockFile;
        try
        {
            lockFile = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            if (autostart) return 0;
            if (int.TryParse(File.Exists(pidPath) ? File.ReadAllText(pidPath).Trim() : "", out int pid)
                && kill(pid, wantClickThroughToggle ? SIGUSR2 : SIGUSR1) == 0)
            {
                Console.WriteLine(wantClickThroughToggle ? "Toggled click-through on the running pet." : "Toggled the running pet's visibility.");
                return 0;
            }
            Console.Error.WriteLine("Femme Soule Pet is already running.");
            return 1;
        }
        File.WriteAllText(pidPath, Environment.ProcessId.ToString());

        // gtk-layer-shell needs the native Wayland backend; X11 mode needs GDK's Xlib backend
        Environment.SetEnvironmentVariable("GDK_BACKEND", hyprland ? "wayland" : "x11");
        Gtk.Application.Init();
        PetController controller;
        if (hyprland)
        {
            if (!LayerShell.gtk_layer_is_supported())
            {
                Console.Error.WriteLine("The compositor does not support wlr-layer-shell.");
                return 1;
            }
            Desktop.Current = new HyprlandDesktop();
            controller = new PetController(c => new LayerShellStage(c));
        }
        else
        {
            Desktop.Current = new X11Desktop();
            if (!Gdk.Screen.Default.IsComposited)
                Console.Error.WriteLine("No compositor running: using hard-edged shaped windows (opacity has no effect). Start one (e.g. picom) for smooth edges.");
            controller = new PetController(c => new X11Stage(c));
        }

        using var usr1 = PosixSignalRegistration.Create((PosixSignal)SIGUSR1, ctx =>
        {
            ctx.Cancel = true;
            Gtk.Application.Invoke((_, _) => controller.ToggleManualVisibility());
        });
        using var usr2 = PosixSignalRegistration.Create((PosixSignal)SIGUSR2, ctx =>
        {
            ctx.Cancel = true;
            Gtk.Application.Invoke((_, _) => controller.ToggleClickThrough());
        });
        using var term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, ctx =>
        {
            ctx.Cancel = true;
            Gtk.Application.Invoke((_, _) => controller.Quit());
        });
        using var intr = PosixSignalRegistration.Create(PosixSignal.SIGINT, ctx =>
        {
            ctx.Cancel = true;
            Gtk.Application.Invoke((_, _) => controller.Quit());
        });

        Gtk.Application.Run();
        try { File.Delete(pidPath); } catch { }
        lockFile.Dispose();
        return 0;
    }
}
