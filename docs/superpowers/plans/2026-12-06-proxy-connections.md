# Proxy Connection Routing Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a live «Подключения» window that groups active bridge connections by destination host and lets the user pin each group to the upstream proxy or the direct VPN route, with rules persisted in settings.

**Architecture:** Extend the loopback HTTP bridge with a thread-safe session registry and a per-host route map. The UI polls a snapshot every 500 ms and calls bridge methods that close only the affected group. Routes persist in `proxy.routes` and are merged when the proxy form saves.

**Tech Stack:** C# WinForms, .NET Framework 4.8, built-in `csc.exe`, custom Apricot controls, console test harness.

**Spec:** `docs/superpowers/specs/2026-12-06-proxy-connections-design.md`

## Global Constraints

- Windows 10/11 x64 only.
- .NET Framework 4.8; compile with `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`.
- No NuGet packages, no .NET SDK, no Python.
- Only dark Apricot theme; colors, fonts and spacing come from `src/UI/Tokens.cs` and `src/UI/Theme.cs`; icons are Lucide only.
- The bridge listens only on `127.0.0.1`.
- The UI thread must not do DNS or network I/O; it only polls `ProxyBridge.ConnectionsSnapshot()`.
- `settings.json` writes stay atomic; old files without `routes` must load.
- Never log hosts, URLs, logins or passwords.
- 100–200% DPI: the new window caps to the work area and uses AutoScroll, like `ProxyForm`.
- Work in an isolated worktree or branch. The main workspace has an uncommitted `README.md`; do not include or overwrite that change.
- Run `cmd /c test.bat` after every task. It must end with `0 failed`.

## Review Focus

- Mixed routes in one group after the RU list loads: the row must show the newest route and a visible warning, not silently claim one route. Test in Task 3.
- A rule change closes only its group, not every bridge session. Test in Task 3.
- Service traffic (`ipwho.is`, `flagcdn.com`) must stay out of the list and the count. Test in Task 2.
- Saving the proxy form after changing routes must not erase `proxy.routes`. Test in Task 5.
- Host normalization: `Example.COM.` and `example.com` must land in the same group and rule. Test in Tasks 1 and 2.

## File Structure

| File | Responsibility |
| --- | --- |
| `src/Proxy/ProxyRoute.cs` | Route enum, host normalization, route value parsing, internal-host detection. |
| `src/Proxy/ProxyConnections.cs` | Snapshot and group models passed from bridge to UI. |
| `src/Proxy/ProxyBridge.cs` | Session registry, route selection, rule mutation, group closing, snapshot. |
| `src/Proxy/ProxyConfig.cs` | Carry the route map between settings and the running bridge. |
| `src/System/Settings.cs` | Persist `proxy.routes`, read old files, clone settings. |
| `src/AppCoordinator.cs` | Save a form config without dropping the current route map. |
| `src/AppContext.cs` | Open the connections window, save rules, close the window with its owner. |
| `src/UI/ProxyForm.cs` | «Настроить» link beside the connection count and its event. |
| `src/UI/ConnectionsForm.cs` | The connections window, polling, empty state, footer. |
| `src/UI/ConnectionRow.cs` | One host row: text, route segments, reset rule button. |
| `src/UI/Controls/SegmentedControl.cs` | Keyboard support and focus ring. |
| `src/UI/Lucide.cs` | `network` and `rotate-ccw` paths. |
| `tests/Tests.cs` | Settings, route, bridge, snapshot and coordinator tests. |
| `README.md` | User-facing description of the new window and route storage. |

---

### Task 1: Route model and settings persistence

**Files:**
- Create: `src/Proxy/ProxyRoute.cs`
- Modify: `src/System/Settings.cs` (`ProxySettings`, `AppSettings.Clone`, `SettingsStore.Load`, `SettingsStore.SaveCore`)
- Modify: `src/Proxy/ProxyConfig.cs` (`FromSettings`, `ToSettings`)
- Test: `tests/Tests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum ProxyRoute { Proxy, Vpn }

  public static class ProxyRoutes
  {
      public const string ProxyValue = "proxy";
      public const string VpnValue = "vpn";
      public static string NormalizeHost(string host);
      public static bool IsInternalHost(string host);
      public static bool TryParse(string value, out ProxyRoute route);
      public static string ToValue(ProxyRoute route);
  }
  ```
- `ProxySettings.Routes : Dictionary<string, string>`
- `ProxyConfig.Routes : Dictionary<string, string>`
- Consumes: nothing.

- [ ] **Step 1: Write the failing route and settings tests**

Add to `tests/Tests.cs`:

