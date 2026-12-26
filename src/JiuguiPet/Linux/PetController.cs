using System.Drawing;

namespace JiuguiPet;

/// <summary>Linux/Hyprland controller: same menu and behaviour as the WinForms PetController, minus the tray icon.</summary>
internal sealed class PetController
{
    private readonly SpriteBank _sprites;
    private readonly PetSettings _settings;
    private readonly List<Overlay> _overlays = new();
    private readonly Gtk.Menu _menu;

    private readonly PetView _mainPet;
    private readonly List<PetView> _clones = new();
    private bool _hiddenForFullscreen;
    private bool _manuallyHidden;

    private PetView? _pressedPet;
    private Point _cursor = new(-100000, -100000);
    private long _lastCursorPoll;

    // Menu items needing check-state sync
    private bool _syncing;
    private Gtk.CheckMenuItem _miClickThrough = null!;
    private Gtk.CheckMenuItem _miSound = null!;
    private Gtk.CheckMenuItem _miAutoBehavior = null!;
    private Gtk.CheckMenuItem _miAvoidCursor = null!;
    private Gtk.CheckMenuItem _miHideFullscreen = null!;
    private Gtk.CheckMenuItem _miAllowPerch = null!;
    private Gtk.CheckMenuItem _miAutoStart = null!;
    private Gtk.MenuItem _miHideShow = null!;
    private Gtk.Menu _screenMenu = null!;
    private readonly Dictionary<int, Gtk.CheckMenuItem> _sizeItems = new();
    private readonly Dictionary<int, Gtk.CheckMenuItem> _fpsItems = new();
    private readonly Dictionary<byte, Gtk.CheckMenuItem> _opacityItems = new();

    private const int MaxClones = 6;

    public IEnumerable<PetView> AllPets => _clones.Prepend(_mainPet);

    public PetController()
    {
        _sprites = new SpriteBank();
        _settings = PetSettings.Load();
        _menu = BuildMenu();

        Screen[] screens = Screen.AllScreens;
        Screen startScreen = screens.Length > _settings.PreferredMonitor && _settings.PreferredMonitor >= 0
            ? screens[_settings.PreferredMonitor]
            : (Screen.PrimaryScreen ?? screens[0]);

        _mainPet = new PetView(_sprites, _settings, startScreen);
        _mainPet.Brain.AngryTriplePokeTriggered += () =>
        {
            if (_clones.Count < 2) SpawnClone();
        };

        Gdk.Display display = Gdk.Display.Default;
        for (int i = 0; i < display.NMonitors; i++)
        {
            var ov = new Overlay(display.GetMonitor(i), this);
            ov.ShowAll();
            _overlays.Add(ov);
        }

        SyncMenuChecks();
        GLib.Timeout.Add(7, OnFrameTick);
        GLib.Timeout.Add(700, OnMonitorTick);
    }

    // ---------------- Menu ----------------

    private static Gtk.MenuItem Item(Gtk.Menu menu, string label, Action onClick)
    {
        var item = new Gtk.MenuItem(label);
        item.Activated += (_, _) => onClick();
        menu.Append(item);
        return item;
    }

    private Gtk.CheckMenuItem Check(Gtk.Menu menu, string label, Action onClick, bool radio = false)
    {
        var item = new Gtk.CheckMenuItem(label) { DrawAsRadio = radio };
        item.Activated += (_, _) => { if (!_syncing) onClick(); };
        menu.Append(item);
        return item;
    }

    private static Gtk.Menu SubMenu(Gtk.Menu parent, string label)
    {
        var sub = new Gtk.Menu();
        parent.Append(new Gtk.MenuItem(label) { Submenu = sub });
        return sub;
    }

