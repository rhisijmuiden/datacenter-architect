using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace DatacenterArchitect.Core;

/// <summary>
/// Applies the display part of <see cref="AppSettings"/>: window mode, resolution, monitor,
/// V-Sync, frame cap and interface size. Works the same on 4:3, 16:9, 16:10, ultrawide and 4K screens.
/// </summary>
public static class DisplaySettings
{
    /// <summary>Common resolutions per aspect ratio; only the ones that fit the monitor are offered.</summary>
    static readonly Vector2I[] Common =
    {
        new(1024, 768), new(1280, 960), new(1400, 1050), new(1600, 1200), new(2048, 1536),       // 4:3
        new(1280, 1024),                                                                          // 5:4
        new(1280, 720), new(1366, 768), new(1600, 900), new(1920, 1080), new(2560, 1440), new(3200, 1800), new(3840, 2160), // 16:9
        new(1280, 800), new(1440, 900), new(1680, 1050), new(1920, 1200), new(2560, 1600), new(3840, 2400),                 // 16:10
        new(2560, 1080), new(3440, 1440), new(3840, 1600), new(5120, 2160),                       // 21:9 ultrawide
        new(3840, 1080), new(5120, 1440),                                                         // 32:9 super ultrawide
    };

    /// <summary>Short aspect name such as 16:9, 21:9 or 4:3.</summary>
    public static string AspectName(Vector2I r)
    {
        if (r.X <= 0 || r.Y <= 0) return "";
        var a = (double)r.X / r.Y;
        (double ratio, string name)[] known = { (4 / 3.0, "4:3"), (5 / 4.0, "5:4"), (16 / 10.0, "16:10"), (16 / 9.0, "16:9"), (2.37, "21:9"), (32 / 9.0, "32:9") };
        var best = known.OrderBy(k => Math.Abs(k.ratio - a)).First();
        if (Math.Abs(best.ratio - a) < 0.06) return best.name;
        int Gcd(int x, int y) => y == 0 ? x : Gcd(y, x % y);
        var g = Gcd(r.X, r.Y);
        return $"{r.X / g}:{r.Y / g}";
    }

    /// <summary>Resolutions that fit on a monitor of the given size, largest first; the monitor's own size is always included.</summary>
    public static List<Vector2I> ResolutionsFor(Vector2I screen)
    {
        var list = Common.Where(r => r.X <= screen.X && r.Y <= screen.Y).ToList();
        if (screen.X > 0 && screen.Y > 0 && !list.Contains(screen)) list.Add(screen);
        return list.Distinct().OrderByDescending(r => r.X * r.Y).ThenByDescending(r => r.X).ToList();
    }

    /// <summary>
    /// In fullscreen the monitor keeps its own resolution (no flicker, sharp text) and the 3D world is
    /// rendered at the chosen resolution instead; this is the matching 3D render scale.
    /// </summary>
    public static float RenderScaleFor(Vector2I chosen, Vector2I screen)
    {
        if (chosen.X <= 0 || chosen.Y <= 0 || screen.X <= 0 || screen.Y <= 0) return 1f;
        return Mathf.Clamp(Math.Min((float)chosen.X / screen.X, (float)chosen.Y / screen.Y), 0.25f, 1f);
    }

    public static bool Headless => DisplayServer.GetName() == "headless";

    public static int CurrentScreen(AppSettings s) =>
        s.Monitor >= 0 && s.Monitor < DisplayServer.GetScreenCount() ? s.Monitor : DisplayServer.WindowGetCurrentScreen();

    public static Vector2I ScreenSize(int screen) => DisplayServer.ScreenGetSize(screen);