```csharp
[Test]
public static void ProxyRoute_NormalizesHost()
{
    Assert.Equal("example.com", ProxyRoutes.NormalizeHost(" Example.COM. "));
    Assert.Equal("", ProxyRoutes.NormalizeHost("  "));
}

[Test]
public static void ProxyRoute_ParsesValues()
{
    ProxyRoute route;
    Assert.True(ProxyRoutes.TryParse("VPN", out route));
    Assert.Equal(ProxyRoute.Vpn, route);
    Assert.True(ProxyRoutes.TryParse("proxy", out route));
    Assert.Equal(ProxyRoute.Proxy, route);
    Assert.True(!ProxyRoutes.TryParse("direct", out route));
}

[Test]
public static void ProxyRoute_RecognizesInternalHosts()
{
    Assert.True(ProxyRoutes.IsInternalHost("ipwho.is"));
    Assert.True(ProxyRoutes.IsInternalHost("flagcdn.com"));
    Assert.True(ProxyRoutes.IsInternalHost("api.ipwho.is"));
    Assert.True(!ProxyRoutes.IsInternalHost("example.com"));
}

[Test]
public static void Settings_RoutesRoundtrip()
{
    string path = Path.Combine(Path.GetTempPath(), "iptray-routes-test.json");
    AppSettings s = new AppSettings();
    s.Proxy.Routes[" YouTube.com. "] = ProxyRoutes.VpnValue;
    SettingsStore.Save(path, s);
    AppSettings loaded = SettingsStore.Load(path);
    Assert.Equal(1, loaded.Proxy.Routes.Count);
    Assert.Equal(ProxyRoutes.VpnValue, loaded.Proxy.Routes["youtube.com"]);
}

[Test]
public static void Settings_RoutesIgnoreUnknownValue()
{
    string path = Path.Combine(Path.GetTempPath(), "iptray-routes-invalid-test.json");
    File.WriteAllText(path, "{\"proxy\":{\"routes\":{\"a.com\":\"bogus\",\"b.com\":\"vpn\"}}}");
    AppSettings loaded = SettingsStore.Load(path);
    Assert.Equal(1, loaded.Proxy.Routes.Count);
    Assert.Equal(ProxyRoutes.VpnValue, loaded.Proxy.Routes["b.com"]);
}

[Test]
public static void Settings_CloneCopiesRoutes()
{
    AppSettings s = new AppSettings();
    s.Proxy.Routes["a.com"] = ProxyRoutes.VpnValue;
    AppSettings copy = s.Clone();
    copy.Proxy.Routes["a.com"] = ProxyRoutes.ProxyValue;
    Assert.Equal(ProxyRoutes.VpnValue, s.Proxy.Routes["a.com"]);
}

[Test]
public static void ProxyConfig_RoutesRoundtrip()
{
    ProxySettings settings = new ProxySettings();
    settings.Routes["youtube.com"] = ProxyRoutes.VpnValue;
    ProxyConfig config = ProxyConfig.FromSettings(settings);
    Assert.Equal(ProxyRoutes.VpnValue, config.Routes["youtube.com"]);
    ProxySettings saved = config.ToSettings();
    Assert.Equal(ProxyRoutes.VpnValue, saved.Routes["youtube.com"]);
}
```

- [ ] **Step 2: Run the tests and verify they fail**

Run: `cmd /c test.bat`
Expected: compile errors for missing `ProxyRoutes` and `Routes`, or test failures. No other tests should be changed.

- [ ] **Step 3: Implement the route model and persistence**

In `src/Proxy/ProxyRoute.cs`:

- `NormalizeHost`: null-safe trim, trim trailing `.`, lowercase invariant.
- `IsInternalHost`: normalized host equals `ipwho.is` or `flagcdn.com`, or ends with `.ipwho.is` / `.flagcdn.com`.
- `TryParse`: case-insensitive `proxy` / `vpn`.
- `ToValue`: `proxy` / `vpn`.

In `ProxySettings`, add:

```csharp
public Dictionary<string, string> Routes = new Dictionary<string, string>();
```

In `SettingsStore.Load`, read the optional `routes` object from the `proxy` dictionary. Normalize each key, skip empty keys, parse only `proxy`/`vpn`, and store strings. In `SaveCore`, write a normalized, validated `routes` object under `proxy`. In `AppSettings.Clone`, copy the dictionary.

In `ProxyConfig`, add the same `Routes` dictionary. `FromSettings` copies it from `ProxySettings.Routes`; `ToSettings` copies it back.

- [ ] **Step 4: Run the tests and verify they pass**

Run: `cmd /c test.bat`
Expected: all tests pass, including the seven new route/settings tests.

- [ ] **Step 5: Commit**

```bash
git add src/Proxy/ProxyRoute.cs src/System/Settings.cs src/Proxy/ProxyConfig.cs tests/Tests.cs
git commit -m "feat: add proxy route model and settings"
```

---

### Task 2: Bridge session registry, snapshot and service filtering

**Files:**
- Create: `src/Proxy/ProxyConnections.cs`
- Modify: `src/Proxy/ProxyBridge.cs`
- Test: `tests/Tests.cs` (add `MultiEchoUpstream` and `WaitForSnapshot` helpers)

**Interfaces:**
- Produces:
  ```csharp
  public sealed class ProxyConnectionGroup
  {
      public string Host;
      public int Connections;
      public ProxyRoute Route;
      public bool HasRule;
      public bool Mixed;
  }

  public sealed class ProxyConnectionsSnapshot
  {
      public bool Running;
      public string Error;
      public int RuleCount;
      public List<ProxyConnectionGroup> Groups;
  }

  public ProxyConnectionsSnapshot ProxyBridge.ConnectionsSnapshot();
  ```