    private Gtk.Menu BuildMenu()
    {
        var menu = new Gtk.Menu();

        // Quick action triggers
        Item(menu, L10n.T("🍺 喂她喝酒（连招）", "🍺 Feed Drink (Combo)"), () => EachPet(p => p.Brain.TriggerDrinkCombo()));
        Item(menu, L10n.T("🎵 摸头开心蹦迪", "🎵 Headpat & Vibe"), () => EachPet(p => p.Brain.SetState("happy_vibing", 3.5f, new QueuedAction("walk", 0f))));
        Item(menu, L10n.T("👀 缩头暗中观察", "👀 Hide & Peek"), () => EachPet(p => p.Brain.SetState("peek_hide", 3.2f, new QueuedAction("walk", 0f))));
        Item(menu, L10n.T("👉 屏幕侧边偷窥", "👉 Side Edge Peek"), () => _mainPet.Brain.SetState("side_peek", 3.8f));
        Item(menu, L10n.T("💤 喝断片趴底睡", "💤 Pass Out & Sleep"), () => EachPet(p => p.Brain.SetState("sleep_passed_out", 10f, new QueuedAction("walk", 0f))));
        Item(menu, L10n.T("💢 惹她暴走炸毛", "💢 Trigger Rage Mode"), () => EachPet(p => p.Brain.SetState("angry_bonk", 2.5f, new QueuedAction("run_panic", 2.2f), new QueuedAction("walk", 0f))));
        Item(menu, L10n.T("🚶 恢复巡逻", "🚶 Back to Patrol"), () => EachPet(p => p.Brain.SetState("walk", 0f)));
        menu.Append(new Gtk.SeparatorMenuItem());

        // Clones
        Item(menu, L10n.T("👯 召唤一只分身酒诡", "👯 Summon Clone"), SpawnClone);
        Item(menu, L10n.T("🧹 收回全部分身", "🧹 Clear All Clones"), ClearClones);
        menu.Append(new Gtk.SeparatorMenuItem());

        var sizeMenu = SubMenu(menu, L10n.T("📐 尺寸大小", "📐 Size"));
        foreach (var (zh, en, px) in new[]
        {
            ("极小 (140px)", "Tiny (140px)", 140),
            ("小巧 (180px)", "Small (180px)", 180),
            ("标准 (220px)", "Standard (220px)", 220),
            ("大只 (280px)", "Large (280px)", 280),
            ("超大 (350px)", "XL (350px)", 350),
            ("4K 巨型 (440px)", "4K Giant (440px)", 440)
        })
        {
            _sizeItems[px] = Check(sizeMenu, L10n.T(zh, en), () =>
            {
                _settings.PetSize = px;
                _settings.Save();
                _mainPet.Brain.UpdateSize(px);
                foreach (var c in _clones) c.Brain.UpdateSize((int)(px * 0.82f));
                SyncMenuChecks();
            }, radio: true);
        }

        var fpsMenu = SubMenu(menu, L10n.T("⚡ 动作拍数", "⚡ Animation Rate"));
        foreach (var (zh, en, fps) in new[]
        {
            ("1拍2 · 丝滑 (12 FPS)", "On 2s · Smooth (12 FPS)", 12),
            ("1拍3 · 轻快 (8 FPS)", "On 3s · Snappy (8 FPS)", 8),
            ("1拍4 · 省电 (6 FPS)", "On 4s · Eco (6 FPS)", 6),
            ("默认混合节奏", "Auto Mixed Pace", 0)
        })
        {
            _fpsItems[fps] = Check(fpsMenu, L10n.T(zh, en), () =>
            {
                _settings.TargetFps = fps;
                _settings.Save();
                SyncMenuChecks();
            }, radio: true);
        }

        var opMenu = SubMenu(menu, L10n.T("👻 透明度", "👻 Opacity"));
        foreach (var (zh, en, alpha) in new[]
        {
            ("100% 不透明", "100% Solid", (byte)255),
            ("85% 轻透", "85% Light", (byte)217),
            ("65% 半透摸鱼", "65% Semi-Ghost", (byte)166),
            ("45% 隐身挂机", "45% Stealth", (byte)115)
        })
        {
            _opacityItems[alpha] = Check(opMenu, L10n.T(zh, en), () =>
            {
                _settings.Opacity = alpha;
                _settings.Save();
                SyncMenuChecks();
            }, radio: true);
        }

        _screenMenu = SubMenu(menu, L10n.T("🖥️ 切换显示器", "🖥️ Switch Monitor"));
        menu.Append(new Gtk.SeparatorMenuItem());

        // Behavior toggles
        _miSound = Check(menu, L10n.T("🔊 点击音效", "🔊 Duck Squeak SFX"), () =>
        {
            _settings.SoundEnabled = !_settings.SoundEnabled;
            _settings.Save();
            if (_settings.SoundEnabled) _sprites.PlayPokeSound();
            SyncMenuChecks();
        });
        _miClickThrough = Check(menu, L10n.T("🖱️ 鼠标穿透（办公防误触）", "🖱️ Click-Through Mode"), ToggleClickThrough);
        _miAutoBehavior = Check(menu, L10n.T("🎲 自主整活巡逻", "🎲 Autonomous Chaos"), () =>
        {
            _settings.AutoBehavior = !_settings.AutoBehavior;
            _settings.Save();
            SyncMenuChecks();
        });
        _miAvoidCursor = Check(menu, L10n.T("💨 鼠标靠近就躲开", "💨 Dodge Mouse Cursor"), () =>
        {
            _settings.AvoidCursor = !_settings.AvoidCursor;
            _settings.Save();
            SyncMenuChecks();
        });
        _miAllowPerch = Check(menu, L10n.T("🪟 拖拽允许趴在窗口顶边", "🪟 Perch on Window Tops"), () =>
        {
            _settings.AllowWindowPerch = !_settings.AllowWindowPerch;
            _settings.Save();
            SyncMenuChecks();
        });
        _miHideFullscreen = Check(menu, L10n.T("🎮 全屏应用自动隐藏", "🎮 Auto-Hide in Fullscreen"), () =>
        {
            _settings.HideOnFullscreen = !_settings.HideOnFullscreen;
            _settings.Save();
            if (!_settings.HideOnFullscreen && _hiddenForFullscreen)
            {
                _hiddenForFullscreen = false;
                UpdateAllVisibility();
            }
            SyncMenuChecks();
        });
        _miAutoStart = Check(menu, L10n.T("🚀 开机自动启动", "🚀 Launch on Startup"), () =>
        {
            PetSettings.SetAutoStart(!PetSettings.IsAutoStartEnabled());
            SyncMenuChecks();
        });
        menu.Append(new Gtk.SeparatorMenuItem());

        _miHideShow = Item(menu, L10n.T("🙈 暂时藏起来", "🙈 Hide Pet"), ToggleManualVisibility);
        Item(menu, L10n.T("❌ 退出酒诡桌宠", "❌ Quit Femme Soule Pet"), Quit);

        menu.ShowAll();
        return menu;
    }

