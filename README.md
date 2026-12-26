# Femme Soule Desktop Pet / 酒诡桌宠

> **Unofficial Fan-Made / Non-Commercial Project**
> This is a free, non-commercial fan-made Windows desktop pet inspired by **Femme Soule** from *PUKEY GODDESS SHOT TRICK* (© Alliance Arts / WHO YOU). This project is not affiliated with, endorsed by, or officially connected to Alliance Arts or WHO YOU.
> The MIT license in [LICENSE](./LICENSE) applies **to the C# source code only** and does not grant rights to the character likeness or fan-made art/audio assets. If the rights holder requests removal, this repository and its releases will be taken down immediately.

---

## Download (Windows 10 / 11 x64)

Grab the latest single-file executable from **[GitHub Releases](https://github.com/mojingjing-git/femme-soule-pet/releases/latest)**:

- **`FemmeSoulePet-v1.0.0-win-x64-standalone.exe`** *(~75 MB, Recommended)* — Self-contained single `.exe`, double-click to run with zero installation or runtime required.
- **`FemmeSoulePet-v1.0.0-win-x64-lite.exe`** *(~6.8 MB)* — Lightweight single `.exe` for PCs that already have the .NET 8 Desktop Runtime installed.

> **Windows SmartScreen Note**: Because this is an unsigned indie `.exe`, Windows Defender SmartScreen may show a blue prompt on first launch. Click **"More info" → "Run anyway"** to run, or build directly from source below.

---

## Features

- **44 Hand-Drawn Animation Frames · 12 Actions**: Taskbar patrol, duck-squeak poke & 3-hit rage bonk, 6-frame bottle chug → spiral-eye drunk sway → passed-out sleep, headpat vibing, hide & peek, side-edge monitor peek, panicked sprint, and idle stare.
- **120Hz Zero-Copy Rendering**: Native Win32 layered window (`UpdateLayeredWindow` + persistent `DIBSurface`) with bottom-locked shear so she stays flush on your taskbar with zero bottom gap on both dark and pure white screens.
- **Spring-Damper Collar Drag & Window Perching**: Grab her to dangle and swing with real second-order spring-damper pendulum physics; release her over any open window's title bar to let her perch and patrol on top of it.
- **Clone Army (up to ×7)**: Summon up to 6 independent clones (7 pets total) roaming simultaneously, or clear them in one click from the system tray.
- **Automatic Language Detection**: Automatically switches between **Chinese** (on `zh-*` Windows systems) and **English** (on all non-Chinese systems). Override manually with `--lang=en` or `--lang=zh`.
- **Work-Friendly Controls**: Click-through mode, auto-hide during fullscreen games/videos, 6 size presets (up to 4K giant), opacity presets, multi-monitor switching, and optional launch on startup.

## Controls

| Action | Effect |
|---|---|
| **Left Click** | Duck squeak SFX + startled puff; **3× rapid clicks** triggers rage bonk |
| **Double Click** | Headpat happy vibing dance |
| **Click & Drag** | Pick up by the collar with pendulum swing physics; drop on top of a window to perch |
| **Right Click** (Pet or Tray Icon) | Open full menu (feed drink, summon clones, size, FPS, opacity, monitor, click-through, startup, quit) |

---

## Build from Source (Windows)

Requires [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows:

```powershell
# Run directly
dotnet run --project src/JiuguiPet/JiuguiPet.csproj

# Test English UI on a Chinese Windows system
dotnet run --project src/JiuguiPet/JiuguiPet.csproj -- --lang=en

# Publish self-contained single-file executable
dotnet publish src/JiuguiPet/JiuguiPet.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
  -o dist-standalone
```

---

## Linux (Hyprland / X11)

The Linux build is source-only for now. It picks its backend at launch:

- **Hyprland**: native Wayland. The pet is drawn into a transparent layer-shell overlay on each monitor, and clicks outside her pass through to your windows.
- **X11**: works with any EWMH window manager (i3, KDE/GNOME on X11, Xfce, Openbox, ...). Run a compositor such as `picom` for smooth edges and the opacity setting. Without one she still works, with hard edges.
- **Other Wayland compositors**: not supported natively. She runs through XWayland and can only perch on X11 windows.

**Requirements:** .NET 8 SDK (newer SDKs work too), GTK 3, `gtk-layer-shell` (Hyprland only), and `pw-play`, `paplay` or `aplay` for the poke sound. Optional: `libayatana-appindicator` (or the older `libappindicator-gtk3`) for the tray icon.

```bash
# Arch (skip if you use the package below: makepkg -s installs its own dependencies)
sudo pacman -S dotnet-sdk gtk3 gtk-layer-shell libayatana-appindicator

# Debian / Ubuntu
sudo apt install dotnet-sdk-8.0 libgtk-3-0 libgtk-layer-shell0 libayatana-appindicator3-1
```

**Arch Linux:** build and install a native package from this checkout. Only committed changes on the current branch are built.

```bash
cd packaging/arch
makepkg -si
```

This installs `femme-soule-pet` (about 13 MB, using the system .NET runtime), plus an app-launcher entry and an icon. Start it from your launcher or run `femme-soule-pet`. Uninstall with `sudo pacman -R femme-soule-pet`. `makepkg` rewrites the `pkgver=` line in the PKGBUILD on every build; that change is safe to discard.

**Other distros:** build and install for your user only (no root), with an app-launcher entry and icon:

```bash
packaging/linux/install.sh              # build + install to ~/.local (re-run to update)
packaging/linux/install.sh --uninstall  # remove it again
```

This installs `~/.local/bin/femme-soule-pet` (about 13 MB, using the system .NET runtime) plus `~/.local/share/applications/femme-soule-pet.desktop`.

**Run from source without installing:**

```bash
dotnet run --project src/JiuguiPet/JiuguiPet.csproj
```

**Publish a self-contained single file** (about 44 MB):

```bash
dotnet publish src/JiuguiPet/JiuguiPet.csproj -c Release -r linux-x64 \
  --self-contained true -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true \
  -o dist-linux
```

**Differences from Windows:**

| | On Linux |
|---|---|
| **Tray icon** | Shown in StatusNotifierItem trays (Hyprland/sway bars such as Waybar or Noctalia, KDE, Xfce, GNOME with the AppIndicator extension) when `libayatana-appindicator` is installed. It has the same menu as right-clicking the pet; middle-click shows or hides her. Launching `JiuguiPet` again also shows or hides the running pet. |
| **Click-through** | Once on, the pet can't be right-clicked. Run `JiuguiPet --toggle-click-through` to turn it off. |
| **Perching** | Drop her with the cursor on a window's top edge. On Hyprland this works on tiled windows too. |
| **Launch on startup** | The menu toggle installs and enables a systemd user unit (`~/.config/systemd/user/femme-soule-pet.service`, started with `graphical-session.target`: Hyprland, GNOME, KDE, uwsm) and an XDG autostart entry (`~/.config/autostart/JiuguiPet.desktop`: Xfce, LXQt, i3 with dex). Both start the pet with `--autostart`, so if a session runs both, the second start exits quietly. If your session starts neither, add `JiuguiPet --autostart` to your compositor's startup commands. The entries point at the binary you toggled it from, so toggle it from the installed one. |
| **Settings** | `~/.config/JiuguiPet/settings.json` |

Hyprland keybind to show or hide her:

```ini
bind = SUPER, P, exec, /path/to/JiuguiPet   # or: femme-soule-pet
```

---

## 中文说明（酒诡桌宠）

基于《酒鬼女神的酒诡》（*PUKEY GODDESS SHOT TRICK*）角色「梵·醺儿 / 酒诡」制作的非官方免费同人 Windows 桌面宠物，支持 **Windows 10/11 64 位系统**，独立单文件双击即用。

- **下载方式**：前往 [Releases 页面](https://github.com/mojingjing-git/femme-soule-pet/releases/latest) 下载 `standalone.exe`（独立单文件版，约 75 MB，免安装运行库）或 `lite.exe`（轻量版，约 6.8 MB，需已装 .NET 8 桌面运行时）。
- **主要互动**：左键单击触发小黄鸭叫、连戳 3 下暴走、双击摸头蹦迪、按住拎起弹簧阻尼甩动并可松手趴在窗口顶边、右键托盘喂酒连招 / 召唤分身（上限 7 只）/ 鼠标穿透 / 全屏自动隐藏 / 调大小与多屏切换。
- **自动多语言**：中文系统自动显示中文界面，非中文系统自动切换英文界面；也可通过命令行参数 `--lang=en` 或 `--lang=zh` 手动指定。
- **Linux 支持**：支持 Hyprland（原生 Wayland layer-shell）与 X11（任意 EWMH 窗口管理器，建议配合 picom 等合成器）。需要 .NET 8 SDK、GTK 3 和 gtk-layer-shell，使用 `dotnet run --project src/JiuguiPet/JiuguiPet.csproj` 运行；Arch 用户可在 `packaging/arch` 目录执行 `makepkg -si` 安装原生软件包（命令为 `femme-soule-pet`）；其他发行版可运行 `packaging/linux/install.sh` 安装到 `~/.local`（含应用菜单入口）。安装 `libayatana-appindicator` 后会显示托盘图标（中键显示/隐藏）；再次启动程序也可显示或隐藏桌宠，`--toggle-click-through` 可关闭鼠标穿透。“开机自动启动”会同时注册 systemd 用户服务与 XDG 自启动项。详见上方英文 Linux 说明。
- **版权声明**：本项目为个人非营利同人作品，与 Alliance Arts 及 WHO YOU 无官方关联。MIT 开源协议仅适用于本项目 C# 源代码，不包含角色形象与音画素材；如版权方有下架要求将第一时间配合处理。