- Consumes: `ProxyRoute`, `ProxyRoutes`, `ProxyConfig.Routes` from Task 1.

- [ ] **Step 1: Write the failing bridge snapshot tests**

Add to `tests/Tests.cs`:

```csharp
[Test]
public static void Bridge_Snapshot_GroupsByHost()
{
    using (MultiEchoUpstream upstream = new MultiEchoUpstream())
    using (ProxyBridge bridge = new ProxyBridge())
    {
        bridge.Start(new ProxyConfig { Type = "http", Host = "127.0.0.1", Port = upstream.Port, LocalPort = 0 });
        using (TcpClient a = new TcpClient("127.0.0.1", bridge.Port))
        using (TcpClient b = new TcpClient("127.0.0.1", bridge.Port))
        {
            WriteAscii(a.GetStream(), "CONNECT Example.COM:443 HTTP/1.1\r\nHost: Example.COM:443\r\n\r\n");
            WriteAscii(b.GetStream(), "CONNECT example.com:443 HTTP/1.1\r\nHost: example.com:443\r\n\r\n");
            Assert.True(ReadAscii(a.GetStream()).Contains("200"));
            Assert.True(ReadAscii(b.GetStream()).Contains("200"));

            ProxyConnectionsSnapshot snapshot = WaitForSnapshot(
                bridge, s => s.Groups.Count == 1 && s.Groups[0].Connections == 2);
            Assert.Equal("example.com", snapshot.Groups[0].Host);
            Assert.Equal(2, snapshot.Groups[0].Connections);
            Assert.Equal(2, bridge.Status().Connections);
        }
    }
}

[Test]
public static void Bridge_Snapshot_ExcludesInternalHosts()
{
    using (EchoUpstream upstream = new EchoUpstream())
    using (ProxyBridge bridge = new ProxyBridge())
    {
        bridge.Start(new ProxyConfig { Type = "http", Host = "127.0.0.1", Port = upstream.Port, LocalPort = 0 });
        using (TcpClient client = new TcpClient("127.0.0.1", bridge.Port))
        {
            WriteAscii(client.GetStream(), "CONNECT ipwho.is:443 HTTP/1.1\r\nHost: ipwho.is:443\r\n\r\n");
            Assert.True(ReadAscii(client.GetStream()).Contains("200"));
            Thread.Sleep(100);
            Assert.Equal(0, bridge.ConnectionsSnapshot().Groups.Count);
            Assert.Equal(0, bridge.Status().Connections);
        }
    }
}

[Test]
public static void Bridge_InvalidHandshake_NotCounted()
{
    using (ProxyBridge bridge = new ProxyBridge())
    {
        bridge.Start(new ProxyConfig { Type = "http", Host = "127.0.0.1", Port = 1, LocalPort = 0 });
        using (TcpClient client = new TcpClient("127.0.0.1", bridge.Port))
        {
            WriteAscii(client.GetStream(), "NOT-HTTP\r\n\r\n");
            Thread.Sleep(100);
            Assert.Equal(0, bridge.Status().Connections);
        }
    }
}
```

Add helpers near `EchoUpstream`:

- `MultiEchoUpstream`: accepts connections in a loop, responds `HTTP/1.1 200 Connection Established\r\n\r\n` to each, then echoes bytes. Expose `Port`.
- `WaitForSnapshot(ProxyBridge bridge, Func<ProxyConnectionsSnapshot, bool> predicate)`: poll every 25 ms for 3 seconds and throw on timeout.

- [ ] **Step 2: Run the tests and verify they fail**

Run: `cmd /c test.bat`
Expected: compile errors for missing `ProxyConnectionsSnapshot` or `ConnectionsSnapshot`.

- [ ] **Step 3: Implement the bridge session registry and snapshot**

In `src/Proxy/ProxyConnections.cs`, define the two public models exactly as in the Interfaces block.

In `src/Proxy/ProxyBridge.cs`:

- Reuse the existing `_gate` lock. Add:
  - `Dictionary<string, ProxyRoute> _routes`
  - `Dictionary<long, BridgeSession> _sessions`
  - `long _nextSessionId`
  - `int _visibleConnections`
- Add a private nested `BridgeSession` with `Id`, `Host`, `Port`, `Route`, `StartedUtc`, `Internal`, `ClosedByPolicy`, `Client`, `Upstream`, `SetUpstream(TcpClient)` and `Close()`.
- `Start` clears `_routes`, copies only entries whose value parses to `proxy`/`vpn` with normalized host keys, clears sessions, resets the visible count, then starts the listener.
- `Stop` closes all sessions, clears them and resets the count.
- In `HandleClient`, after parsing the request:
  1. Normalize the host.
  2. Mark it internal with `ProxyRoutes.IsInternalHost`.
  3. Compute `ruBypass` outside the lock with `_config.IgnoreRu && RuRouter.ShouldBypass(_geo, host)`.
  4. Call `CheckTunnel()` before registering.
  5. Register a `BridgeSession` under `_gate`. Route choice under the lock: internal host → `Proxy`; manual route if present; otherwise `ruBypass ? Vpn : Proxy`.
  6. Pass the session to `HandleConnect` / `HandleHttp`.
  7. Remove the session in `finally`.
