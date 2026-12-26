using System.Text.Json;
#if !LINUX
using Microsoft.Win32;
#endif

namespace JiuguiPet;

internal sealed class PetSettings
{
    public int PetSize { get; set; } = DefaultSizeForPrimaryScreen();

    private static int DefaultSizeForPrimaryScreen()
    {
        try
        {
            int h = Screen.PrimaryScreen?.Bounds.Height ?? 1080;
            return Math.Clamp((int)Math.Round(h * 0.145), 180, 300);
        }
        catch { return 200; }
    }
    public int TargetFps { get; set; } = 12; // 12 = 1拍2, 8 = 1拍3, 6 = 1拍4, 0 = manifest default
    public bool ClickThrough { get; set; } = false;
    public bool HideOnFullscreen { get; set; } = true;
    public bool AllowWindowPerch { get; set; } = true;
    public bool AutoBehavior { get; set; } = true;
    public bool AvoidCursor { get; set; } = false;
    public bool SoundEnabled { get; set; } = true;
    public byte Opacity { get; set; } = 255;
    public int PreferredMonitor { get; set; } = 0;

    private static readonly string ConfigDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JiuguiPet");
    private static readonly string ConfigPath = Path.Combine(ConfigDir, "settings.json");

    public static PetSettings Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                string json = File.ReadAllText(ConfigPath);
                var loaded = JsonSerializer.Deserialize<PetSettings>(json);
                if (loaded != null)
                {
                    loaded.PetSize = Math.Clamp(loaded.PetSize, 100, 480);
                    loaded.Opacity = Math.Clamp(loaded.Opacity, (byte)80, (byte)255);
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to defaults on corrupted config
        }
        return new PetSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ConfigPath, json);
        }
        catch
        {
            // Non-fatal persistence failure
        }
    }

#if LINUX
    // Linux autostart, two ways so it works almost everywhere. Both pass --autostart, which makes a
    // duplicate start exit quietly instead of toggling the running pet:
    //  - systemd user unit bound to graphical-session.target (Hyprland's hyprland-session.target, GNOME, KDE, uwsm)
    //  - XDG autostart entry (Xfce, LXQt, i3 + dex, ...)
    private const string UnitName = "femme-soule-pet.service";
    private static readonly string ConfigHome = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    private static readonly string UnitPath = Path.Combine(ConfigHome, "systemd", "user", UnitName);
    private static readonly string UnitWantsLink = Path.Combine(ConfigHome, "systemd", "user", "graphical-session.target.wants", UnitName);
    private static readonly string AutostartPath = Path.Combine(ConfigHome, "autostart", "JiuguiPet.desktop");

    public static bool IsAutoStartEnabled() => File.Exists(UnitWantsLink) || File.Exists(AutostartPath);

    public static void SetAutoStart(bool enable)
    {
        try
        {
            if (!enable)
            {
                Systemctl("disable", UnitName);
                File.Delete(UnitPath);
                File.Delete(AutostartPath);
                Systemctl("daemon-reload");
                return;
            }
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exePath)) return;

            Directory.CreateDirectory(Path.GetDirectoryName(UnitPath)!);
            File.WriteAllText(UnitPath,
                "[Unit]\nDescription=Femme Soule desktop pet\nPartOf=graphical-session.target\nAfter=graphical-session.target\n\n" +
                $"[Service]\nExecStart=\"{exePath.Replace("%", "%%")}\" --autostart\n" +
                // Restart covers starting before the compositor exported its environment to systemd
                "Restart=on-failure\nRestartSec=3\n\n[Install]\nWantedBy=graphical-session.target\n");
            Directory.CreateDirectory(Path.GetDirectoryName(AutostartPath)!);
            File.WriteAllText(AutostartPath,
                $"[Desktop Entry]\nType=Application\nName=Femme Soule Pet\nExec=\"{exePath}\" --autostart\nX-GNOME-Autostart-enabled=true\n");
            Systemctl("daemon-reload");
            Systemctl("enable", UnitName);
        }
        catch
        {
            // Ignore filesystem permission issues / missing systemd (the XDG entry still works)
        }
    }

    private static void Systemctl(params string[] args)
    {
        try
        {
            using var p = System.Diagnostics.Process.Start("systemctl", new[] { "--user" }.Concat(args));
            p?.WaitForExit(5000);
        }
        catch
        {
            // No systemd: XDG autostart only
        }
    }
#else
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "JiuguiPet";

    public static bool IsAutoStartEnabled()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false);
            return key?.GetValue(RunValueName) is string val && !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public static void SetAutoStart(bool enable)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
            if (key == null) return;
            if (enable)
            {
                string? exePath = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exePath))
                {
                    key.SetValue(RunValueName, $"\"{exePath}\"");
                }
            }
            else
            {
                key.DeleteValue(RunValueName, false);
            }
        }
        catch
        {
            // Ignore registry permission issues
        }
    }
#endif
}
