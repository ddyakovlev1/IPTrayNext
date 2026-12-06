# Proxy-Off Tray Warning Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Show a red exclamation badge on the tray icon whenever proxy mode is off, on both the country flag and the program (globe) icon, then reinstall locally.

**Architecture:** A small GDI+ helper draws the badge into a 32×32 icon bitmap. `FlagCache` and `Theme` expose warning-aware icon factories; `AppController` owns the single rule `!ProxyEnabled` and the tooltip; `AppContext` triggers an immediate tray refresh when proxy or network state changes.

**Tech Stack:** C# WinForms, .NET Framework 4.8, built-in `csc.exe`, GDI+, no NuGet.

**Spec:** `docs/superpowers/specs/2026-12-06-proxy-off-tray-warning-design.md`

## Global Constraints

- C# WinForms, .NET Framework 4.8, built-in `csc.exe`, no NuGet or SDK.
- Only dark Apricot palette; raw colors live only in `src/UI/Tokens.cs`.
- Tray icon base is 32×32 px; Windows scales it to 16/20/24/32.
- `cmd /c test.bat` must end with `0 failed`; install with `cmd /c update.bat`.
- Do not change the panel, proxy window, or connection-routing behavior.
- The only trigger is `ProxyEnabled == false`; IP/location/configuration do not matter.

## Review Focus

- Proxy off before the first IP response: the globe icon must carry the badge.
- Proxy toggled while the panel is closed: the tray must update without waiting for an IP refresh.
- IP unknown or empty: the tooltip must not end with a dangling separator.
- Long IPv6 address with the warning suffix: the tooltip must stay within
  `NotifyIcon.Text`'s 63-character limit.
- Flag file missing or unreadable: fallback globe icon must still carry the badge.
- Repeated proxy toggles: `RefreshTrayIcon` must skip identical icon/tooltip work.

---

### Task 1: Badge renderer and warning-aware icon factories

**Files:**
- Create: `src/UI/TrayBadge.cs`
- Modify: `src/UI/Theme.cs`
- Modify: `src/Net/FlagCache.cs`
- Test: `tests/Tests.cs`

**Interfaces:**
- Produces: `IPTray.UI.TrayBadge.Draw(Graphics g, int size)`
- Produces: `IPTray.UI.Theme.AppIcon(bool warning)`; `Theme.AppIcon()` keeps returning the no-warning icon.
- Produces: `IPTray.Net.FlagCache.LoadIcon(string path, int size, Color? border, bool warning)`; existing overloads keep their behavior.

- [x] **Step 1: Write failing tests**

Add to `tests/Tests.cs`:

```csharp
[Test]
public static void TrayBadge_DrawsRedCircleAndWhiteMark()
{
    using (Bitmap bitmap = new Bitmap(32, 32))
    {
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            TrayBadge.Draw(g, 32);
        }
        Assert.True(CountRed(bitmap) > 10, "red badge pixels");
        Assert.True(CountWhite(bitmap) > 1, "white exclamation pixels");
    }
}

[Test]
public static void Theme_AppIcon_WarningAddsBadge()
{
    using (Bitmap plain = Theme.AppIcon(false).ToBitmap())
    using (Bitmap warned = Theme.AppIcon(true).ToBitmap())
    {
        Assert.Equal(0, CountRed(plain));
        Assert.True(CountRed(warned) > 10, "warning badge on app icon");
    }
}

[Test]
public static void FlagCache_LoadIcon_WarningAddsBadge()
{
    string path = Path.Combine(Path.GetTempPath(), "iptray-flag-badge-test.png");
    using (Bitmap source = new Bitmap(8, 8))
    {
        using (Graphics g = Graphics.FromImage(source))
            g.Clear(Color.FromArgb(30, 60, 190));
        source.Save(path, global::System.Drawing.Imaging.ImageFormat.Png);
    }
    try
    {
        using (Bitmap plain = FlagCache.LoadIcon(path, 32, Tokens.Line, false).ToBitmap())
        using (Bitmap warned = FlagCache.LoadIcon(path, 32, Tokens.Line, true).ToBitmap())
        {
            Assert.Equal(0, CountRed(plain));
            Assert.True(CountRed(warned) > 10, "warning badge on flag");
        }
    }
    finally
    {
        File.Delete(path);
    }
}

private static int CountRed(Bitmap bitmap)
{
    int count = 0;
    for (int x = 0; x < bitmap.Width; x++)
        for (int y = 0; y < bitmap.Height; y++)
        {
            Color c = bitmap.GetPixel(x, y);
            if (c.R >= 200 && c.G >= 60 && c.G <= 140 && c.B >= 60 && c.B <= 140)
                count++;
        }
    return count;
}

private static int CountWhite(Bitmap bitmap)
{
    int count = 0;
    for (int x = 0; x < bitmap.Width; x++)
        for (int y = 0; y < bitmap.Height; y++)
        {
            Color c = bitmap.GetPixel(x, y);
            if (c.R >= 225 && c.G >= 225 && c.B >= 225)
                count++;
        }
    return count;
}
```