    private void RebuildScreenMenu()
    {
        foreach (Gtk.Widget w in _screenMenu.Children) { _screenMenu.Remove(w); w.Destroy(); }
        Screen[] all = Screen.AllScreens;
        for (int i = 0; i < all.Length; i++)
        {
            int idx = i;
            Screen s = all[i];
            string primaryTag = s.Primary ? L10n.T(" [主屏]", " [Primary]") : "";
            string name = L10n.T(
                $"显示器 {i + 1} {s.DeviceName} ({s.Bounds.Width}×{s.Bounds.Height}){primaryTag}",
                $"Monitor {i + 1} {s.DeviceName} ({s.Bounds.Width}×{s.Bounds.Height}){primaryTag}");
            var item = new Gtk.CheckMenuItem(name) { DrawAsRadio = true, Active = _mainPet.Brain.CurrentScreen.DeviceName == s.DeviceName };
            item.Activated += (_, _) =>
            {
                if (_syncing) return;
                _settings.PreferredMonitor = idx;
                _settings.Save();
                _mainPet.Brain.MoveToScreen(s);
            };
            _screenMenu.Append(item);
        }
        _screenMenu.ShowAll();
    }

    private void SyncMenuChecks()
    {
        _syncing = true;
        _miSound.Active = _settings.SoundEnabled;
        _miClickThrough.Active = _settings.ClickThrough;
        _miAutoBehavior.Active = _settings.AutoBehavior;
        _miAvoidCursor.Active = _settings.AvoidCursor;
        _miAllowPerch.Active = _settings.AllowWindowPerch;
        _miHideFullscreen.Active = _settings.HideOnFullscreen;
        _miAutoStart.Active = PetSettings.IsAutoStartEnabled();
        _miHideShow.Label = _manuallyHidden
            ? L10n.T("👀 叫她出来", "👀 Show Pet")
            : L10n.T("🙈 暂时藏起来", "🙈 Hide Pet");
        foreach (var kv in _sizeItems) kv.Value.Active = kv.Key == _settings.PetSize;
        foreach (var kv in _fpsItems) kv.Value.Active = kv.Key == _settings.TargetFps;
        foreach (var kv in _opacityItems) kv.Value.Active = kv.Key == _settings.Opacity;
        _syncing = false;
    }

    private void ShowMenu(Gdk.Event trigger)
    {
        _syncing = true;
        RebuildScreenMenu();
        _syncing = false;
        SyncMenuChecks();
        _menu.PopupAtPointer(trigger);
    }