- Move `CheckTunnel()` out of `HandleConnect` and `HandleHttp`; call it once before registration.
- In both handlers, branch on `session.Route == ProxyRoute.Vpn` instead of recomputing the RU rule. Call `session.SetUpstream(upstream)` immediately after creating the upstream socket.
- In `HandleClient`'s catch, set `_lastError` only when `session == null || !session.ClosedByPolicy`.
- `Status()` reads `_visibleConnections` under `_gate`.
- `ConnectionsSnapshot()` under `_gate` groups non-internal sessions by `Host`, counts them, picks the newest session's route, sets `Mixed` when another route exists in the group, sets `HasRule` from `_routes`, sets `RuleCount`, sorts groups by host case-insensitively, and returns the snapshot.
- `ProxyStatus.Connections` is the visible count, not raw accepted sockets.

- [ ] **Step 4: Run the tests and verify they pass**

Run: `cmd /c test.bat`
Expected: all tests pass; `Bridge_Snapshot_GroupsByHost` sees one group with two connections and `Bridge_Snapshot_ExcludesInternalHosts` sees zero.

- [ ] **Step 5: Commit**

```bash
git add src/Proxy/ProxyConnections.cs src/Proxy/ProxyBridge.cs tests/Tests.cs
git commit -m "feat: track proxy sessions and connection groups"
```

---

### Task 3: Route mutation, group closing and mixed-route snapshot

**Files:**
- Modify: `src/Proxy/ProxyBridge.cs`
- Test: `tests/Tests.cs` (add `RecordingUpstream`, `RawEchoServer` helpers)

**Interfaces:**
- Produces:
  ```csharp
  public void ProxyBridge.SetRoute(string host, ProxyRoute route);
  public void ProxyBridge.ResetRoute(string host);
  public void ProxyBridge.ResetRoutes();
  ```
- Consumes: Task 2 snapshot/session registry and `ProxyRoute` from Task 1.

- [ ] **Step 1: Write the failing route mutation tests**

Add to `tests/Tests.cs`:

```csharp
[Test]
public static void Bridge_SetRoute_ClosesGroupAndUsesNewRoute()
{
    using (RawEchoServer target = new RawEchoServer())
    using (RecordingUpstream upstream = new RecordingUpstream())
    using (ProxyBridge bridge = new ProxyBridge())
    {
        bridge.Start(new ProxyConfig { Type = "http", Host = "127.0.0.1", Port = upstream.Port, LocalPort = 0 });

        using (TcpClient first = new TcpClient("127.0.0.1", bridge.Port))
        {
            WriteAscii(first.GetStream(), "CONNECT 127.0.0.1:" + target.Port + " HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n");
            Assert.True(ReadAscii(first.GetStream()).Contains("200"));
            Assert.Equal(1, upstream.Connections);
            Assert.Equal(0, target.Connections);

            bridge.SetRoute("127.0.0.1", ProxyRoute.Vpn);
            WaitForSnapshot(bridge, s => s.Groups.Count == 0);
        }

        using (TcpClient second = new TcpClient("127.0.0.1", bridge.Port))
        {
            WriteAscii(second.GetStream(), "CONNECT 127.0.0.1:" + target.Port + " HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n");
            Assert.True(ReadAscii(second.GetStream()).Contains("200"));
            Assert.Equal(1, target.Connections);
            Assert.Equal(1, upstream.Connections);
        }

        bridge.ResetRoute("127.0.0.1");
        using (TcpClient third = new TcpClient("127.0.0.1", bridge.Port))
        {
            WriteAscii(third.GetStream(), "CONNECT 127.0.0.1:" + target.Port + " HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n");
            Assert.True(ReadAscii(third.GetStream()).Contains("200"));
            Assert.Equal(2, upstream.Connections);
        }
    }
}

[Test]
public static void Bridge_SetRoute_LeavesOtherGroups()
{
    using (MultiEchoUpstream upstream = new MultiEchoUpstream())
    using (ProxyBridge bridge = new ProxyBridge())
    {
        bridge.Start(new ProxyConfig { Type = "http", Host = "127.0.0.1", Port = upstream.Port, LocalPort = 0 });
        using (TcpClient first = new TcpClient("127.0.0.1", bridge.Port))
        using (TcpClient second = new TcpClient("127.0.0.1", bridge.Port))
        {
            WriteAscii(first.GetStream(), "CONNECT 127.0.0.1:443 HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n");
            WriteAscii(second.GetStream(), "CONNECT 127.0.0.2:443 HTTP/1.1\r\nHost: 127.0.0.2\r\n\r\n");
            Assert.True(ReadAscii(first.GetStream()).Contains("200"));
            Assert.True(ReadAscii(second.GetStream()).Contains("200"));
            WaitForSnapshot(bridge, s => s.Groups.Count == 2);

            bridge.SetRoute("127.0.0.1", ProxyRoute.Vpn);
            WaitForSnapshot(bridge, s => s.Groups.Count == 1 && s.Groups[0].Host == "127.0.0.2");
        }
    }
}

[Test]
public static void Bridge_ResetRoutes_ClearsRules()
{
    using (ProxyBridge bridge = new ProxyBridge())
    {
        bridge.Start(new ProxyConfig { Type = "http", Host = "127.0.0.1", Port = 1, LocalPort = 0 });
        bridge.SetRoute("a.example", ProxyRoute.Vpn);
        bridge.SetRoute("b.example", ProxyRoute.Proxy);
        Assert.Equal(2, bridge.ConnectionsSnapshot().RuleCount);
        bridge.ResetRoutes();
        Assert.Equal(0, bridge.ConnectionsSnapshot().RuleCount);
    }
}

[Test]
public static void Bridge_Snapshot_MarksMixedRoutes()
{
    using (RawEchoServer target = new RawEchoServer())
    using (RecordingUpstream upstream = new RecordingUpstream())
    using (ProxyBridge bridge = new ProxyBridge())
    {
        bridge.Start(new ProxyConfig
        {
            Type = "http",
            Host = "127.0.0.1",
            Port = upstream.Port,
            LocalPort = 0,
            IgnoreRu = true
        });
        bridge.SetGeoList(GeoList.Parse("127.0.0.0/8"));

        using (TcpClient first = new TcpClient("127.0.0.1", bridge.Port))
        {
            WriteAscii(first.GetStream(), "CONNECT 127.0.0.1:" + target.Port + " HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n");
            Assert.True(ReadAscii(first.GetStream()).Contains("200"));

            bridge.SetGeoList(GeoList.Parse(""));
            using (TcpClient second = new TcpClient("127.0.0.1", bridge.Port))
            {
                WriteAscii(second.GetStream(), "CONNECT 127.0.0.1:" + target.Port + " HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n");
                Assert.True(ReadAscii(second.GetStream()).Contains("200"));
                ProxyConnectionsSnapshot snapshot = WaitForSnapshot(
                    bridge, s => s.Groups.Count == 1 && s.Groups[0].Connections == 2);
                Assert.True(snapshot.Groups[0].Mixed);
            }
        }
    }
}
```

