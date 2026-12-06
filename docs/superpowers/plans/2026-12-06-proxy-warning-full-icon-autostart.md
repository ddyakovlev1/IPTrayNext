# Full Warning Icon and Reliable Autostart Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the corner badge with a full red exclamation icon when proxy is off, and make the installed app autostart elevated from the correct path.

**Architecture:** `Theme.WarningIcon()` caches a 32×32 red circle with a white mark; `AppController` chooses it whenever `ProxyEnabled` is false. `Autostart` registers a logon-trigger XML task with no StartBoundary and only refreshes it when running from the installed path.

**Tech Stack:** C# WinForms, .NET Framework 4.8, built-in `csc.exe`, `schtasks /Create /XML`.

**Spec:** `docs/superpowers/specs/2026-12-06-proxy-warning-full-icon-autostart-design.md`

## Global Constraints

- Keep the existing proxy-off trigger: `ProxyEnabled == false`.
- Do not change the panel, proxy window, or tooltip limits.
- Task must run the installed `%LOCALAPPDATA%\Programs\IPTrayNext\IPTrayNext.exe`
  with `--autostart`, `HighestAvailable`, and no `StartBoundary`.
- `cmd /c test.bat` must end with `0 failed`; install with the built exe copied
  to the installed folder.
- One UAC prompt is allowed to stop the old elevated process and start the
  installed app.

## Review Focus

- Warning icon at 16×16: red circle and white mark must remain legible.
- Flag present but proxy off: warning icon must fully replace the flag.
- Proxy on: normal flag/globe, never the warning icon.
- Task XML with an `&` in the path: must be escaped.
- `RefreshPath` from the repo admin build: must not overwrite the installed task.

---

### Task 1: Full warning icon

**Files:**
- Create: `src/UI/TrayWarningIcon.cs`
- Delete: `src/UI/TrayBadge.cs`
- Modify: `src/UI/Theme.cs`
- Modify: `src/Net/FlagCache.cs`
- Modify: `src/AppController.cs`
- Test: `tests/Tests.cs`

**Interfaces:**
- Produces: `IPTray.UI.TrayWarningIcon.Draw(Graphics g, int size)`
- Produces: `IPTray.UI.Theme.WarningIcon()`
- Removes: `Theme.AppIcon(bool)`, `FlagCache.LoadIcon(..., bool)`.

- [x] **Step 1: Write failing tests**

Replace the three badge tests with:

```csharp
[Test]
public static void TrayWarningIcon_DrawsFullRedField()
{
    using (Bitmap bitmap = new Bitmap(32, 32))
    {
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            TrayWarningIcon.Draw(g, 32);
        }
        Assert.True(CountRed(bitmap) > 500, "full red field");
        Assert.True(CountWhite(bitmap) > 5, "white exclamation");
    }
}

[Test]
public static void Theme_WarningIcon_IsFullRed()
{
    using (Bitmap icon = Theme.WarningIcon().ToBitmap())
    {
        Assert.True(CountRed(icon) > 500, "warning icon red field");
        Assert.True(CountWhite(icon) > 5, "warning icon exclamation");
    }
}
```

Update `AppController_TrayWarning_FollowsProxyState` to assert
`ReferenceEquals(tray.LastIcon, Theme.WarningIcon())` while warning, and
`!ReferenceEquals(...)` after `ProxyEnabled = true`. Update
`AppController_TrayWarning_MissingFlagUsesBadgedAppIcon` to require
`CountRed(icon) > 500`.

- [x] **Step 2: Run tests to verify failure**

Run: `cmd /c test.bat`
Expected: compile error for `TrayWarningIcon` and removed overloads.

- [x] **Step 3: Implement**

`TrayWarningIcon.Draw`: fill a circle from `(1,1)` to `(size-2,size-2)` with
`Tokens.Danger`, draw a `Tokens.Bg` inset ring, then a centered white bar from
`size*0.30` to `size*0.57` and a white dot at `size*0.73`; bar width
`Math.Max(1.5f, size*0.10f)`, dot diameter `Math.Max(1.5f, size*0.09f)`.

`Theme.WarningIcon()` caches a 32×32 icon using `TrayWarningIcon.Draw`.
`Theme.AppIcon()` returns only the globe tile. `FlagCache` keeps only the
2- and 3-argument overloads without a badge.

`AppController.RefreshTrayIcon` chooses:

```csharp
Icon icon = warning
    ? Theme.WarningIcon()
    : (hasLocation
        ? (FlagCache.LoadIcon(flagPath, 32, Tokens.Line) ?? Theme.AppIcon())
        : Theme.AppIcon());
```

Delete `TrayBadge.cs`.

- [x] **Step 4: Run tests to verify pass**

Run: `cmd /c test.bat`
Expected: all tests pass; warning icon has >500 red pixels.

- [x] **Step 5: Commit**