- [x] **Step 2: Run the tests to verify failure**

Run: `cmd /c test.bat`
Expected: compile error mentioning `TrayBadge` or the new overloads.

- [x] **Step 3: Implement the badge and factories**

Create `src/UI/TrayBadge.cs`:

```csharp
public static class TrayBadge
{
    public static void Draw(Graphics g, int size)
    {
        // circle at bottom-right, 14 px at the 32 px base;
        // Danger fill, Bg ring, OnAccent bar + dot
    }
}
```

Geometry to use: diameter `d = Math.Max(7, (int)Math.Round(size * 14f / 32f))`, origin `size - d - 1`. Ring width `1f`. White bar from `y + d*0.27f` to `y + d*0.56f`, centered at `x + d/2f`, width `Math.Max(1.5f, d*0.16f)`, round caps. White dot diameter `Math.Max(1.5f, d*0.15f)` centered at `y + d*0.73f`.

In `Theme.cs`, add a second cached icon and:

```csharp
public static Icon AppIcon(bool warning)
```

Build the existing 32×32 tile and globe, call `TrayBadge.Draw(g, 32)` when `warning`, cache per variant. Keep `AppIcon()` calling `AppIcon(false)`.

In `FlagCache.cs`, add:

```csharp
public static Icon LoadIcon(string path, int size, Color? border, bool warning)
```

Draw the scaled flag and border as today, then call `TrayBadge.Draw(g, size)` when `warning`. Keep the existing 2- and 3-argument overloads delegating with `false`.

- [x] **Step 4: Run the tests to verify they pass**

Run: `cmd /c test.bat`
Expected: all tests pass, including the three new ones.

- [x] **Step 5: Commit**

```bash
git add src/UI/TrayBadge.cs src/UI/Theme.cs src/Net/FlagCache.cs tests/Tests.cs docs/superpowers/specs/2026-12-06-proxy-off-tray-warning-design.md docs/superpowers/plans/2026-12-06-proxy-off-tray-warning.md
git commit -m "feat: draw proxy-off badge on tray icons"
```

---

### Task 2: Tray refresh policy and app wiring

**Files:**
- Modify: `src/AppController.cs`
- Modify: `src/AppContext.cs`
- Test: `tests/Tests.cs`

**Interfaces:**
- Produces: `public void AppController.RefreshTrayIcon()`
- Produces in tests: `FakeTray.LastTooltip`, `FakeTray.IconSets`

- [x] **Step 1: Write failing tests**

Add to `tests/Tests.cs`:

```csharp
[Test]
public static void AppController_TrayWarning_FollowsProxyState()
{
    FakeTray tray = new FakeTray();
    AppController c = new AppController(
        new FakeIpClient(new IpInfo { Ip = "1.2.3.4", Country = "США", CountryCode = "US" }),
        new FakePing(24), new FakePanel(), tray, delegate { return null; });
    c.RefreshTrayIcon();
    Assert.True(tray.LastTooltip.Contains("прокси выключен"));
    c.RefreshAll();
    c.WaitForIdle(2000);
    WaitUntil(delegate { return tray.LastTooltip.Contains("1.2.3.4"); }, 2000);
    Assert.True(tray.LastTooltip.Contains("прокси выключен"));
    int icons = tray.IconSets;
    c.State.ProxyEnabled = true;
    c.RefreshTrayIcon();
    Assert.True(!tray.LastTooltip.Contains("прокси выключен"));
    Assert.True(tray.IconSets > icons);
    int settled = tray.IconSets;
    c.RefreshTrayIcon();
    Assert.Equal(settled, tray.IconSets);
    c.Dispose();
}

[Test]
public static void AppController_TrayWarning_NoIp()
{
    FakeTray tray = new FakeTray();
    AppController c = new AppController(
        new FakeIpClient(new GeoException("нет сети")),
        new FakePing(null), new FakePanel(), tray, delegate { return null; });
    c.RefreshAll();
    c.WaitForIdle(2000);
    WaitUntil(delegate { return tray.LastTooltip.Length > 0; }, 2000);
    Assert.Equal("IP Tray Next · прокси выключен", tray.LastTooltip);
    c.Dispose();
}

[Test]
public static void AppController_TrayWarning_EmptyIpHasNoDanglingSeparator()
{
    FakeTray tray = new FakeTray();
    AppController c = new AppController(
        new FakeIpClient(new IpInfo()),
        new FakePing(null), new FakePanel(), tray, delegate { return null; });
    c.RefreshAll();
    c.WaitForIdle(2000);
    WaitUntil(delegate { return tray.LastTooltip.Length > 0; }, 2000);
    Assert.Equal("IP Tray Next · прокси выключен", tray.LastTooltip);
    c.Dispose();
}

[Test]
public static void AppController_TrayWarning_LongIpFitsTooltip()
{
    FakeTray tray = new FakeTray();
    AppController c = new AppController(
        new FakeIpClient(new IpInfo { Ip = "2001:0db8:85a3:0000:0000:8a2e:0370:7334" }),
        new FakePing(24), new FakePanel(), tray, delegate { return null; });
    c.RefreshAll();
    c.WaitForIdle(2000);
    WaitUntil(delegate { return tray.LastTooltip.Contains("прокси выключен"); }, 2000);
    Assert.True(tray.LastTooltip.Length <= 63, "tooltip length " + tray.LastTooltip.Length);
    c.Dispose();
}

[Test]
public static void AppController_TrayWarning_MissingFlagUsesBadgedAppIcon()
{
    FakeTray tray = new FakeTray();
    AppController c = new AppController(
        new FakeIpClient(new IpInfo { Ip = "1.2.3.4" }),
        new FakePing(24), new FakePanel(), tray, delegate { return null; });
    c.RefreshAll();
    c.WaitForIdle(2000);
    WaitUntil(delegate { return tray.LastIcon != null; }, 2000);
    using (Bitmap icon = tray.LastIcon.ToBitmap())
        Assert.True(CountRed(icon) > 10, "fallback icon carries badge");
    c.Dispose();
}

private static void WaitUntil(Func<bool> condition, int timeoutMs)
{
    DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
    while (!condition() && DateTime.UtcNow < end)
        Thread.Sleep(10);
    Assert.True(condition(), "condition timed out");
}
```