Add helpers near `EchoUpstream`:

- `RecordingUpstream`: HTTP proxy stub that accepts connections in a loop, responds `200 Connection Established`, echoes, and exposes `Connections`.
- `RawEchoServer`: raw TCP echo server for the direct route, exposes `Port` and `Connections`.

- [ ] **Step 2: Run the tests and verify they fail**

Run: `cmd /c test.bat`
Expected: compile errors for missing `SetRoute`, `ResetRoute`, `ResetRoutes`.

- [ ] **Step 3: Implement route mutation and group closing**

In `src/Proxy/ProxyBridge.cs`:

- `SetRoute(host, route)`: normalize the host; ignore an empty host; under `_gate` store the rule and collect sessions whose host matches; unlock; for each collected session set `ClosedByPolicy = true` and call `Close()`.
- `ResetRoute(host)`: normalize; under `_gate` remove the rule and collect matching sessions; unlock; close them the same way.
- `ResetRoutes()`: under `_gate` copy the set of hosts that have rules, collect sessions in those groups, clear `_routes`; unlock; close the collected sessions.
- Keep `UnregisterSession` responsible for removing sessions and decrementing the visible count in the `finally` block, so no double decrement happens.
- `SetRoute` must set the rule even when it equals the current default route. Do not compare against `RuRouter`.
- `ConnectionsSnapshot()` must set `Mixed` when the group's sessions contain more than one route.

- [ ] **Step 4: Run the tests and verify they pass**

Run: `cmd /c test.bat`
Expected: all tests pass; the mixed-route test sees `Mixed == true`; the other-group test leaves `127.0.0.2` visible.

- [ ] **Step 5: Commit**

```bash
git add src/Proxy/ProxyBridge.cs tests/Tests.cs
git commit -m "feat: apply per-host proxy routes and close groups"
```

---

### Task 4: Proxy link, connections window and Apricot controls

**Files:**
- Modify: `src/UI/ProxyForm.cs`
- Create: `src/UI/ConnectionsForm.cs`
- Create: `src/UI/ConnectionRow.cs`
- Modify: `src/UI/Controls/SegmentedControl.cs`
- Modify: `src/UI/Lucide.cs`
- Test: `tests/Tests.cs`

**Interfaces:**
- Produces:
  ```csharp
  // On ProxyForm:
  public event Action ConnectionsRequested;

  public sealed class ConnectionsForm : Form
  {
      public ConnectionsForm(
          Func<ProxyConnectionsSnapshot> snapshotProvider,
          Action<string, ProxyRoute> routeChanged,
          Action<string> routeReset,
          Action resetRoutes);
  }

  public sealed class ConnectionRow : Control
  {
      public ConnectionRow(
          ProxyConnectionGroup group,
          Action<string, ProxyRoute> routeChanged,
          Action<string> ruleReset);
      public void UpdateGroup(ProxyConnectionGroup group);
  }

  public static class ConnectionText
  {
      public static string Count(int connections);
  }
  ```
- Consumes: Task 2 snapshot model and Task 3 route callbacks.

- [ ] **Step 1: Write the failing text and keyboard tests**

Add to `tests/Tests.cs`:

```csharp
[Test]
public static void ConnectionText_CountPlural()
{
    Assert.Equal("1 соединение", ConnectionText.Count(1));
    Assert.Equal("2 соединения", ConnectionText.Count(2));
    Assert.Equal("5 соединений", ConnectionText.Count(5));
    Assert.Equal("11 соединений", ConnectionText.Count(11));
    Assert.Equal("21 соединение", ConnectionText.Count(21));
}

private sealed class TestSegment : SegmentedControl
{
    public void Press(Keys key)
    {
        OnKeyDown(new KeyEventArgs(key));
    }
}

[Test]
public static void SegmentedControl_KeyboardMovesSelection()
{
    using (TestSegment control = new TestSegment())
    {
        control.Options = new string[] { "Прокси", "ВПН" };
        control.Press(Keys.Right);
        Assert.Equal(1, control.SelectedIndex);
        control.Press(Keys.Left);
        Assert.Equal(0, control.SelectedIndex);
    }
}
```

- [ ] **Step 2: Run the tests and verify they fail**

Run: `cmd /c test.bat`
Expected: a compile error for missing `ConnectionText`. Once it compiles, `SegmentedControl_KeyboardMovesSelection` fails because Right does not change the selection.

- [ ] **Step 3: Add the proxy link**

In `src/UI/ProxyForm.cs`:

- Add `public event Action ConnectionsRequested;`.
- Add a `private readonly ApricotButton _connectionsLink;` field.
- In the constructor after `_status`, create a plain button:
  - text `Настроить`
  - `Plain = true`
  - `TextAlign = ContentAlignment.MiddleLeft`
  - `Font = Theme.Px(12f, FontWeight.Medium)`
  - `TextInset = 2`
  - bounds `S(200), S(796), S(64), S(20)`
  - disabled by default
  - click raises `ConnectionsRequested`
- Change the existing footer bounds:
  - `_status`: `S(16), S(796), S(180), S(20)`
  - `_closeButton`: `S(272), S(788), S(84), S(34)`
  - `_save`: `S(364), S(788), S(100), S(34)`
- In `ShowStatus`, set `_connectionsLink.Enabled = status.Running;`.
- Change the running status text to `"Мост запущен · " + status.Connections` and keep the existing error/blocked/off texts.

- [ ] **Step 4: Add the Lucide icons**

In `src/UI/Lucide.cs`:

- Add `Network` and `RotateCcw` to `LucideIcon`.
- Build them with the existing path helpers:
  - `RotateCcw`: the two Lucide arcs (`M3 12a9 9 0 1 0 9-9...` and `M3 3v5h5`).
  - `Network`: three rounded 6×6 tiles at `(2,16)`, `(9,2)`, `(16,16)` and the two connector paths.

- [ ] **Step 5: Implement `ConnectionText` and `ConnectionRow`**

In `src/UI/ConnectionRow.cs`:

- `ConnectionText.Count(int)` uses the Russian plural rule: `n % 100` in 11–14 → `соединений`; else `n % 10 == 1` → `соединение`; `n % 10` in 2–4 → `соединения`; otherwise `соединений`. Use `Math.Abs` so 0 and negatives are safe.
- `ConnectionRow` is a 60 px-high control with `BackColor = Tokens.Surface`.
- Child layout, applied in `OnResize` from `ClientSize.Width`:
  - `SegmentedControl` at `(Width - 148, 16, 132, 28)`, options `Прокси`/`ВПН`.
  - `IconButton` at `(Width - 180, 18, 24, 24)`, icon `RotateCcw`, tooltip «Сбросить правило», visible only when `group.HasRule`.
- Paint host at `(16, 10)`, 15 px semibold `Tokens.Ink`; paint the count at `(16, 31)`, 12 px `Tokens.Ink2`. If `group.Mixed`, append `" · часть на другом маршруте"` and use `Tokens.Warning`.
- Draw a bottom separator from `x=16` to `Width-16` in `Tokens.Line`.
- Hover: fill `Tokens.Surface2` using `Theme.Mix` and `AnimatedFloat` over `Tokens.DurationHover`.
- Handle `SegmentedControl.SelectedIndexChanged`: ignore while updating; call `routeChanged(group.Host, index == 1 ? ProxyRoute.Vpn : ProxyRoute.Proxy)`.
- Handle reset click: call `ruleReset(group.Host)`.
- `UpdateGroup(group)` updates the text, route selection and reset visibility without raising events.

- [ ] **Step 6: Create the `ConnectionsForm` window and header**

Create `src/UI/ConnectionsForm.cs` with the same window chrome as `ProxyForm`:

- `FormBorderStyle.None`, `ShowInTaskbar = false`, `TopMost = true`, `BackColor = Tokens.Bg`, `KeyPreview = true`, `ClientSize = new Size(S(480), S(502))`.
- Cap height to `Screen.FromPoint(Cursor.Position).WorkingArea.Height - S(24)` and enable `AutoScroll` when capped.
- Header: title «Подключения» at `(16, 14, 220, 26)`, 20 px semibold; subtitle «Активные соединения через мост» at `(16, 40, 300, 18)`, 13 px `Tokens.Ink2`; `IconButton` X at `(428, 14, 36, 36)`.
- Caption «АКТИВНЫЕ» at `(16, 72, 200, 16)`, 12 px medium `Tokens.Ink2`.
- Apply the same DWM no-round/no-border attributes and `Region` radius 20 as `ProxyForm`.