```bash
git add src/UI/TrayWarningIcon.cs src/UI/Theme.cs src/Net/FlagCache.cs src/AppController.cs tests/Tests.cs
git rm src/UI/TrayBadge.cs
git commit -m "feat: use full warning icon when proxy is off"
```

---

### Task 2: Reliable elevated autostart

**Files:**
- Modify: `src/System/Autostart.cs`
- Test: `tests/Tests.cs`

**Interfaces:**
- Produces: `Autostart.BuildTaskXml(string taskName, string exePath, string userId)`
- Produces: `Autostart.IsInstalledPath(string exePath)`
- Removes: `Autostart.BuildCreateArgs`.

- [x] **Step 1: Write failing tests**

```csharp
[Test]
public static void Autostart_TaskXml_LogonWithoutStartBoundary()
{
    string xml = Autostart.BuildTaskXml("IPTrayNext", @"C:\Apps\IPTrayNext.exe", @"PC\Danil");
    Assert.True(xml.Contains("<LogonTrigger>"));
    Assert.True(!xml.Contains("StartBoundary"));
    Assert.True(xml.Contains("<RunLevel>HighestAvailable</RunLevel>"));
    Assert.True(xml.Contains("<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>"));
    Assert.True(xml.Contains("<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>"));
    Assert.True(xml.Contains(@"C:\Apps\IPTrayNext.exe"));
    Assert.True(xml.Contains("--autostart"));
}

[Test]
public static void Autostart_TaskXml_EscapesPath()
{
    string xml = Autostart.BuildTaskXml("IPTrayNext", @"C:\A&B\IPTrayNext.exe", "user");
    Assert.True(xml.Contains("A&amp;B"));
    Assert.True(!xml.Contains("A&B"));
}

[Test]
public static void Autostart_RefreshPath_SkipsNonInstalledBuild()
{
    string installed = Autostart.InstalledExePath;
    Assert.True(Autostart.IsInstalledPath(installed));
    Assert.True(!Autostart.IsInstalledPath(@"C:\Users\Danil\Documents\OpenCode\IPTray\IPTrayNext-admin.exe"));
}
```

- [x] **Step 2: Run tests to verify failure**

Run: `cmd /c test.bat`
Expected: compile error for `BuildTaskXml` / `InstalledExePath`.

- [x] **Step 3: Implement**

In `Autostart`:

- `InstalledExePath` = `%LOCALAPPDATA%\Programs\IPTrayNext\IPTrayNext.exe`.
- `IsInstalledPath` compares full paths case-insensitively.
- `BuildTaskXml` returns the XML with `SecurityElement.Escape` on task name,
  exe path, and user; no `StartBoundary`; `LogonType=InteractiveToken`;
  `RunLevel=HighestAvailable`; battery flags false; `StartWhenAvailable=true`;
  `ExecutionTimeLimit=PT0S`; `MultipleInstancesPolicy=IgnoreNew`;
  action `exePath` with `--autostart`.
- `Enable` writes the XML to a temp file as UTF-16 and runs
  `schtasks.exe /Create /TN "<name>" /XML "<file>" /F`; deletes the temp file.
- `RefreshPath` returns immediately unless `IsInstalledPath(_exePath)`; then
  `if (IsEnabled()) Enable();`.
- Keep `IsEnabled` and `Disable` as they are.

- [x] **Step 4: Run tests to verify pass**

Run: `cmd /c test.bat`
Expected: all tests pass.

- [x] **Step 5: Commit**

```bash
git add src/System/Autostart.cs tests/Tests.cs
git commit -m "fix: register reliable elevated autostart task"
```

---

### Task 3: Build, install, and restart elevated

**Files:** no source changes.

- [ ] **Step 1: Run tests and build**

Run: `cmd /c test.bat` and `cmd /c build.bat`.
Expected: 0 failed; `IPTrayNext.exe` rebuilt.

- [ ] **Step 2: Copy the new exe to the installed folder**

Copy `.\IPTrayNext.exe` to `%LOCALAPPDATA%\Programs\IPTrayNext\IPTrayNext.exe`;
verify SHA-256 equality.

- [ ] **Step 3: Stop the old elevated repo build and start the installed app**

Run an elevated PowerShell (one UAC prompt):

```powershell
Stop-Process -Id 3012 -Force
Start-Process "$env:LOCALAPPDATA\Programs\IPTrayNext\IPTrayNext.exe"
```

Expected: `IPTrayNext-admin` process gone; `IPTrayNext` process running.

- [ ] **Step 4: Verify the task**

Run:

```powershell
Export-ScheduledTask -TaskName IPTrayNext
Get-Process IPTrayNext
```

Expected: action points to the installed exe, `HighestAvailable`, no
`StartBoundary`, `ExecutionTimeLimit` `PT0S`, battery flags false; process
running.

- [ ] **Step 5: Render preview and report**

Render `Theme.WarningIcon()` at 32×32 and 4×, plus the normal flag; inspect the
PNG. Report the install path, task state, and how to see the full red icon.