    public static void Apply(AppSettings s, Window root)
    {
        Engine.MaxFps = s.MaxFps;
        root.ContentScaleFactor = Mathf.Clamp(s.UiScale, 0.75f, 1.5f);
        if (Headless) return;
        DisplayServer.WindowSetVsyncMode(s.VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);

        var screen = CurrentScreen(s);
        var screenSize = ScreenSize(screen);
        if (DisplayServer.WindowGetCurrentScreen() != screen)
        {
            // leave fullscreen first, otherwise the window cannot move to another monitor
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetCurrentScreen(screen);
        }

        var vp = root;
        switch (s.WindowMode)
        {
            case WindowModeSetting.Windowed:
            {
                if (DisplayServer.WindowGetMode() != DisplayServer.WindowMode.Windowed)
                    DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
                DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, false);
                var usable = DisplayServer.ScreenGetUsableRect(screen);
                var size = s.Resolution.X > 0 ? s.Resolution : new Vector2I(usable.Size.X * 3 / 4, usable.Size.Y * 3 / 4);
                size = new Vector2I(Math.Min(size.X, usable.Size.X), Math.Min(size.Y, usable.Size.Y));
                DisplayServer.WindowSetSize(size);
                DisplayServer.WindowSetPosition(usable.Position + (usable.Size - size) / 2);
                break;
            }
            case WindowModeSetting.Borderless:
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
                break;
            case WindowModeSetting.Fullscreen:
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.ExclusiveFullscreen);
                break;
        }
        ApplyRendering(s, vp);
    }

    /// <summary>3D render size from the window mode and chosen resolution (fullscreen keeps the monitor's own size).</summary>
    public static float BaseScale(AppSettings s)
    {
        if (Headless || s.WindowMode == WindowModeSetting.Windowed) return 1f;
        return RenderScaleFor(s.Resolution, ScreenSize(CurrentScreen(s)));
    }

    /// <summary>FSR 2 render share per upscale setting: native, quality, balanced, performance.</summary>
    public static readonly float[] UpscaleShare = { 1f, 0.77f, 0.67f, 0.5f };

    /// <summary>How the 3D world is drawn and smoothed: render scale, upscaler, MSAA, FXAA/TAA/FSR 2 and sharpening.</summary>
    public struct Render
    {
        public float Scale;
        public Viewport.Scaling3DModeEnum Mode;
        public Viewport.Msaa Msaa;
        public bool Fxaa, Taa;
        public float FsrSharpness;
    }

    /// <summary>Pure decision from the settings, so it can be tested without a window.</summary>
    public static Render RenderFor(AppSettings s, float baseScale)
    {
        var r = new Render { Scale = Mathf.Clamp(baseScale * UpscaleShare[Math.Clamp(s.Upscale, 0, 3)], 0.25f, 1f) };
        var fsr2 = s.Smoothing == 3 || s.Upscale > 0;
        // FSR 2 is temporal: it smooths edges, cables and fences by itself (also at full size), so MSAA and TAA stay off
        r.Mode = fsr2 ? Viewport.Scaling3DModeEnum.Fsr2 : r.Scale < 0.99f ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear;
        if (fsr2) r.Scale = Math.Min(r.Scale, 1f);
        r.Msaa = fsr2 ? Viewport.Msaa.Disabled : s.Msaa switch { 2 => Viewport.Msaa.Msaa2X, 4 => Viewport.Msaa.Msaa4X, 8 => Viewport.Msaa.Msaa8X, _ => Viewport.Msaa.Disabled };
        r.Fxaa = !fsr2 && s.Smoothing == 1;
        r.Taa = !fsr2 && s.Smoothing == 2;
        // Godot: 0 = sharpest, every whole step halves it
        r.FsrSharpness = (1f - Math.Clamp(s.Sharpness, 0, 100) / 100f) * 2f;
        return r;
    }

    public static void ApplyRendering(AppSettings s, Viewport vp)
    {
        if (vp == null) return;
        var r = RenderFor(s, BaseScale(s));
        vp.Scaling3DMode = r.Mode;
        vp.Scaling3DScale = r.Scale;
        vp.Msaa3D = r.Msaa;
        vp.ScreenSpaceAA = r.Fxaa ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
        vp.UseTaa = r.Taa;
        vp.FsrSharpness = r.FsrSharpness;
        // smooth gradients in the sky, fog and dark halls (no colour banding)
        vp.UseDebanding = s.Detail >= 1;
    }

    /// <summary>Switch between windowed and borderless fullscreen (Alt+Enter / F11).</summary>
    public static void ToggleFullscreen(AppSettings s, Window root)
    {
        s.WindowMode = s.WindowMode == WindowModeSetting.Windowed ? WindowModeSetting.Borderless : WindowModeSetting.Windowed;
        s.Save();
        Apply(s, root);
    }
}