- [ ] **Step 7: Add the list, rows and empty state**

- List `Card` at `(16, 96, 448, 320)` with `AutoScroll = true`. Add `ConnectionRow` children.
- Add a nested `ConnectionEmptyState : Control` at `(16, 96, 448, 320)` that paints:
  - `Network` icon 24 px at the horizontal center;
  - title «Нет активных подключений» 15 px semibold;
  - subtitle «Подключения появятся, когда приложение начнёт ходить через прокси» 12 px `Tokens.Ink2`.
- When `snapshot.Running == false`, show the same control with «Мост выключен» и «Включите прокси, чтобы увидеть подключения.».
- Show the card only when there is at least one group; show the empty state otherwise.
- Update rows in place by host; create/remove rows only when the group set changes. Keep alphabetical order.
- Call `SetWindowTheme(_list.Handle, "DarkMode_Explorer", null)` when the list handle exists.

- [ ] **Step 8: Add the footer, polling and callbacks**

- Hint label at `(16, 424, 448, 18)`, 12 px `Tokens.Ink2`: «ВПН» — напрямую из моста, без upstream.
- Rules label at `(16, 458, 180, 20)`, 12 px `Tokens.Ink2`.
- Reset `ApricotButton` at `(200, 452, 100, 34)`, plain, icon `RotateCcw`, text «Сбросить», visible only when `RuleCount > 0`.
- Close `ApricotButton` at `(364, 452, 100, 34)`, text «Закрыть».
- Timer 500 ms calls `snapshotProvider` inside `try/catch`; on exception keep the last snapshot and show the error in the empty state.
- `RuleCount` controls the rules label and reset visibility. On route change, show «Маршрут сохранён. Соединения переподключаются.» for 2.5 s; on reset show «Правила сброшены.» for 2.5 s.
- Reset click calls `resetRoutes()`. Row callbacks call `routeChanged` / `routeReset`.
- `Esc` closes; `FormClosed` stops and disposes the timer.

- [ ] **Step 9: Add keyboard support to `SegmentedControl`**

In `src/UI/Controls/SegmentedControl.cs`:

- Add `SetStyle(ControlStyles.Selectable, true)` and `TabStop = true`.
- `IsInputKey` returns true for Left, Right, Space and Enter.
- `OnKeyDown`: call `Theme.NoteKeyboard()`; Left/Right move the selection and raise `SelectedIndexChanged`; Space/Enter do nothing beyond marking the event handled.
- Invalidate on focus gain/loss and draw a focus ring around the track when focused, using `Theme.DrawFocusRing`.

- [ ] **Step 10: Run the tests and build**

Run: `cmd /c test.bat`
Expected: all tests pass, including the plural and keyboard tests.
Run: `cmd /c build.bat`
Expected: exit code 0; `IPTrayNext.exe` is produced.

- [ ] **Step 11: Commit**

```bash
git add src/UI/ProxyForm.cs src/UI/ConnectionsForm.cs src/UI/ConnectionRow.cs src/UI/Controls/SegmentedControl.cs src/UI/Lucide.cs tests/Tests.cs
git commit -m "feat: add connections window and proxy link"
```

---

### Task 5: App wiring and route preservation

**Files:**
- Modify: `src/AppCoordinator.cs` (`SaveConfig`)
- Modify: `src/AppContext.cs` (window ownership, callbacks, shutdown)
- Test: `tests/Tests.cs`

**Interfaces:**
- Consumes: `ConnectionsForm`, `ProxyForm.ConnectionsRequested`, `ProxyBridge.ConnectionsSnapshot`, `SetRoute`, `ResetRoute`, `ResetRoutes`.
- Produces: no new public types; `AppContext` owns the new window.

- [ ] **Step 1: Write the failing coordinator test**

Add to `tests/Tests.cs`:

```csharp
[Test]
public static void Coordinator_SaveProxyConfig_PreservesRoutes()
{
    List<string> calls = new List<string>();
    AppCoordinator coordinator = Fakes.Make(calls);
    coordinator.Settings.Proxy.Routes["youtube.com"] = ProxyRoutes.VpnValue;

    ProxyConfig config = ProxyConfig.Parse("user:pass@new.example.com:1080");
    Assert.True(coordinator.SaveProxyConfig(config, false));
    Assert.Equal(ProxyRoutes.VpnValue, coordinator.Settings.Proxy.Routes["youtube.com"]);
}
```

- [ ] **Step 2: Run the test and verify it fails**

Run: `cmd /c test.bat`
Expected: the new test fails because `SaveConfig` replaces the route map with the empty map from the parsed config.

- [ ] **Step 3: Preserve routes in `AppCoordinator.SaveConfig`**

In `src/AppCoordinator.cs`, add `using System.Collections.Generic;` and change:

