# IP Tray Next — follow-up fixes implementation plan

Статус: выполнено.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fix the six review remarks without changing Apricot elements that already match the design.

**Architecture:** Small, isolated wins: controller refresh policy, panel layout/refresh wiring, button painting, window chrome attributes, proxy save flow. Tests cover the controller and panel wiring; visual checks cover the rounded corners and alignment.

**Tech Stack:** C# WinForms, .NET Framework 4.8, built-in `csc.exe`, custom test runner (`tests/IPTrayNext.Tests.exe`), PowerShell screenshots.

**Spec:** `docs/superpowers/specs/2026-12-04-ip-tray-followup-design.md`

## Global Constraints

- Windows 10/11 x64, .NET Framework 4.8, no NuGet or .NET SDK.
- Build with `cmd /c build.bat`; test with `cmd /c test.bat`; install with `cmd /c update.bat`.
- Do not change tokens, fonts, spacing, or components that already match Apricot.
- Only `Tokens.cs` may contain raw color values.
- All UI text stays Russian.
- After installation, SHA-256 of built and installed `IPTrayNext.exe` must match.

## Review Focus

- Opening the panel repeatedly must never start a network request.
- Pressing “Обновить” once must start exactly one IP and one ping fetch, not two.
- A proxy save that changes the exit path must refresh IP/flag/ping once.
- Rounded windows must not show the DWM gray halo on Windows 11.
- A failed proxy save must not close the window.

---

### Task 1: Refresh lifecycle in the controller

**Files:**
- Modify: `src/AppController.cs:52-128`, `src/AppController.cs:254-272`, `src/AppController.cs:279-302`
- Test: `tests/Tests.cs` (AppController tests near line 183)

**Interfaces:**
- Consumes: `IIpClient.Fetch(string)`, `IPingService.Measure()`.
- Produces: `AppController.Start()` starts exactly one `RefreshAll()`; `AppController.OnNetworkChanged()` no longer fetches; `RefreshAll()` remains the UI entry point.

- [ ] **Step 1: Write the failing tests**

Add to `Tests.cs`:

```csharp
[Test]
public static void AppController_Start_RefreshesOnce()
{
    FakeIpClient ip = new FakeIpClient(new IpInfo { Ip = "1.2.3.4" });
    FakePing ping = new FakePing(24);
    AppController c = new AppController(ip, ping, new FakePanel(), new FakeTray(), delegate { return null; });
    c.Start();
    c.WaitForIdle(2000);
    Assert.Equal(1, ip.Calls);
    Assert.Equal(1, ping.Calls);
    c.Dispose();
}

[Test]
public static void AppController_NetworkChanged_DoesNotFetch()
{
    FakeIpClient ip = new FakeIpClient(new IpInfo { Ip = "1.2.3.4" });
    FakePing ping = new FakePing(24);
    AppController c = new AppController(ip, ping, new FakePanel(), new FakeTray(), delegate { return null; });
    int changed = 0;
    c.NetworkChanged += delegate { changed++; };
    c.OnNetworkChanged();
    c.WaitForIdle(200);
    Assert.Equal(0, ip.Calls);
    Assert.Equal(0, ping.Calls);
    Assert.Equal(1, changed);
    c.Dispose();
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cmd /c test.bat`
Expected: `AppController_Start_RefreshesOnce` fails (0 calls), `AppController_NetworkChanged_DoesNotFetch` fails (2 calls).

- [ ] **Step 3: Implement the controller changes**

In `AppController`:

- Remove `_ipTimer`, `_retryTimer`, `_retryDelay` and their disposal.
- `Start()` keeps `NetworkWatcher` and ends with `RefreshAll();`.
- `OnNetworkChanged()` only raises the `NetworkChanged` event.
- `FetchIp()` no longer calls `ResetRetry()`/`ScheduleRetry()`.
- Delete `ResetRetry`, `ScheduleRetry`, `OnRetry`.
- Keep `RefreshIpOnly` and `RefreshPing` as controller primitives; no UI path uses them after Task 2.

- [ ] **Step 4: Run tests to verify they pass**

Run: `cmd /c test.bat`
Expected: all tests pass, including the two new ones.

- [ ] **Step 5: Commit**

```bash
git add src/AppController.cs tests/Tests.cs
git commit -m "fix: refresh IP only on startup, button and proxy change"
```

---

### Task 2: Panel refresh wiring

**Files:**
- Modify: `src/UI/PanelForm.cs:143-148`, `src/UI/PanelForm.cs:258-263`, `src/UI/PanelForm.cs:441-444`
- Modify: `src/AppContext.cs:70-71`, `src/AppContext.cs:172-180`, `src/AppContext.cs:201-203`, `src/AppContext.cs:224-229`, `src/AppContext.cs:394-396`
- Test: `tests/Tests.cs`