    // ---------------- Pets ----------------

    private void SpawnClone()
    {
        if (_clones.Count >= MaxClones) return;
        int cloneSize = Math.Clamp((int)(_settings.PetSize * (0.72 + _clones.Count * 0.04)), 100, 260);
        var clone = new PetView(_sprites, _settings, _mainPet.Brain.CurrentScreen, isClone: true, sizeOverride: cloneSize)
        {
            Visible = !_manuallyHidden && !_hiddenForFullscreen
        };
        _clones.Add(clone);
    }

    private void ClearClones()
    {
        foreach (var c in _clones) DamageAll(c.CanvasRect);
        if (_pressedPet != null && _pressedPet != _mainPet) _pressedPet = null;
        _clones.Clear();
    }

    public void ToggleManualVisibility()
    {
        _manuallyHidden = !_manuallyHidden;
        UpdateAllVisibility();
        SyncMenuChecks();
    }

    public void ToggleClickThrough()
    {
        _settings.ClickThrough = !_settings.ClickThrough;
        _settings.Save();
        SyncMenuChecks();
    }

    private void UpdateAllVisibility()
    {
        bool shouldShow = !_manuallyHidden && !_hiddenForFullscreen;
        EachPet(p =>
        {
            if (p.Visible == shouldShow) return;
            p.Visible = shouldShow;
            p.ResetClock();
            DamageAll(p.CanvasRect);
        });
        UpdateInputRegions();
    }

    private void EachPet(Action<PetView> action)
    {
        action(_mainPet);
        foreach (var c in _clones) action(c);
    }

    private void DamageAll(Rectangle r)
    {
        foreach (var ov in _overlays) ov.Damage(r);
    }

    private void UpdateInputRegions()
    {
        Rectangle[] hits = _settings.ClickThrough
            ? Array.Empty<Rectangle>()
            : AllPets.Where(p => p.Visible).Select(p => p.HitRect).ToArray();
        foreach (var ov in _overlays) ov.UpdateInputRegion(hits);
    }

    private bool OnFrameTick()
    {
        if (_manuallyHidden || _hiddenForFullscreen) return true;

        // Wayland only reports the pointer over our own input region; poll Hyprland for the dodge feature
        if (_settings.AvoidCursor && _pressedPet == null && Environment.TickCount64 - _lastCursorPoll > 50)
        {
            _lastCursorPoll = Environment.TickCount64;
            if (NativeMethods.GetCursorPos() is { } pos) _cursor = pos;
        }

        foreach (PetView p in AllPets.ToArray())
        {
            Rectangle before = p.CanvasRect;
            if (p.Step(_cursor))
            {
                DamageAll(before);
                DamageAll(p.CanvasRect);
            }
        }
        UpdateInputRegions();
        return true;
    }

    private bool OnMonitorTick()
    {
        if (_settings.HideOnFullscreen)
        {
            bool fs = NativeMethods.IsForegroundFullscreen();
            if (fs != _hiddenForFullscreen)
            {
                _hiddenForFullscreen = fs;
                UpdateAllVisibility();
            }
        }
        return true;
    }

    // ---------------- Input from overlays ----------------

    private PetView? HitTest(Point p) =>
        AllPets.Reverse().FirstOrDefault(pet => pet.Visible && pet.HitRect.Contains(p));

    public void OnButtonPress(Overlay source, Gdk.EventButton e)
    {
        Point p = source.ToGlobal(e.X, e.Y);
        _cursor = p;
        if (e.Button == 3)
        {
            ShowMenu(e);
            return;
        }
        if (e.Button != 1) return;
        bool isDouble = e.Type == Gdk.EventType.TwoButtonPress;
        PetView? pet = isDouble ? _pressedPet ?? HitTest(p) : HitTest(p);
        if (pet == null) return;
        _pressedPet = pet;
        pet.OnLeftPress(p, isDouble);
    }

    public void OnMotion(Point p)
    {
        _cursor = p;
        _pressedPet?.OnMotion(p);
    }

    public void OnButtonRelease(Point p, uint button)
    {
        _cursor = p;
        if (button != 1 || _pressedPet == null) return;
        _pressedPet.OnLeftRelease(p);
    }

    public void Quit()
    {
        _sprites.Dispose();
        Gtk.Application.Quit();
    }
}