Update `FakeTray`:

```csharp
internal sealed class FakeTray : ITraySink
{
    public int IconSets;
    public Icon LastIcon;
    public string LastTooltip = "";
    public void SetIcon(Icon icon) { IconSets++; LastIcon = icon; }
    public void SetTooltip(string text) { LastTooltip = text; }
}
```

- [x] **Step 2: Run the tests to verify failure**

Run: `cmd /c test.bat`
Expected: FAIL — warning text missing or `RefreshTrayIcon` undefined.

- [x] **Step 3: Implement `RefreshTrayIcon` and wire state changes**

In `AppController.cs`:

```csharp
public void RefreshTrayIcon()
```

Under `_gate`, read `ProxyEnabled`, `Ip`, `FlagPath`, `IpError`. Compute `warning = !ProxyEnabled`. Build a key from `warning`, flag path, IP string, and whether a location exists; return if the key equals `_trayKey`. Set `_trayKey`.

Choose the icon: if a location exists (`Ip != null` and `IpError` empty), `FlagCache.LoadIcon(FlagPath, 32, Tokens.Line, warning)` with `Theme.AppIcon(warning)` fallback; otherwise `Theme.AppIcon(warning)`. Set the icon and tooltip outside the lock:

```
IP Tray Next[ · <IP>][ · прокси выключен]
```

Replace the `UpdateTray(info, flag, error)` call in `FetchIp` with `RefreshTrayIcon()`, and delete the old `UpdateTray` method.

In `AppContext.cs`, call `_controller.RefreshTrayIcon()`:

- after the startup state block, before `_controller.Start()`;
- in the `NetworkChanged` handler after `_panel.Render(...)`;
- at the end of `ToggleKillSwitch` after `_panel.Update(...)`;
- at the end of `OnProxySave` after `_panel.Update(...)`, before `_controller.RefreshAll()`.

- [x] **Step 4: Run the tests to verify they pass**

Run: `cmd /c test.bat`
Expected: all tests pass, including both new controller tests.

- [x] **Step 5: Commit**

```bash
git add src/AppController.cs src/AppContext.cs tests/Tests.cs
git commit -m "feat: refresh tray warning with proxy state"
```

---

### Task 3: Reinstall and verify locally

**Files:**
- No source changes.

- [x] **Step 1: Build, test, replace the installed exe, and restart**

Run: `cmd /c update.bat`
Expected: `update.log` ends with `DONE`, all tests pass, and `%LOCALAPPDATA%\Programs\IPTrayNext\IPTrayNext.exe` is replaced.

Note: `update.bat` reached the copy step but the installed app was running elevated
through the `IPTrayNext` scheduled task, so Windows denied replacing the file.
The task was ended, the built exe copied manually, and the app restarted with
`schtasks /run /tn IPTrayNext`; the hashes are identical.

- [x] **Step 2: Verify the installed binary matches the build**

Run:

```powershell
(Get-FileHash .\IPTrayNext.exe).Hash
(Get-FileHash "$env:LOCALAPPDATA\Programs\IPTrayNext\IPTrayNext.exe").Hash
Get-Process IPTrayNext | Select-Object Id, ProcessName
```

Expected: two identical SHA-256 values and one running `IPTrayNext` process.

- [x] **Step 3: Render a visual preview of both icon variants**

Load the built assembly, export `Theme.AppIcon(false)` and `Theme.AppIcon(true)` at 32×32 and enlarged 4×, plus the current flag icon with and without badge if a cached flag exists. Inspect the PNG: red circle in the right-bottom corner, white exclamation visible, flag/globe still recognizable at 16×16.

- [x] **Step 4: Report the result**

Tell the user the exact install path, that proxy is currently on/off, and how to see the badge: turn the proxy switch off. Do not change the user's proxy setting during verification.