**Interfaces:**
- Consumes: `PanelForm.RefreshAll` event; `AppController.RefreshAll()`.
- Produces: `PanelForm.RefreshPing` event removed; `RefreshAll` fires once per “Обновить” click; `AppContext` no longer refreshes on panel open; proxy save calls `RefreshAll()`.

- [ ] **Step 1: Write the failing tests**

Add to `Tests.cs`:

```csharp
[Test]
public static void PanelForm_RefreshButton_RaisesRefreshAllOnce()
{
    using (PanelForm form = new PanelForm())
    {
        int count = 0;
        form.RefreshAll += delegate { count++; };
        ApricotButton button = (ApricotButton)typeof(PanelForm)
            .GetField("_refresh", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .GetValue(form);
        typeof(ApricotButton)
            .GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .Invoke(button, new object[] { EventArgs.Empty });
        Assert.Equal(1, count);
    }
}

[Test]
public static void PanelForm_ShowDoesNotRaiseRefreshAll()
{
    using (PanelForm form = new PanelForm())
    {
        int count = 0;
        form.RefreshAll += delegate { count++; };
        form.ShowPanel();
        form.HidePanel();
        Assert.Equal(0, count);
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cmd /c test.bat`
Expected: `PanelForm_RefreshButton_RaisesRefreshAllOnce` fails (0 events), `PanelForm_ShowDoesNotRaiseRefreshAll` passes before the AppContext change (it only tests the form).

- [ ] **Step 3: Implement panel and context changes**

`PanelForm`:

- Remove the `RefreshPing` event.
- `_refresh.Click` calls `RefreshAll`.
- `_refresh.Enabled = !state.IpLoading && !state.PingLoading;`
- `_refresh.Spinning = state.IpLoading || state.PingLoading;`
- `_refresh.Text = (state.IpLoading || state.PingLoading) ? "Обновляю…" : "Обновить";`

`AppContext`:

- Remove `_panel.RefreshPing` subscription.
- Remove `_controller.RefreshAll()` from `OnTrayClick`, `MenuAction.Show`, and the `showPanel` constructor branch.
- In `OnProxySave`, replace `_controller.RefreshIpOnly()` with `_controller.RefreshAll()`.
- Keep `_panel.RefreshAll` subscription.

- [ ] **Step 4: Run tests to verify they pass**

Run: `cmd /c test.bat`
Expected: all tests pass.

- [ ] **Step 5: Commit**

```bash
git add src/UI/PanelForm.cs src/AppContext.cs tests/Tests.cs
git commit -m "fix: refresh IP only from the panel button and proxy save"
```

---

### Task 3: Button text centering and “Настроить” alignment

**Files:**
- Modify: `src/UI/Controls/ApricotButton.cs:181-231`
- Modify: `src/UI/PanelForm.cs:220-227`

**Interfaces:**
- Consumes: `TextRenderer.MeasureText`, `TextFormatFlags`.
- Produces: no public API change; `ApricotButton` paints centered text without the manual `textSize.Width + 2` rectangle.

- [ ] **Step 1: Rewrite the text block in `OnPaint`**

Rules:

- No icon: draw into `new Rectangle(0, 0, Width, Height)` with `HorizontalCenter` + `VerticalCenter` + `NoPadding` + `SingleLine` + `NoPrefix`.
- Icon: measure text with `NoPadding`; compute `total = iconW + gap + textSize.Width`; center the block; draw the icon at `start`; draw text into a rectangle starting at `start + iconW + gap` with `Left`.
- `MiddleLeft`/`MiddleRight` keep the existing `pad` behavior.
- Remove the old `textRect = new Rectangle((int)start, (int)r.Y, textSize.Width + 2, (int)r.Height)`.

- [ ] **Step 2: Move the plain link**

In `PanelForm`, change `_proxyLink.SetBounds(S(16), S(98), S(160), S(20));` to `S(8)` for X. Keep width 160 and height 20.

- [ ] **Step 3: Verify visually**

Run: `cmd /c build.bat`, then capture `--panel-demo` and the proxy window.
Expected: “Настроить” starts on the same left edge as “127.0.0.1:18080 · работает”; “Закрыть” and “Сохранить” are visually centered.

- [ ] **Step 4: Commit**

```bash
git add src/UI/Controls/ApricotButton.cs src/UI/PanelForm.cs
git commit -m "fix: center button labels and align the plain proxy link"
```

---

### Task 4: Window corners without the DWM halo

**Files:**
- Modify: `src/UI/PanelForm.cs:538-549`
- Modify: `src/UI/ProxyForm.cs:635-652`
- Modify: `src/UI/TrayMenuForm.cs:65-76`
- Modify: `src/UI/ConfirmDialog.cs:102-110` (add `OnHandleCreated`)