```csharp
private void SaveConfig(ProxyConfig config, bool enabled)
{
    Dictionary<string, string> routes = _settings.Proxy.Routes;
    _settings.Proxy = config.ToSettings();
    _settings.Proxy.Routes = routes ?? new Dictionary<string, string>();
    _settings.Proxy.Enabled = enabled;
    // ProxyFormModel.Gather() never edits routes, so the config passed to
    // StartProxy would otherwise carry an empty or stale map.
    config.Routes = new Dictionary<string, string>(_settings.Proxy.Routes);
    _save();
}
```

This keeps the live route map when the proxy form saves its fields and makes the same map available to `StartProxy(config)` immediately after the save. `StartProxy` still receives routes through `ProxyConfig.FromSettings` on startup and toggles.

- [ ] **Step 4: Wire the window in `AppContext`**

In `src/AppContext.cs`:

- Add `private ConnectionsForm _connectionsForm;`.
- In `OpenProxyWindow`, subscribe:
  ```csharp
  _proxyForm.ConnectionsRequested += delegate { OpenConnectionsWindow(); };
  ```
- In the existing `ClosedEvent` handler, call `CloseConnectionsWindow()` before setting `_proxyForm = null`.
- Add:
  ```csharp
  private void OpenConnectionsWindow()
  {
      if (_proxyForm == null || _proxyForm.IsDisposed)
          return;
      if (_connectionsForm != null && !_connectionsForm.IsDisposed)
      {
          _connectionsForm.Activate();
          return;
      }
      _connectionsForm = new ConnectionsForm(
          delegate { return _proxyBridge.ConnectionsSnapshot(); },
          SetConnectionRoute,
          ResetConnectionRoute,
          ResetConnectionRoutes);
      _connectionsForm.FormClosed += delegate { _connectionsForm = null; };
      _connectionsForm.Show(_proxyForm);
  }
  ```
- Implement callbacks:
  - `SetConnectionRoute(string host, ProxyRoute route)`: normalize, call `_proxyBridge.SetRoute`, write `_settings.Proxy.Routes[key] = ProxyRoutes.ToValue(route)`, call `SaveSettings` without a host in any log.
  - `ResetConnectionRoute(string host)`: normalize, call `_proxyBridge.ResetRoute`, remove from the settings map, save.
  - `ResetConnectionRoutes()`: call `_proxyBridge.ResetRoutes`, clear the settings map, save.
- `CloseConnectionsWindow()` closes and disposes the window if it exists. Call it from the proxy form's `ClosedEvent`, `ExitApplication` and `ExitThreadCore`.
- Wrap `SaveSettings` in `try/catch` and log a generic «Не удалось сохранить настройки» message without a host. The bridge rule still applies for the current run.
- Do not add route logs. Do not touch the system proxy.

- [ ] **Step 5: Run the tests and build**

Run: `cmd /c test.bat`
Expected: all tests pass, including `Coordinator_SaveProxyConfig_PreservesRoutes`.
Run: `cmd /c build.bat`
Expected: exit code 0.

- [ ] **Step 6: Commit**

```bash
git add src/AppCoordinator.cs src/AppContext.cs tests/Tests.cs
git commit -m "feat: wire proxy connection routes into the app"
```

---

### Task 6: README, status and final verification

**Files:**
- Modify: `README.md`
- Modify: `docs/superpowers/specs/2026-12-06-proxy-connections-design.md` (status line)
- Test: no new unit test; run the full suite and build.

- [ ] **Step 1: Update the README**

Add to «Что умеет»:

```
- Окно «Подключения»: активные подключения по адресам, переключатель «Прокси/ВПН», правила запоминаются.
```

Add to «Прокси и безопасность»:

```
- Список показывает только трафик локального моста; служебные `ipwho.is` и `flagcdn.com` скрыты.
- Правила маршрутов хранятся в `proxy.routes` и переживают перезапуск.
```

Add to the data section:

```
- маршруты по адресам: `settings.json` → `proxy.routes`;
```

- [ ] **Step 2: Mark the design implemented**

Change the status line in `docs/superpowers/specs/2026-12-06-proxy-connections-design.md` from `Статус: на согласовании` to `Статус: выполнено`.

- [ ] **Step 3: Run the full verification**

Run: `cmd /c test.bat`
Expected: final line is `N passed, 0 failed`.
Run: `cmd /c build.bat`
Expected: exit code 0 and `IPTrayNext.exe` exists.
Run: `git status --short`
Expected: only the files listed in this task are modified.

- [ ] **Step 4: Commit**

```bash
git add README.md docs/superpowers/specs/2026-12-06-proxy-connections-design.md
git commit -m "docs: describe proxy connection routing"
```

---

## Manual acceptance

After the automated steps, the user verifies in the running app:

1. Start the proxy, open a site, click «Настроить» beside the connection count.
2. The site appears as one row with its connection count.
3. Switch the row to «ВПН»: current sockets close and the site reconnects; the rule is saved.
4. Press the row reset button: the rule disappears and the site reconnects on the default route.
5. Enable RU bypass, open a Russian site: the row starts on «ВПН»; switching to «Прокси» wins.
6. Confirm `ipwho.is` and `flagcdn.com` never appear.
7. Restart the app: saved rules remain.
8. Press «Сбросить»: all rules disappear and active groups reconnect.
9. Check empty state, bridge-off state, 100/125/150/200% DPI, keyboard and clipped text.
