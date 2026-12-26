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

        if (!Hyprland.IsAvailable)
        {
            Console.Error.WriteLine("Femme Soule Pet (Linux) currently supports Hyprland only: HYPRLAND_INSTANCE_SIGNATURE is not set or its IPC socket was not found.");
            return 1;
        }

        // Single instance: an exclusive lock file. A second launch pokes the running one instead:
        //   JiuguiPet                         -> toggle show/hide (there is no tray icon on Linux)
        //   JiuguiPet --toggle-click-through  -> toggle click-through (the only way back once it is on)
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

        // gtk-layer-shell needs the native Wayland backend
        Environment.SetEnvironmentVariable("GDK_BACKEND", "wayland");
        Gtk.Application.Init();
        if (!LayerShell.gtk_layer_is_supported())
        {
            Console.Error.WriteLine("The compositor does not support wlr-layer-shell.");
            return 1;
        }

        var controller = new PetController();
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