**Interfaces:**
- Consumes: `DwmSetWindowAttribute`.
- Produces: each custom window keeps its `Region` and `CS_DROPSHADOW`, but asks DWM for `DWMWCP_DONOTROUND` and `DWMWA_COLOR_NONE`.

- [ ] **Step 1: Change DWM attributes in all four forms**

Use `round = 1` instead of `2` and add:

```csharp
int noBorder = unchecked((int)0xFFFFFFFE);
DwmSetWindowAttribute(Handle, 34, ref noBorder, 4);
```

For `ConfirmDialog`, add the `dwmapi.dll` import and an `OnHandleCreated` override with both calls in a `try/catch`.

- [ ] **Step 2: Build and capture all four windows**

Run: `cmd /c build.bat`, then capture panel, proxy, dialog and menu.
Expected: clean 20 px rounded edges; no gray halo or rectangular shadow band.

- [ ] **Step 3: Commit**

```bash
git add src/UI/PanelForm.cs src/UI/ProxyForm.cs src/UI/TrayMenuForm.cs src/UI/ConfirmDialog.cs
git commit -m "fix: stop DWM from double-rounding custom windows"
```

---

### Task 5: Double-size flag layout

**Files:**
- Modify: `src/UI/PanelForm.cs:15-73` (`FlagBox.OnPaint`), `src/UI/PanelForm.cs:169-189`
- Modify: `src/UI/PanelForm.cs:183-184`

**Interfaces:**
- Consumes: `FlagBox.SetImage(Image)`.
- Produces: flag bounds `S(248), S(16), S(96), S(68)`; text widths 220; ping at `S(16), S(88), S(220), S(18)`.

- [ ] **Step 1: Update geometry**

- `_caption`, `_ip`, `_location`: width `S(220)`.
- `_ping`: `SetBounds(S(16), S(88), S(220), S(18));`
- `_flag`: `SetBounds(S(248), S(16), S(96), S(68));`

- [ ] **Step 2: Improve scaled flag drawing**

In `FlagBox.OnPaint`, set `g.InterpolationMode = InterpolationMode.HighQualityBicubic;` and `g.PixelOffsetMode = PixelOffsetMode.HighQuality;` before `DrawImage`.

- [ ] **Step 3: Verify visually**

Capture `--panel-demo`.
Expected: flag is 96×68, right edge has 16 px margin, no overlap with “ДОСТУП” or ping, panel height unchanged.

- [ ] **Step 4: Commit**

```bash
git add src/UI/PanelForm.cs
git commit -m "feat: double the panel flag size"
```

---

### Task 6: Close the proxy window after save

**Files:**
- Modify: `src/UI/ProxyForm.cs:393-412`

**Interfaces:**
- Consumes: `SaveRequested`, `TryClose()`.
- Produces: `SaveClicked()` closes the window only after the save handler returns true.

- [ ] **Step 1: Close after a successful save**

At the end of `SaveClicked()`, after `_model.MarkSaved()` and `UpdateSaveState()`, call `TryClose();`. Keep the existing early returns when `TryBuild` or `SaveRequested` fails.

- [ ] **Step 2: Verify manually**

Open the proxy window, change a field, press “Сохранить”.
Expected: the window closes. Break the proxy save (invalid host) and press again: the window stays open with an error.

- [ ] **Step 3: Commit**

```bash
git add src/UI/ProxyForm.cs
git commit -m "fix: close proxy settings after a successful save"
```

---

### Task 7: Full verification and local reinstall

**Files:**
- Modify: none

- [ ] **Step 1: Run the full test suite**

Run: `cmd /c test.bat`
Expected: all tests pass, 0 failed.

- [ ] **Step 2: Build release binaries**

Run: `cmd /c build.bat`
Expected: `IPTrayNext.exe` builds with exit code 0.

- [ ] **Step 3: Take fresh screenshots at 100% DPI**

Capture panel, proxy, dialog and menu. Check:
- “Настроить” aligned with the status;
- “Закрыть”/“Сохранить” centered;
- no gray window-corner halo;
- flag 96×68 without overlap;
- “Обновить” shows the loading state only while IP/ping load.

- [ ] **Step 4: Reinstall locally**

Run: `cmd /c update.bat`
Expected: tests pass, build succeeds, installed copy updated in `%LOCALAPPDATA%\Programs\IPTrayNext`.

- [ ] **Step 5: Verify installed bytes**

Compare SHA-256 of `IPTrayNext.exe` and `%LOCALAPPDATA%\Programs\IPTrayNext\IPTrayNext.exe`.
Expected: identical hashes.

- [ ] **Step 6: Commit the plan/spec only if they are not already committed**

```bash
git add docs/superpowers/specs/2026-12-04-ip-tray-followup-design.md docs/superpowers/plans/2026-12-05-ip-tray-followup.md
git commit -m "docs: plan the IP Tray follow-up fixes"
```
