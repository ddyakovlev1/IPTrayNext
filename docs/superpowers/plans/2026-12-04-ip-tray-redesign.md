# IP Tray Redesign and Local Rewrite Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Переписать IP Tray локально на C# WinForms в дизайн-системе Apricot, без карты подключения, с полным паритетом функций и отдельным безопасным контуром разработки `IPTrayNext`.

**Architecture:** Один процесс .NET Framework 4.8, один exe, собираемый встроенным `csc.exe`. WinForms с полностью кастомной отрисовкой Apricot; сеть, WFP, прокси-мост, системный прокси и часовой пояс — отдельные модули с тонкими интерфейсами, чтобы их можно было тестировать без реальной сети и реестра. Старый Python-код в `KillSwitch` — эталон поведения, только чтение.

**Tech Stack:** C# 5, WinForms, .NET Framework 4.8, `csc.exe`, `JavaScriptSerializer`, `ProtectedData`, P/Invoke (`fwpuclnt.dll`, `iphlpapi.dll`, `wininet.dll`), сокеты, `schtasks.exe`, `tzutil.exe`. Без NuGet и внешних пакетов.

**Spec:** `docs/superpowers/specs/2026-12-04-ip-tray-redesign.md`

## Global Constraints

- Windows 10/11 x64; .NET Framework 4.8; компилятор `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`.
- Никаких NuGet-пакетов, Python-зависимостей и внешних DLL.
- Только тёмная тема Apricot; цвета, отступы, шрифты и анимации — из `tokens/Tokens.cs` и `DESIGN.md`.
- Весь текст интерфейса — на русском, короткий, действия — глаголами.
- Карты подключения нет: ни кнопки ↗, ни окна, ни модели узлов.
- Контур разработки: exe `IPTrayNext.exe`, данные `%LOCALAPPDATA%\IPTrayNext`, мьютекс `IPTrayNext_SingleInstance`, задача `IPTrayNext`.
- Старый репозиторий `C:\Users\Danil\Documents\KillSwitch` только читается; изменения только в `C:\Users\Danil\Documents\OpenCode\IPTray`.
- Опасные функции (kill switch, прокси, смена пояса) при первом запуске новой версии выключены, даже если старые настройки включены.
- Права администратора нужны для WFP, задачи Планировщика и `tzutil`; без них интерфейс честно показывает недоступность.
- Логи не содержат URL, логинов, паролей и содержимого трафика.
- Одна главная кнопка на экран; оранжевый — только «включено / выбрано / фокус».
- Каждый task заканчивается зелёным `test.bat` и коммитом.

## Review Focus

- Сеть недоступна или ipwho.is вернул мусор/редирект: приложение не зависает, показывает «Не удалось получить IP» и «Повторить», пинг «нет ответа». Тест: `IpClient_Parse_RejectsMissingIp`, `PanelText_ErrorState` (Task 5, 6).
- Включение kill switch не удалось (нет прав, ошибка WFP): свитч остаётся выключенным, сеть не рвётся, в лог пишется ошибка. Тест: `KillSwitch_EnableFailure_StaysOff` (Task 8).
- Upstream-прокси не отвечает или туннель пропал: клиенты получают 502, системный прокси не остаётся указывать на мёртвый мост, статус говорит «нет туннеля»/«ошибка». Тест: `Bridge_TunnelGone_Returns502`, `SystemProxy_Recover` (Task 9, 10, 14).
- Падение или выход при активном системном прокси/поясе: следующий старт восстанавливает реестр и пояс, WFP-фильтры исчезают вместе с процессом. Тест: `SystemProxy_Recover_RestoresOwned`, `TimeZone_Recover` (Task 9, 12, 14).
- Несохранённые поля прокси и мастер-свитч: нельзя включить мост с невалидными или чужими полями, закрытие не теряет изменения молча. Тест: `ProxyFormModel_MasterSwitchInvalid_StaysOff` (Task 11).

---

## File Structure

```
IPTray/
  build.bat                 сборка IPTrayNext.exe (asInvoker)
  build-admin.bat           сборка с манифестом requireAdministrator
  test.bat                  сборка и запуск консольных тестов
  update.bat                сборка + установка в %LOCALAPPDATA%\Programs\IPTrayNext
  make-icon.ps1             app.ico: плитка Apricot + глобус
  app.manifest              asInvoker
  app.admin.manifest        requireAdministrator
  .gitignore
  README.md
  src/
    Program.cs              вход, мьютекс, DPI, ApplicationContext
    AppContext.cs           трей, плашка, окна, таймеры
    AppCoordinator.cs       сценарии старта/выхода/переключений
    AppState.cs             снимок состояния для UI
    System/
      AppPaths.cs           %LOCALAPPDATA%\IPTrayNext и подпапки
      Settings.cs           JSON, старый формат, атомарная запись
      Log.cs                ротация 200 КБ × 1
      Autostart.cs          schtasks IPTrayNext
      TimeZoneController.cs backup/applied/owned, tzutil
      TzMap.cs              IANA ↔ Windows ID (сгенерирован)
      Admin.cs              проверка прав
      SingleInstance.cs     именованный мьютекс
    Net/
      IpInfo.cs             модель ответа ipwho.is
      IpClient.cs           HTTP, JSON, таймаут 5 с
      FlagCache.cs          flagcdn.com, кэш PNG, иконка
      Ping.cs               ping.exe, разбор RU/EN
      GeoList.cs            ru.zone, IPv4/IPv6 CIDR
      NetworkWatcher.cs     события сети + страховка
    Security/
      Wfp.cs                структуры, сессия, фильтры
      KillSwitch.cs         enable/disable/refresh, состояние
      Dpapi.cs              Protect/Unprotect
      Adapters.cs           LUID туннеля Happ и loopback
    Proxy/
      ProxyConfig.cs        модель, разбор строки, валидация
      ProxyBridge.cs        локальный HTTP-прокси
      Socks5Client.cs       upstream SOCKS5 + auth
      HttpUpstream.cs       upstream HTTP CONNECT + auth
      SystemProxy.cs        реестр, backup/restore/recover
      RuRouter.cs           обход RU по GeoList
    UI/
      Tokens.cs             значения Apricot
      Theme.cs              шрифты, масштаб, скругления
      Motion.cs             ease-кривые, reduced motion
      Lucide.cs             пути иконок
      PanelText.cs          чистые тексты и тона состояний
      PanelForm.cs          плашка
      ProxyForm.cs          окно «Прокси»
      ProxyFormModel.cs     черновик формы, dirty, валидация
      TrayMenuForm.cs       тёмное меню
      MenuModel.cs          модель пунктов меню
      GalleryForm.cs        витрина контролов (--gallery)
      Controls/
        Switch.cs
        ApricotButton.cs
        IconButton.cs
        TextField.cs
        Chip.cs
  tests/
    TestRunner.cs           [Test], Assert, запуск по reflection
    Tests.cs                все тесты
  tools/
    gen-tzmap.ps1           одноразовая генерация TzMap.cs
```

---

### Task 1: Scaffold, Apricot tokens, motion, test harness

**Files:**
- Create: `.gitignore`, `build.bat`, `build-admin.bat`, `test.bat`, `app.manifest`, `app.admin.manifest`, `src/Program.cs`, `src/UI/Tokens.cs`, `src/UI/Theme.cs`, `src/UI/Motion.cs`, `tests/TestRunner.cs`, `tests/Tests.cs`
- Test: `tests/Tests.cs`

**Interfaces:**
- Consumes: nothing.
- Produces: `IPTray.UI.Tokens` (static readonly `Color` fields `Bg`, `Surface`, `Surface2`, `Surface3`, `Line`, `ControlBorder`, `TrackOff`, `Knob`, `Ink`, `Ink2`, `Ink3`, `Accent`, `AccentHover`, `AccentFill`, `AccentFillHover`, `OnAccent`, `AccentText`, `AccentSoft`, `FocusRing`, `Danger`, `Success`, `Warning`; const ints `Space1..Space8`, `SpaceIconGap`, `RadiusSm..RadiusXl`, `DurationHover`, `DurationCheck`, `DurationTrack`, `DurationSwitch`, `DurationAppear`, `DurationFlip`, `DurationSpin`; `float IconStroke`; `string FontSans`, `FontSansFallback`).
- Produces: `IPTray.UI.Theme.S(int px, float scale) -> int`, `Theme.RoundRect(RectangleF r, float radius) -> GraphicsPath`, `Theme.Font(float size, FontStyle style) -> Font`, `Theme.Mono(float size, FontStyle style) -> Font`.
- Produces: `IPTray.UI.Motion.EaseOut(double) -> double`, `EaseInOut(double) -> double`, `EaseSwitch(double) -> double`, `AnimationsEnabled { get; }`.
- Produces: `IPTray.Tests.TestAttribute`, `Assert.Equal<T>(T expected, T actual)`, `Assert.True(bool, string)`, `Assert.Throws<T>(Action)`; `TestRunner.Main() -> int` discovers `[Test]` static methods.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public static void Theme_Scale_UsesDpi()
{
    Assert.Equal(15, Theme.S(10, 1.5f));
    Assert.Equal(10, Theme.S(10, 1.0f));
}

[Test] public static void Tokens_MatchApricot()
{
    Assert.Equal(Color.FromArgb(0x0f, 0x0f, 0x10), Tokens.Bg);
    Assert.Equal(Color.FromArgb(0xff, 0x7a, 0x1a), Tokens.Accent);
}

[Test] public static void Motion_EaseOut_Endpoints()
{
    Assert.Equal(0.0, Motion.EaseOut(0));
    Assert.Equal(1.0, Motion.EaseOut(1));
    Assert.True(Motion.EaseOut(0.5) > 0.5);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cmd /c test.bat`
Expected: FAIL — `Theme`, `Tokens`, `Motion` or `TestAttribute` not found.

- [ ] **Step 3: Implement scaffold**

Create `build.bat` and `test.bat` using a response file:

```bat
@echo off
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
dir /s /b src\*.cs > sources.rsp
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Web.Extensions.dll /r:System.Security.dll /out:IPTrayNext.exe @sources.rsp
```

`test.bat` does the same with `/target:exe /main:IPTray.Tests.TestRunner.Main /out:tests\IPTrayNext.Tests.exe sources + tests\*.cs` and runs the exe. `build-admin.bat` is the same as `build.bat` with `/win32manifest:app.admin.manifest /out:IPTrayNext-admin.exe`; `app.manifest` is `asInvoker`, `app.admin.manifest` is `requireAdministrator`. Copy all token values verbatim from the Apricot `tokens/Tokens.cs`. Implement `Theme.S` as `(int)Math.Round(px * scale)`. `Theme.Font` tries `Segoe UI Variable Text`, falls back to `Segoe UI`; `Mono` uses `Consolas` then `Courier New`. `Motion.EaseOut(t) = 1 - (1-t)^2`; `EaseInOut` cubic; `EaseSwitch` solves `cubic-bezier(.3,.7,.4,1)` with Newton iterations and clamps. `Program.Main` is `[STAThread]`, calls `SetProcessDPIAware`, shows a dark 360×200 form titled `IP Tray Next`.

- [ ] **Step 4: Run tests and the app**

Run: `cmd /c test.bat` — Expected: all tests pass, exit code 0.
Run: `IPTrayNext.exe` — Expected: dark empty window, closes normally.

- [ ] **Step 5: Commit**

```bash
git init
git add -A
git commit -m "chore: scaffold IPTrayNext with Apricot tokens and test harness"
```

---

### Task 2: Apricot controls and gallery

**Files:**
- Create: `src/UI/Lucide.cs`, `src/UI/Controls/Switch.cs`, `src/UI/Controls/ApricotButton.cs`, `src/UI/Controls/IconButton.cs`, `src/UI/Controls/TextField.cs`, `src/UI/Controls/Chip.cs`, `src/UI/GalleryForm.cs`, `src/Program.cs` (add `--gallery`)
- Test: `tests/Tests.cs`

**Interfaces:**
- Consumes: Tokens, Theme, Motion.
- Produces: `enum LucideIcon { Check, X, RefreshCw, Settings, Copy, Eye, EyeOff, Globe, Plus, ArrowUp }`; `Lucide.Draw(Graphics g, RectangleF r, Color color, LucideIcon icon)`.
- Produces: `Switch : Control` with `bool IsOn { get; }`, `event EventHandler Toggled`, `void SetOn(bool on, bool animate = true)`, `void Toggle()`.
- Produces: `ApricotButton : Control` with `string Text`, `bool Primary`, `LucideIcon? Icon`, `event EventHandler Click`.
- Produces: `IconButton : Control` with `LucideIcon Icon`, `bool Primary`, `int Size = 36`, `string ToolTip`.
- Produces: `TextField : Control` with `string Value`, `string LabelText`, `string Placeholder`, `string ErrorText`, `bool Password`, `bool ReadOnly`, `bool Mono`, `event EventHandler ValueChanged`.
- Produces: `Chip : Control` with `string Text`, `bool Changed`.
- Produces: `GalleryForm` showing every control; opened with `--gallery`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public static void Switch_Toggle_RaisesOnce()
{
    using (var s = new Switch())
    {
        int count = 0;
        s.Toggled += (o, e) => count++;
        s.Toggle();
        Assert.True(s.IsOn);
        Assert.Equal(1, count);
    }
}

[Test] public static void TextField_Password_UsesPasswordChar()
{
    using (var f = new TextField { Password = true })
    {
        f.Value = "secret";
        Assert.Equal('\u25CF', f.PasswordCharForTest);
    }
}

[Test] public static void Motion_EaseSwitch_Monotonic()
{
    double last = 0;
    for (int i = 0; i <= 20; i++)
    {
        double v = Motion.EaseSwitch(i / 20.0);
        Assert.True(v >= last - 0.0001);
        last = v;
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cmd /c test.bat` — Expected: FAIL, controls not found.

- [ ] **Step 3: Implement controls and gallery**

Switch: 44×26 track, 22 px knob, `TrackOff` / `Accent`, 220 ms timer driven by `Stopwatch`; keyboard Space/Enter; `Toggled` only on state change. Buttons: 34 px height, radius 10, hover `Surface3`, press scale 0.97; primary uses `AccentFill` + white text. IconButton: 36 px circle, icon 20 px (55% diameter), hover `Surface3`. TextField: label above, 34 px field, `Surface2`, 1 px `ControlBorder`, 2 px `Accent` on focus, `Danger` on error; inner TextBox borderless; expose `PasswordCharForTest`. Chip: 22 px height, radius 6, neutral `Surface2`/`Ink2`, changed `AccentSoft`/`AccentText`. Use `Lucide.Draw` with 1.75 stroke scaled by `r.Width / 24`. `GalleryForm` lays controls in two columns with captions on `Bg`; `Program.Main` opens it for `--gallery`.

- [ ] **Step 4: Run tests and look at the gallery**

Run: `cmd /c test.bat` — Expected: PASS.
Run: `IPTrayNext.exe --gallery` — Expected: dark gallery, no light controls, no clipped labels; screenshot at 100% and 150%.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat: add Apricot WinForms controls and gallery"
```

---

### Task 3: Tray shell, custom menu, app paths, icon

**Files:**
- Create: `src/System/AppPaths.cs`, `src/Net/IpInfo.cs`, `src/AppState.cs`, `src/UI/MenuModel.cs`, `src/UI/TrayMenuForm.cs`, `src/AppContext.cs`, `make-icon.ps1`, `tests/Tests.cs`
- Modify: `src/Program.cs`, `src/UI/Theme.cs` (app icon), `build.bat` (compile icon)

**Interfaces:**
- Consumes: Theme, Lucide, Tokens.
- Produces: `IpInfo { string Ip, Country, CountryCode, City, TimeZone; int? TimeZoneOffset; }`.
- Produces: `Theme.AppIcon() -> Icon` (graphite tile + accent globe); `Theme.GlobeIcon(int size) -> Icon`.
- Produces: `AppPaths` with `AppPaths(string root)`, `static AppPaths Default`, properties `Root`, `SettingsPath`, `LogPath`, `FlagsDir`, `GeoPath`, `AutostartMarker`.
- Produces: `AppState { IpInfo Ip; bool IpLoading; string IpError; double? Ping; bool PingLoading; bool KillSwitchOn; bool KillSwitchAvailable; bool ProxyConfigured; bool ProxyEnabled; bool ProxyRunning; bool ProxyBlocked; string ProxyError; int LocalPort; bool TimezoneOn; bool TimezoneAvailable; string ZoneIp; string ZoneReal; bool AutostartOn; bool AutostartAvailable; }` (all fields mutable; UI-only fields are filled by later tasks).
- Produces: `enum MenuAction { Show, ToggleKillSwitch, ToggleProxy, ToggleTimezone, OpenProxy, ToggleAutostart, Exit }`; `MenuItemModel { string Text; bool Checked; bool Enabled; bool Separator; MenuAction Action; }`; `MenuModel.Build(AppState state) -> IReadOnlyList<MenuItemModel>`.
- Produces: `TrayMenuForm.ShowAt(Point screenPoint)`, `event Action<MenuAction> Command`.
- Produces: `AppContext` owning `NotifyIcon`, left click, right click menu, Exit.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public static void MenuModel_ReflectsState()
{
    var items = MenuModel.Build(new AppState { KillSwitchOn = true, ProxyConfigured = false });
    Assert.Equal("Kill switch", items.First(i => i.Action == MenuAction.ToggleKillSwitch).Text);
    Assert.True(items.First(i => i.Action == MenuAction.ToggleKillSwitch).Checked);
    Assert.True(!items.First(i => i.Action == MenuAction.ToggleProxy).Enabled);
}

[Test] public static void AppPaths_DevNames()
{
    var p = new AppPaths(@"C:\Temp\IPTrayNext");
    Assert.Equal(@"C:\Temp\IPTrayNext\settings.json", p.SettingsPath);
    Assert.Equal(@"C:\Temp\IPTrayNext\flags", p.FlagsDir);
    Assert.Equal(@"C:\Temp\IPTrayNext\geo\ru.zone", p.GeoPath);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cmd /c test.bat` — Expected: FAIL, types not found.

- [ ] **Step 3: Implement tray shell, menu, paths, icon**

`AppPaths.Default` uses `%LOCALAPPDATA%\IPTrayNext`. Menu is a borderless popup form: `Surface`, radius 10, shadow, 4 px padding, 30 px items, 13 px text, 16 px mark column, Lucide check in `Accent`, hover `Surface2`, separators `Line`; arrow keys, Enter, Esc, click-outside. `AppContext` creates `NotifyIcon` with `Theme.AppIcon()` (graphite tile + accent globe), tooltip `IP Tray Next`; left click currently does nothing visible; right click opens menu; `Exit` disposes icon and exits. `make-icon.ps1` draws `app.ico` sizes 16/20/24/32/48/256 with a `Surface2` rounded tile and accent globe; `build.bat` runs it if `app.ico` is missing and passes `/win32icon:app.ico`.

- [ ] **Step 4: Run tests and the app**

Run: `cmd /c test.bat` — Expected: PASS.
Run: `IPTrayNext.exe` — Expected: tray icon visible; right-click opens dark menu with correct items; Exit closes; no console window.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat: add tray shell, custom menu, paths and app icon"
```

---

### Task 4: Settings, logging, single instance

**Files:**
- Create: `src/System/Settings.cs`, `src/System/Log.cs`, `src/System/SingleInstance.cs`, `tests/Tests.cs`
- Modify: `src/Program.cs`

**Interfaces:**
- Consumes: `AppPaths`.
- Produces: `AppSettings { bool KillSwitch; ProxySettings Proxy; TimeZoneSettings Timezone; SystemProxyBackup SystemProxyBackup; bool SystemProxyOwned; }`; `ProxySettings { bool Enabled; string Type; string Host; int Port; string Username; string PasswordEnc; int LocalPort; bool IgnoreRu; }`; `TimeZoneSettings { bool Enabled; string Backup; string BackupIana; string Applied; bool Owned; }`; `SystemProxyBackup { int ProxyEnable; string ProxyServer; string ProxyOverride; string AutoConfigUrl; }`.
- Produces: `SettingsStore.Load(string path) -> AppSettings`, `SettingsStore.Save(string path, AppSettings settings)`, `SettingsStore.LastError`, `SettingsStore.ImportLegacy(string oldPath) -> AppSettings` (imports proxy fields and `PasswordEnc`, but forces `KillSwitch=false`, `Proxy.Enabled=false`, `Timezone.Enabled=false`, `SystemProxyOwned=false`).
- Produces: `Log.Init(string path, int maxBytes = 200000, int backups = 1)`, `Log.Error(string message, Exception ex = null)`.
- Produces: `SingleInstance.Acquire(string name) -> IDisposable`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public static void Settings_Roundtrip()
{
    string path = Path.Combine(Path.GetTempPath(), "iptray-settings-test.json");
    var s = new AppSettings { KillSwitch = true };
    s.Proxy.Host = "127.0.0.1"; s.Proxy.Port = 1080; s.Proxy.LocalPort = 18080;
    SettingsStore.Save(path, s);
    var loaded = SettingsStore.Load(path);
    Assert.True(loaded.KillSwitch);
    Assert.Equal("127.0.0.1", loaded.Proxy.Host);
    Assert.Equal(18080, loaded.Proxy.LocalPort);
    Assert.True(!File.Exists(path + ".tmp"));
}

[Test] public static void Settings_ReadsOldFormat()
{
    string path = Path.Combine(Path.GetTempPath(), "iptray-old-test.json");
    File.WriteAllText(path, "{\"kill_switch\": true}");
    var loaded = SettingsStore.Load(path);
    Assert.True(loaded.KillSwitch);
    Assert.Equal(18080, loaded.Proxy.LocalPort);
}

[Test] public static void Settings_CorruptFile_ReturnsDefaults()
{
    string path = Path.Combine(Path.GetTempPath(), "iptray-corrupt-test.json");
    File.WriteAllText(path, "{not json");
    var loaded = SettingsStore.Load(path);
    Assert.True(!loaded.KillSwitch);
}

[Test] public static void Log_Rotates()
{
    string path = Path.Combine(Path.GetTempPath(), "iptray-log-test.log");
    if (File.Exists(path)) File.Delete(path);
    if (File.Exists(path + ".1")) File.Delete(path + ".1");
    Log.Init(path, 100, 1);
    Log.Error(new string('x', 80));
    Log.Error(new string('y', 80));
    Assert.True(File.Exists(path + ".1"));
}

[Test] public static void Settings_ImportLegacy_DisablesDangerous()
{
    string path = Path.Combine(Path.GetTempPath(), "iptray-legacy-test.json");
    var old = new AppSettings { KillSwitch = true };
    old.Proxy.Host = "example.com"; old.Proxy.Port = 1080; old.Proxy.Enabled = true;
    old.Timezone.Enabled = true;
    SettingsStore.Save(path, old);
    var imported = SettingsStore.ImportLegacy(path);
    Assert.True(!imported.KillSwitch);
    Assert.True(!imported.Proxy.Enabled);
    Assert.True(!imported.Timezone.Enabled);
    Assert.Equal("example.com", imported.Proxy.Host);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cmd /c test.bat` — Expected: FAIL, settings/log types not found.

- [ ] **Step 3: Implement**

Use `JavaScriptSerializer` with snake_case DTOs or a custom converter; accept both `kill_switch` and `KillSwitch`. Save via `.tmp` + `File.Replace`/`File.Move`. `Load` never throws: corrupt file → defaults + `LastError`. `ImportLegacy` loads the old file, copies proxy fields and `PasswordEnc`, and forces the three dangerous flags off. On first run, `Program` calls it when `%LOCALAPPDATA%\IPTrayNext\settings.json` is missing and the old `%LOCALAPPDATA%\IPTray\settings.json` exists, saves the imported file and logs that dangerous functions are off. `Log` writes `yyyy-MM-dd HH:mm:ss ERROR message` under a lock, rotates when size exceeds `maxBytes`. `SingleInstance` uses a named `Mutex`; `Program` acquires `IPTrayNext_SingleInstance` before creating the context and exits quietly if busy.

- [ ] **Step 4: Run tests and app twice**

Run: `cmd /c test.bat` — Expected: PASS.
Run: `IPTrayNext.exe`, then `IPTrayNext.exe` again — Expected: one tray icon, second process exits.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat: add settings, rotating log and single instance"
```

---

### Task 5: Network layer — IP, flags, ping, RU list, watcher

**Files:**
- Create: `src/Net/IpClient.cs`, `src/Net/FlagCache.cs`, `src/Net/Ping.cs`, `src/Net/GeoList.cs`, `src/Net/NetworkWatcher.cs`, `tests/Tests.cs`
- Modify: `src/Net/IpInfo.cs` (already created in Task 3; add nothing or doc comment)

**Interfaces:**
- Consumes: `AppPaths`, `IpInfo`.
- Produces: `IpClient.Parse(string json) -> IpInfo`; `IpClient.Fetch(string proxyUrl = null, int timeoutMs = 5000) -> IpInfo`; `GeoException`.
- Produces: `FlagCache.ValidCode(string code) -> bool`, `FlagCache.PathFor(string dir, string code) -> string`, `FlagCache.Fetch(string code, string dir, string proxyUrl = null, int timeoutMs = 5000) -> string`, `FlagCache.LoadIcon(string path, int size) -> Icon`.
- Produces: `Ping.Parse(string output) -> double?`, `Ping.Measure() -> double?`.
- Produces: `GeoList.Parse(string text)`, `bool Contains(IPAddress ip)`, `GeoList.Load(string path)`, `void Save(string path)`, `static bool IsStale(string path, TimeSpan maxAge)`.
- Produces: `NetworkWatcher` with `event EventHandler Changed`, `Start()`, `Stop()`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public static void IpClient_Parse_RejectsMissingIp()
{
    Assert.Throws<GeoException>(() => IpClient.Parse("{\"success\":true}"));
}

[Test] public static void IpClient_Parse_ReadsTimezone()
{
    var info = IpClient.Parse("{\"success\":true,\"ip\":\"1.2.3.4\",\"country\":\"США\",\"country_code\":\"us\",\"city\":\"Нью-Йорк\",\"timezone\":{\"id\":\"America/New_York\",\"offset\":-18000}}");
    Assert.Equal("1.2.3.4", info.Ip);
    Assert.Equal("US", info.CountryCode);
    Assert.Equal("America/New_York", info.TimeZone);
    Assert.Equal(-18000, info.TimeZoneOffset);
}

[Test] public static void Ping_ParsesRussianAndEnglish()
{
    Assert.Equal(24.0, Ping.Parse("Ответ от 1.1.1.1: время=24мс"));
    Assert.Equal(1.0, Ping.Parse("Reply from 1.1.1.1: time<1ms"));
    Assert.Equal(null, Ping.Parse("Превышен интервал ожидания"));
}

[Test] public static void GeoList_ContainsV4AndV6()
{
    var geo = GeoList.Parse("5.8.0.0/16\n2a00:1fa0::/32\n");
    Assert.True(geo.Contains(IPAddress.Parse("5.8.1.1")));
    Assert.True(!geo.Contains(IPAddress.Parse("8.8.8.8")));
    Assert.True(geo.Contains(IPAddress.Parse("2a00:1fa0::1")));
}

[Test] public static void FlagCache_ValidCode()
{
    Assert.True(FlagCache.ValidCode("gb"));
    Assert.True(!FlagCache.ValidCode("g"));
    Assert.True(!FlagCache.ValidCode("../x"));
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cmd /c test.bat` — Expected: FAIL.

- [ ] **Step 3: Implement**

`IpClient.Fetch` uses `HttpWebRequest`/`WebClient` with `AllowAutoRedirect=false`, `User-Agent: IPTray/1.0`, 5 s timeout, optional `WebProxy`; any 3xx, non-200, timeout or invalid JSON → `GeoException`. Parse with `JavaScriptSerializer`; `success != true` or missing `ip` → error; `country_code` uppercased; `timezone.id` and `timezone.offset` optional. `FlagCache` accepts `[A-Za-z]{2}`, caches `{code}.png` atomically, downloads `https://flagcdn.com/w80/{code}.png`, returns null on any error; `LoadIcon` resizes with high-quality bicubic. `Ping` runs `%SystemRoot%\System32\ping.exe -n 4 -w 1000 1.1.1.1` with `CreateNoWindow`, OEM decoding, regex `(?:time|время)\s*([=<])\s*(\d+(?:[.,]\d+)?)\s*(?:ms|мс)`, `<` = 1.0, average. `GeoList` parses CIDR lines (ignore comments/blank), merges ranges, binary search; `Save` atomic; `IsStale` 24 h. `NetworkWatcher` hooks `NetworkChange.NetworkAddressChanged` and `NetworkAvailabilityChanged`, debounces 500 ms, plus a 5 s fallback timer comparing a fingerprint.

- [ ] **Step 4: Run tests and real fetch**

Run: `cmd /c test.bat` — Expected: PASS.
Run: `IPTrayNext.exe --net-demo` (temporary debug switch) — Expected: prints current IP, ping and flag path; no secrets.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat: add IP, flag, ping, RU geo and network watcher"
```

---

### Task 6: Panel UI with states and demo data

**Files:**
- Create: `src/UI/PanelText.cs`, `src/UI/PanelForm.cs`, `src/Program.cs` (add `--panel-demo`)
- Modify: `src/AppState.cs` (add UI-only fields if missing)
- Test: `tests/Tests.cs`

**Interfaces:**
- Consumes: Tokens, Theme, Motion, controls, `AppState`.
- Produces: `enum Tone { Neutral, Success, Warning, Danger, Accent }`; `ProxyView { bool Configured; bool Enabled; bool Running; bool Blocked; string Error; int LocalPort; }`; `PanelTextResult { string Text; Tone Tone; }`; `ZoneText { string Ip; string Real; }`; `PanelText.Ping(double? ms) -> PanelTextResult`; `PanelText.Proxy(ProxyView v) -> PanelTextResult`; `PanelText.Zone(string iana, int? offset, DateTime nowUtc, string realIana) -> ZoneText`; `PanelText.ErrorState() -> PanelTextResult`.
- Produces: `PanelForm.ShowPanel()`, `HidePanel()`, `Update(AppState state)`, `event Action ToggleKillSwitch`, `event Action ToggleProxy`, `event Action OpenProxy`, `event Action ToggleTimezone`, `event Action RefreshPing`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public static void PanelText_Ping_Thresholds()
{
    Assert.Equal("24 мс", PanelText.Ping(24).Text);
    Assert.Equal(Tone.Success, PanelText.Ping(24).Tone);
    Assert.Equal("90 мс", PanelText.Ping(90).Text);
    Assert.Equal(Tone.Warning, PanelText.Ping(90).Tone);
    Assert.Equal("140 мс", PanelText.Ping(140).Text);
    Assert.Equal(Tone.Danger, PanelText.Ping(140).Tone);
    Assert.Equal("нет ответа", PanelText.Ping(null).Text);
    Assert.Equal(Tone.Danger, PanelText.Ping(null).Tone);
}

[Test] public static void PanelText_Proxy_NoTunnel()
{
    var t = PanelText.Proxy(new ProxyView { Configured = true, Enabled = true, Blocked = true, LocalPort = 18080 });
    Assert.Equal("Остановлен: нет туннеля Happ", t.Text);
    Assert.Equal(Tone.Warning, t.Tone);
}

[Test] public static void PanelText_Zone_Formats()
{
    var z = PanelText.Zone("America/Denver", null, DateTime.UtcNow, "Europe/Moscow");
    Assert.True(z.Ip.StartsWith("America/Denver · "));
    Assert.True(z.Real.StartsWith("Europe/Moscow · "));
}

[Test] public static void PanelText_ErrorState()
{
    Assert.Equal("Не удалось получить IP", PanelText.ErrorState().Text);
    Assert.Equal(Tone.Danger, PanelText.ErrorState().Tone);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cmd /c test.bat` — Expected: FAIL.

- [ ] **Step 3: Implement panel**

Panel: 360 px wide, `Bg`, radius 20, border `Line`, DWM shadow, topmost, no taskbar button; 16 px padding. Header caption `ВНЕШНИЙ IP` 11 px uppercase `Ink2`; IP 20/600; location 13 `Ink2`; flag 48×34 rounded 6 with `Line` outline; ping row 13 px with 8 px tone dot. Group captions `ДОСТУП` / `ВРЕМЯ`; cards `Surface` radius 14; rows 52 px with 1 px `Line` divider; titles 15 px, subtitles 12 px `Ink2`; switches right. Proxy subtitle is a text button `Настроить` in `AccentText` when not configured. Time card: switch row plus `IP`/`Машина` values 12 px mono. Bottom full-width secondary `Обновить` with `RefreshCw`. States from spec: loading, error, no tunnel, no admin. Show/hide animation 320 ms fade + 4 px rise; Esc and deactivate hide; Tab focus; `SPI_GETCLIENTAREAANIMATION` respected. Place within `Screen.WorkingArea` bottom-right, 12 px margin. `--panel-demo` fills sample values.

- [ ] **Step 4: Run tests and look at the panel**

Run: `cmd /c test.bat` — Expected: PASS.
Run: `IPTrayNext.exe --panel-demo` — Expected: panel opens; Esc/click-outside close; no clipped text at 100% and 150%; switches animate.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat: add Apricot tray panel with demo states"
```

---

### Task 7: Connect IP, ping, flags and network events to the panel

**Files:**
- Create: `src/Net/IIpClient.cs`, `src/Net/IPingService.cs`, `src/AppController.cs`, `tests/Tests.cs`
- Modify: `src/AppContext.cs`, `src/Program.cs`, `src/UI/PanelForm.cs`

**Interfaces:**
- Consumes: `IpClient`, `Ping`, `FlagCache`, `NetworkWatcher`, `PanelForm`, `AppPaths`.
- Produces: `IIpClient { IpInfo Fetch(string proxyUrl); }`, `IPingService { double? Measure(); }`.
- Produces: `AppController(IIpClient ip, IPingService ping, PanelForm panel, NotifyIcon tray, Func<string> proxyUrl)` with `RefreshAll()`, `RefreshPing()`, `OnNetworkChanged()`, `Start()`; updates tray icon, tooltip and panel; 10-minute IP timer; retry after error 30 s → 10 min.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public static void AppController_RefreshAll_SetsIpAndPing()
{
    var ip = new FakeIpClient(new IpInfo { Ip = "1.2.3.4", Country = "США", CountryCode = "US", City = "Нью-Йорк" });
    var ping = new FakePing(24);
    var c = new AppController(ip, ping, new FakePanel(), new FakeTray(), () => null);
    c.RefreshAll();
    Assert.Equal("1.2.3.4", c.State.Ip.Ip);
    Assert.Equal(24.0, c.State.Ping);
}

[Test] public static void AppController_RefreshPing_DoesNotFetchIp()
{
    var ip = new FakeIpClient(new IpInfo { Ip = "1.2.3.4" });
    var ping = new FakePing(24);
    var c = new AppController(ip, ping, new FakePanel(), new FakeTray(), () => null);
    c.RefreshPing();
    Assert.Equal(1, ping.Calls);
    Assert.Equal(0, ip.Calls);
}

[Test] public static void AppController_IpError_KeepsRetryState()
{
    var ip = new FakeIpClient(new GeoException("нет сети"));
    var c = new AppController(ip, new FakePing(null), new FakePanel(), new FakeTray(), () => null);
    c.RefreshAll();
    Assert.True(c.State.IpError != null);
    Assert.True(c.State.Ping == null);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cmd /c test.bat` — Expected: FAIL.

- [ ] **Step 3: Implement controller and wiring**

`AppController` runs IP and ping in parallel on background threads, marshals to UI via `Control.BeginInvoke`; `RefreshAll` sets loading, fetches both; `RefreshPing` only ping; IP success updates `State.Ip` and calls `FlagCache.Fetch`, then `tray.Icon = FlagCache.LoadIcon(...)` and tooltip `IP Tray Next · {ip}`; failure sets `IpError` and globe icon. `NetworkWatcher.Changed` triggers IP refresh. Tray left click shows/hides panel; panel events call `RefreshPing` or placeholders for kill switch/proxy/timezone until later tasks. On first open, `RefreshAll`; panel timer ticks zones once per second.

- [ ] **Step 4: Run tests and real app**

Run: `cmd /c test.bat` — Expected: PASS.
Run: `IPTrayNext.exe` — Expected: left click shows real IP, flag and ping; switching VPN/network updates within seconds; no network shows error + retry; tray flag changes.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat: wire IP, flags, ping and network changes into panel"
```

---

### Task 8: WFP kill switch

**Files:**
- Create: `src/Security/Wfp.cs`, `src/Security/KillSwitch.cs`, `src/Security/Adapters.cs`, `src/Security/Admin.cs`, `tests/Tests.cs`
- Modify: `src/AppContext.cs`, `src/AppController.cs`, `src/Program.cs` (`--killswitch-selftest`)

**Interfaces:**
- Consumes: Settings, Log.
- Produces: `WfpLayout.FilterSize`, `ConditionSize`, `ActionSize`, `SubLayerSize`, `SessionSize` (`Marshal.SizeOf`).
- Produces: `WfpFilterPlan.Build(ulong tunnelLuid, ulong loopbackLuid, IEnumerable<string> appIds) -> IReadOnlyList<WfpFilterSpec>`; `WfpFilterSpec { int Weight; bool Block; WfpCondition Condition; }`.
- Produces: `IKillSwitchEngine { void Enable(IReadOnlyList<WfpFilterSpec> filters); void Disable(); }`; `KillSwitch(IKillSwitchEngine engine, Func<IReadOnlyList<WfpFilterSpec>> planProvider, Log log)` with `bool IsOn`, `string LastError`, `bool Enable()`, `void Disable()`, `void Refresh()`.
- Produces: `Adapters.TunnelLuid() -> ulong?`, `Adapters.LoopbackLuid() -> ulong`; `Adapters.IsTunnelName(string name, string description) -> bool`.
- Produces: `Admin.IsElevated() -> bool`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public static void Wfp_StructSizes_MatchWindows()
{
    Assert.Equal(200, WfpLayout.FilterSize);
    Assert.Equal(40, WfpLayout.ConditionSize);
    Assert.Equal(20, WfpLayout.ActionSize);
    Assert.Equal(72, WfpLayout.SubLayerSize);
    Assert.Equal(72, WfpLayout.SessionSize);
}

[Test] public static void KillSwitch_EnableFailure_StaysOff()
{
    var ks = new KillSwitch(new ThrowingEngine(), () => new WfpFilterSpec[0], null);
    Assert.True(!ks.Enable());
    Assert.True(!ks.IsOn);
    Assert.True(ks.LastError != null);
}

[Test] public static void Adapters_FindsHappTunnel()
{
    Assert.True(Adapters.IsTunnelName("happ-xray", "Happ Tunnel"));
    Assert.True(!Adapters.IsTunnelName("Wi-Fi", "Intel Wi-Fi"));
}

[Test] public static void WfpPlan_HasBlockAndPermits()
{
    var plan = WfpFilterPlan.Build(100, 1, new[] { @"C:\Happ\happd.exe" });
    Assert.True(plan.Any(f => f.Block && f.Weight == 0x1000));
    Assert.True(plan.Any(f => !f.Block && f.Weight == 0x2000));
    Assert.True(plan.Count >= 4);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cmd /c test.bat` — Expected: FAIL.

- [ ] **Step 3: Port WFP and kill switch**

Use `iptray/wfp.py`, `killswitch.py`, `adapters.py` as the exact blueprint: dynamic session, sublayer GUID weight `0xFFFF`, block-all weight `0x1000`, permits `0x2000` for tunnel LUID, loopback, app IDs, DNS/DHCP via svchost; `FwpmGetAppIdFromFileName0`; refresh only when tunnel/loopback LUID changes; fail-open by closing the engine. `KillSwitch.Enable` builds the plan, calls the engine, only then sets `IsOn=true`; any failure closes a partial engine and keeps `IsOn=false`. `Refresh` builds a new engine; on failure keeps the old one. `Adapters` uses `GetAdaptersAddresses` (IfType 53/131 and `happ` in name/description) and finds loopback. `--killswitch-selftest` in the admin build runs: find tunnel, enable, verify a normal request works, verify a request bound to the physical adapter is blocked, disable, verify direct works; exit 0 on success.

- [ ] **Step 4: Run tests and the admin self-test**

Run: `cmd /c test.bat` — Expected: PASS.
Run: `cmd /c build-admin.bat`, then `IPTrayNext-admin.exe --killswitch-selftest` from an elevated terminal — Expected: all checks pass, exit 0; network works after disable.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat: port WFP kill switch with self-test"
```

---

### Task 9: Proxy config, DPAPI and system proxy

**Files:**
- Create: `src/Proxy/ProxyConfig.cs`, `src/Security/Dpapi.cs`, `src/Proxy/SystemProxy.cs`, `tests/Tests.cs`

**Interfaces:**
- Consumes: Settings, Log.
- Produces: `ProxyConfig { bool Enabled; string Type; string Host; int Port; string Username; string Password; int LocalPort; bool IgnoreRu; }`; `ProxyConfig.Parse(string text) -> ProxyConfig`; `ProxyConfig.Validate() -> List<string>`; `ProxyConfig.IsConfigured()`; `ProxyConfig.HttpUrl()`; `ProxyConfig.FromSettings(ProxySettings s) -> ProxyConfig` (decrypts `PasswordEnc`); `ProxyConfig.ToSettings() -> ProxySettings` (encrypts password, keeps `PasswordEnc` empty on failure and logs).
- Produces: `Dpapi.Protect(string) -> string`, `Dpapi.Unprotect(string) -> string`.
- Produces: `IRegistryStore { object Read(string name); void Write(string name, object value); void Delete(string name); }`; `SystemProxy(IRegistryStore store)` with `bool Apply(int port)`, `void Restore()`, `void Recover()`, `SystemProxyBackup Backup`, `bool Owned`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public static void Proxy_Parse_UserPassAtHost()
{
    var p = ProxyConfig.Parse("user:pass@example.com:1080");
    Assert.Equal("socks5", p.Type);
    Assert.Equal("example.com", p.Host);
    Assert.Equal(1080, p.Port);
    Assert.Equal("user", p.Username);
    Assert.Equal("pass", p.Password);
}

[Test] public static void Proxy_Parse_RejectsBadPort()
{
    Assert.Throws<FormatException>(() => ProxyConfig.Parse("host:70000"));
}

[Test] public static void Dpapi_Roundtrip()
{
    string enc = Dpapi.Protect("secret");
    Assert.Equal("secret", Dpapi.Unprotect(enc));
}

[Test] public static void SystemProxy_ApplyAndRestore()
{
    var store = new FakeRegistryStore();
    var sp = new SystemProxy(store);
    Assert.True(sp.Apply(18080));
    Assert.Equal(1, store.Read("ProxyEnable"));
    Assert.Equal("127.0.0.1:18080", store.Read("ProxyServer"));
    sp.Restore();
    Assert.Equal(0, store.Read("ProxyEnable"));
}

[Test] public static void SystemProxy_DoesNotClobberUserChanges()
{
    var store = new FakeRegistryStore();
    var sp = new SystemProxy(store);
    sp.Apply(18080);
    store.Write("ProxyServer", "other:3128");
    sp.Restore();
    Assert.Equal("other:3128", store.Read("ProxyServer"));
}

[Test] public static void SystemProxy_Recover_RestoresOwned()
{
    var store = new FakeRegistryStore();
    var sp = new SystemProxy(store);
    sp.Apply(18080);
    var next = new SystemProxy(store) { Owned = true, Backup = sp.Backup };
    next.Recover();
    Assert.Equal(0, store.Read("ProxyEnable"));
}

[Test] public static void ProxyConfig_FromSettings_Decrypts()
{
    var settings = new ProxySettings { Host = "example.com", Port = 1080, PasswordEnc = Dpapi.Protect("secret") };
    var cfg = ProxyConfig.FromSettings(settings);
    Assert.Equal("secret", cfg.Password);
    Assert.Equal("example.com", cfg.Host);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cmd /c test.bat` — Expected: FAIL.

- [ ] **Step 3: Implement**

Port `iptray/proxy.py` parsing and validation exactly: schemes socks5/socks5h/socks, http/https; `user:pass@host:port`, `host:port`, `host:port:user:pass`; IPv6 in brackets; percent-decoding; port 1–65535; local port 1–65535; local == upstream only for localhost. DPAPI via `ProtectedData.Protect/Unprotect` (CurrentUser, no entropy), base64. `SystemProxy`: backup `ProxyEnable`, `ProxyServer`, `ProxyOverride`, `AutoConfigURL`; apply `127.0.0.1:{port}`, override `127.0.0.1;localhost;<local>`, delete AutoConfigURL; call `InternetSetOptionW(39/37)`; restore only if current values still equal ours; `Recover` restores if `Owned` from a previous run.

- [ ] **Step 4: Run tests and verify registry behavior**

Run: `cmd /c test.bat` — Expected: PASS. (Fake registry tests only.)
Manual: with a throwaway port, apply and restore a test system proxy; verify `ProxyEnable` returns to its original value.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat: add proxy config, DPAPI and system proxy"
```

---

### Task 10: Local HTTP proxy bridge

**Files:**
- Create: `src/Proxy/ProxyBridge.cs`, `src/Proxy/Socks5Client.cs`, `src/Proxy/HttpUpstream.cs`, `src/Proxy/RuRouter.cs`, `tests/Tests.cs`

**Interfaces:**
- Consumes: `ProxyConfig`, `GeoList`, `Log`.
- Produces: `ProxyStatus { bool Configured; bool Enabled; bool Running; bool Blocked; string Error; int LocalPort; int Connections; bool GeoLoaded; string GeoNote; }`.
- Produces: `ProxyBridge` with `bool Running`, `int Port`, `int Connections`, `string LastError`, `event EventHandler StatusChanged`, `void Start(ProxyConfig cfg)`, `void Stop()`, `void SetTunnelCheck(Func<bool> check)`, `void SetGeoList(GeoList geo)`, `ProxyStatus Status()`, `static UpstreamTestResult TestUpstream(ProxyConfig cfg, int timeoutMs = 15000)`; `UpstreamTestResult { bool Ok; string Message; }`.
- Produces: `ProxyRequest.Parse(string requestLine, string headers) -> ProxyRequest` with `Method`, `Host`, `Port`, `AbsoluteUri`, `IsConnect`; `Socks5Client.ConnectAndAuthenticate(string host, int port, string user, string pass, int timeoutMs)`; `HttpUpstream.Connect(string host, int port, string user, string pass, int timeoutMs)`; `RuRouter.ShouldBypass(GeoList geo, string host) -> bool`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public static void ProxyRequest_ParsesConnect()
{
    var r = ProxyRequest.Parse("CONNECT example.com:443 HTTP/1.1", "");
    Assert.True(r.IsConnect);
    Assert.Equal("example.com", r.Host);
    Assert.Equal(443, r.Port);
}

[Test] public static void ProxyRequest_ParsesAbsoluteUri()
{
    var r = ProxyRequest.Parse("GET http://example.com/a HTTP/1.1", "");
    Assert.Equal("example.com", r.Host);
    Assert.Equal(80, r.Port);
    Assert.Equal("/a", r.AbsoluteUri);
}

[Test] public static void Socks5_AuthBytes()
{
    var b = Socks5Client.BuildAuth("u", "p");
    Assert.Equal(5, b.Length);
    Assert.Equal(1, b[0]);
    Assert.Equal(1, b[1]);
    Assert.Equal((byte)'u', b[2]);
    Assert.Equal(1, b[3]);
    Assert.Equal((byte)'p', b[4]);
}

[Test] public static void Bridge_RelaysConnectThroughLocalUpstream()
{
    using (var upstream = new EchoUpstream())
    using (var bridge = new ProxyBridge())
    {
        bridge.Start(new ProxyConfig { Type = "http", Host = "127.0.0.1", Port = upstream.Port, LocalPort = 0 });
        var client = new TcpClient("127.0.0.1", bridge.Port);
        var stream = client.GetStream();
        WriteAscii(stream, "CONNECT example.com:443 HTTP/1.1\r\nHost: example.com:443\r\n\r\n");
        Assert.True(ReadAscii(stream).Contains("200"));
        WriteAscii(stream, "ping");
        Assert.Equal("ping", ReadAscii(stream));
    }
}

[Test] public static void Bridge_TunnelGone_Returns502()
{
    using (var upstream = new EchoUpstream())
    using (var bridge = new ProxyBridge())
    {
        bridge.Start(new ProxyConfig { Type = "http", Host = "127.0.0.1", Port = upstream.Port, LocalPort = 0 });
        bridge.SetTunnelCheck(() => false);
        var client = new TcpClient("127.0.0.1", bridge.Port);
        WriteAscii(client.GetStream(), "CONNECT example.com:443 HTTP/1.1\r\nHost: example.com:443\r\n\r\n");
        Assert.True(ReadAscii(client.GetStream()).Contains("502"));
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cmd /c test.bat` — Expected: FAIL.

- [ ] **Step 3: Implement bridge**

Port `iptray/bridge.py`: `TcpListener` on `127.0.0.1:{localPort}` (0 = ephemeral for tests), one thread per client, parse request line + headers (max 32 KB), for CONNECT reply `200 Connection Established`, connect upstream via HTTP CONNECT + Basic auth or SOCKS5 (greeting 05 01 00; auth 01 user/pass; CONNECT 05 01 00 03 host port), then bidirectional relay with 20 s connect timeout only. Plain HTTP: rewrite absolute URI to origin-form, strip `Proxy-*`, set `Connection: close`, relay. Tunnel check before each new upstream when set; if false → 502. GeoList bypass: resolve host locally, if any address in RU list, connect directly; only when `ignore_ru`. Counter `Connections` increments/decrements under lock; `StatusChanged` on start/stop/error. Port busy → `Start` sets `LastError` and `Running=false`. `TestUpstream` opens one connection, sends `CONNECT ipwho.is:443` or an HTTP request, returns human-readable result.

- [ ] **Step 4: Run tests and manual proxy check**

Run: `cmd /c test.bat` — Expected: PASS.
Manual: configure the user's provider in a temporary harness, run `curl -x http://127.0.0.1:18080 https://ipwho.is/` — Expected: proxy exit IP; wrong password → 502; port busy → error.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat: add local HTTP proxy bridge with SOCKS5/HTTP upstream"
```

---

### Task 11: Proxy settings window

**Files:**
- Create: `src/UI/ProxyFormModel.cs`, `src/UI/ProxyForm.cs`, `src/UI/ConfirmDialog.cs`, `tests/Tests.cs`
- Modify: `src/AppContext.cs`, `src/AppController.cs`, `src/UI/PanelForm.cs`

**Interfaces:**
- Consumes: Apricot controls, `ProxyConfig`, `ProxyBridge`, `SystemProxy`, `GeoList`.
- Produces: `ProxyFormModel` with `ProxyConfig Current`, `bool Dirty`, `string[] Errors`, `bool CanSave`, `void SetField(string name, string value)`, `bool TryBuild(out ProxyConfig cfg, out string error)`, `void MarkSaved()`.
- Produces: `ProxyForm` with `event Action<ProxyConfig, bool> SaveRequested` (config, enabled), `event Action<ProxyConfig> TestRequested`, `event Action Closed`, `void ShowStatus(ProxyStatus status)`, `void ShowTestResult(bool ok, string text)`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public static void ProxyFormModel_DirtyTracksFields()
{
    var m = new ProxyFormModel(ProxyConfig.Parse("user:pass@example.com:1080"));
    Assert.True(!m.Dirty);
    m.SetField("host", "other.example.com");
    Assert.True(m.Dirty);
}

[Test] public static void ProxyFormModel_MasterSwitchInvalid_StaysOff()
{
    var m = new ProxyFormModel(new ProxyConfig { LocalPort = 18080 });
    m.SetField("host", "");
    ProxyConfig cfg;
    string error;
    Assert.True(!m.TryBuild(out cfg, out error));
    Assert.True(error.Length > 0);
}

[Test] public static void ProxyFormModel_ValidConfigBuilds()
{
    var m = new ProxyFormModel(new ProxyConfig { LocalPort = 18080 });
    m.SetField("host", "example.com");
    m.SetField("port", "1080");
    ProxyConfig cfg;
    string error;
    Assert.True(m.TryBuild(out cfg, out error));
    Assert.Equal("example.com", cfg.Host);
    Assert.Equal(1080, cfg.Port);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cmd /c test.bat` — Expected: FAIL.

- [ ] **Step 3: Implement window**

480 px wide, frameless, radius 20, DWM shadow, draggable header; title `Прокси` 20/600, subtitle 13 `Ink2`, master switch, close icon button. Cards `Сервер`, `Маршрутизация`, `Локальный вход`; segmented SOCKS5/HTTP (selected `Surface3`, no orange); `Вставить из буфера`; fields with labels above and errors below; password `Показать`/`Скрыть` text button; routing switches instant; local URL mono + copy icon; port field; test row; footer status + `Закрыть` + `Сохранить` (primary). Master switch validates/saves current form before enabling; invalid → switch rolls back and errors show. Save disabled when clean. Closing dirty → `ConfirmDialog` with `Отмена`, `Не сохранять`, `Сохранить`. `ProxyFormModel` handles parsing/validation and dirty state; window only renders. Wire to `ProxyBridge` and `SystemProxy`: enable → validate, save, start bridge, apply system proxy; stop → restore system proxy, stop bridge; status every 500 ms. Panel/menu proxy switches and gear/Настроить open this window.

- [ ] **Step 4: Run tests and look at the window**

Run: `cmd /c test.bat` — Expected: PASS.
Run: `IPTrayNext.exe` → open proxy → Expected: dark cards, no clipped fields, paste/test/save; toggling with invalid fields keeps switch off; close with changes asks.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat: add Apricot proxy settings window and wiring"
```

---

### Task 12: Time zone by IP

**Files:**
- Create: `src/System/TimeZoneController.cs`, `src/System/TzMap.cs`, `tools/gen-tzmap.ps1`, `tests/Tests.cs`
- Modify: `src/AppController.cs`, `src/UI/PanelForm.cs`, `src/UI/ProxyForm.cs`, `src/UI/MenuModel.cs`

**Interfaces:**
- Consumes: Settings, Log.
- Produces: `ITzUtil { string Current(); bool Set(string windowsId); }`; `TimeZoneController(TimeZoneSettings settings, Action save, ITzUtil tz, Func<DateTime> nowUtc)` with `void Recover()`, `void Apply(string iana)`, `void Restore()`, `string RealIana()`, `bool Enabled`.
- Produces: `TzMap.WindowsId(string iana) -> string?`, `TzMap.IanaFor(string windowsId) -> string?`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public static void TzMap_KnownPairs()
{
    Assert.Equal("Mountain Standard Time", TzMap.WindowsId("America/Denver"));
    Assert.Equal("America/Denver", TzMap.IanaFor("Mountain Standard Time"));
    Assert.Equal("Russian Standard Time", TzMap.WindowsId("Europe/Moscow"));
}

[Test] public static void TimeZone_ApplyAndRestore()
{
    var tz = new FakeTzUtil("Russian Standard Time");
    var s = new TimeZoneSettings { Enabled = true };
    var c = new TimeZoneController(s, () => { }, tz, () => DateTime.UtcNow);
    c.Apply("America/Denver");
    Assert.Equal("Mountain Standard Time", tz.CurrentId);
    Assert.True(s.Owned);
    c.Restore();
    Assert.Equal("Russian Standard Time", tz.CurrentId);
    Assert.True(!s.Owned);
}

[Test] public static void TimeZone_DoesNotOverrideUserChange()
{
    var tz = new FakeTzUtil("Russian Standard Time");
    var s = new TimeZoneSettings { Enabled = true };
    var c = new TimeZoneController(s, () => { }, tz, () => DateTime.UtcNow);
    c.Apply("America/Denver");
    tz.CurrentId = "Tokyo Standard Time";
    c.Restore();
    Assert.Equal("Tokyo Standard Time", tz.CurrentId);
}

[Test] public static void TimeZone_Recover_RestoresOwned()
{
    var tz = new FakeTzUtil("Mountain Standard Time");
    var s = new TimeZoneSettings { Enabled = true, Owned = true, Backup = "Russian Standard Time", Applied = "Mountain Standard Time" };
    var c = new TimeZoneController(s, () => { }, tz, () => DateTime.UtcNow);
    c.Recover();
    Assert.Equal("Russian Standard Time", tz.CurrentId);
    Assert.True(!s.Owned);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cmd /c test.bat` — Expected: FAIL.

- [ ] **Step 3: Implement**

Generate `TzMap.cs` once from `iptray/tzmap_data.py` with `tools/gen-tzmap.ps1` (regex parse of `IANA_TO_WINDOWS`/`WINDOWS_TO_IANA`, emit two `Dictionary<string,string>`); run it manually, commit the generated file. Port `iptray/timezone.py`: `Apply(iana)` no-op if disabled/unknown/same; if owned and target == backup → restore; else backup current + reverse IANA, set via `ITzUtil`, save applied/owned. `Restore` only if current == applied; otherwise just clear. `Recover` at startup. `RealIana` = backup IANA when owned, else reverse current. `tzutil /g` and `/s` via hidden process; failures logged, state unchanged. Wire: on new IP apply; menu/panel switches toggle `Enabled` and restore/apply; on exit restore; `PanelText.Zone` updates.

- [ ] **Step 4: Run tests and manual tzutil check**

Run: `cmd /c test.bat` — Expected: PASS.
Manual (admin): enable with a foreign proxy, `tzutil /g` shows the IP zone; disable/exit restores; no change if the user changed the zone manually.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat: add time zone by IP with restore and recovery"
```

---

### Task 13: Autostart task and admin manifests

**Files:**
- Create: `src/System/Autostart.cs`, `tests/Tests.cs`
- Modify: `src/Program.cs`, `src/UI/MenuModel.cs`, `src/AppContext.cs`

**Interfaces:**
- Consumes: `AppPaths`, `Admin`.
- Produces: `ProcessResult { int Code; string Output; }`; `IProcessRunner { ProcessResult Run(string file, string arguments); }`; `Autostart(IProcessRunner runner, string taskName, string exePath)` with `bool IsEnabled()`, `bool Enable()`, `bool Disable()`, `void RefreshPath()`, `static string BuildCreateArgs(string taskName, string exePath)`.
- Produces: `Admin.IsElevated() -> bool` (already from Task 8).

- [ ] **Step 1: Write the failing tests**

```csharp
[Test] public static void Autostart_CreateArgs()
{
    var args = Autostart.BuildCreateArgs("IPTrayNext", @"C:\Apps\IPTrayNext.exe");
    Assert.True(args.Contains("/TN IPTrayNext"));
    Assert.True(args.Contains("/SC ONLOGON"));
    Assert.True(args.Contains("/RL HIGHEST"));
    Assert.True(args.Contains("\"C:\\Apps\\IPTrayNext.exe\" --autostart"));
}

[Test] public static void Autostart_EnableFailure()
{
    var runner = new FakeRunner(1, "denied");
    var a = new Autostart(runner, "IPTrayNext", @"C:\Apps\IPTrayNext.exe");
    Assert.True(!a.Enable());
    Assert.True(!a.IsEnabled());
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cmd /c test.bat` — Expected: FAIL.

- [ ] **Step 3: Implement**

`Autostart` uses `schtasks.exe` hidden, `UseShellExecute=false`, `CreateNoWindow=true`: create `/Create /TN IPTrayNext /TR "\"exe\" --autostart" /SC ONLOGON /RL HIGHEST /F`; query `/Query /TN ...` exit 0 = enabled; delete. `RefreshPath` re-creates if enabled. Menu item `Запускать с Windows` checked by `IsEnabled`, disabled if not admin. `Program` detects admin and passes to `AppController`; non-admin disables kill switch/autostart/timezone switches with warning.

- [ ] **Step 4: Run tests and manual task check**

Run: `cmd /c test.bat` — Expected: PASS.
Manual (admin): enable autostart → `schtasks /Query /TN IPTrayNext`; logoff/logon → app starts without UAC; disable removes task.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat: add scheduled-task autostart and admin manifest"
```

---

### Task 14: App coordinator, startup/exit, full wiring

**Files:**
- Create: `src/AppCoordinator.cs`, `tests/Tests.cs`
- Modify: `src/AppContext.cs`, `src/Program.cs`, `src/AppState.cs`, `src/AppController.cs`

**Interfaces:**
- Consumes: all services.
- Produces: `IKillSwitchService { bool IsOn { get; } bool Available { get; } bool Enable(); void Disable(); void Refresh(); string LastError { get; } }`; `IProxyService { bool Running { get; } bool Start(ProxyConfig cfg); void Stop(); ProxyStatus Status(); }`; `ISystemProxyService { bool Apply(int port); void Restore(); void Recover(); }`; `ITimeZoneService { bool Enabled { get; set; } void Recover(); void Apply(string iana); void Restore(); }`; `IAutostartService { bool IsEnabled(); bool Enable(); bool Disable(); void RefreshPath(); }`.
- Produces: `AppCoordinator(AppSettings settings, Action saveSettings, IIpClient ip, IPingService ping, IKillSwitchService killSwitch, IProxyService proxy, ISystemProxyService systemProxy, ITimeZoneService timezone, IAutostartService autostart, Log log)` with `void Start()`, `void Shutdown()`, `void OnIpUpdated(IpInfo info)`, `void OnNetworkChanged()`, `void OnToggleKillSwitch()`, `void OnToggleProxy()`, `void OnToggleTimezone()`, `bool StartProxy()`, `void StopProxy()`, `bool IsProxyBlocked()`, `AppState State`, `event EventHandler StateChanged`.

- [ ] **Step 1: Write the failing tests**

Define a `Fakes` helper in `tests/Tests.cs`: it holds a `List<string> Calls`, fake implementations of every service interface, and a `Make(bool failProxy = false, bool failKillSwitch = false)` factory that returns an `AppCoordinator` with fakes. Each fake appends its action name (`tz-recover`, `bridge-start`, etc.) to `Calls`.

```csharp
[Test] public static void Coordinator_Startup_RecoversThenStarts()
{
    var calls = new List<string>();
    var c = Fakes.Make(calls);
    c.Start();
    Assert.Equal("tz-recover", calls[0]);
    Assert.Equal("sysproxy-recover", calls[1]);
}

[Test] public static void Coordinator_ProxyEnable_StartsBridgeThenSystemProxy()
{
    var calls = new List<string>();
    var c = Fakes.Make(calls);
    c.StartProxy();
    Assert.Equal("bridge-start", calls[0]);
    Assert.Equal("sysproxy-apply", calls[1]);
}

[Test] public static void Coordinator_ProxyFailure_RollsBack()
{
    var c = Fakes.Make(failProxy: true);
    Assert.True(!c.StartProxy());
    Assert.True(!c.State.ProxyEnabled);
    Assert.True(!c.State.ProxyRunning);
}

[Test] public static void Coordinator_Shutdown_RestoresInOrder()
{
    var calls = new List<string>();
    var c = Fakes.Make(calls);
    c.StartProxy();
    c.Shutdown();
    Assert.True(calls.Contains("sysproxy-restore"));
    Assert.True(calls.IndexOf("sysproxy-restore") < calls.IndexOf("tz-restore"));
}

[Test] public static void Coordinator_KillSwitchFailure_StaysOff()
{
    var c = Fakes.Make(failKillSwitch: true);
    c.OnToggleKillSwitch();
    Assert.True(!c.State.KillSwitchOn);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `cmd /c test.bat` — Expected: FAIL.

- [ ] **Step 3: Implement coordinator and wiring**

`AppCoordinator` owns the state machine: startup order recover timezone → recover system proxy → enable kill switch if saved → start proxy if saved (bridge then system proxy) → start watchers; IP update applies timezone; network change refreshes IP and refreshes WFP; toggles update settings atomically and UI; proxy on: validate config, start bridge, apply system proxy, roll back both on failure; proxy off: restore system proxy then stop bridge; kill switch on: enable; failure keeps off; when kill switch on and no tunnel, stop bridge and restore system proxy with reason `нет туннеля`; when tunnel returns, restart; shutdown: restore system proxy, restore timezone, disable kill switch, stop bridge, save settings, dispose tray. `AppContext` wires panel/menu events to coordinator methods and updates panel/tray on `StateChanged`. `Program` parses `--autostart`, `--gallery`, `--panel-demo`, `--killswitch-selftest` and starts the context.

- [ ] **Step 4: Run tests and end-to-end**

Run: `cmd /c test.bat` — Expected: PASS.
Manual: start with no settings; toggle kill switch (admin) and proxy; restart with both saved; exit restores system proxy/timezone; kill process → next start recovers; panel/menu/tray stay in sync; no map.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat: add app coordinator and full startup/exit wiring"
```

---

### Task 15: Production build, update flow, README, final verification

**Files:**
- Create: `update.bat`, `README.md`, `tests/Tests.cs` (final checks)
- Modify: `build.bat`, `build-admin.bat`, `make-icon.ps1`, `.gitignore`

**Interfaces:**
- Consumes: everything.
- Produces: repeatable `build.bat` / `build-admin.bat` / `update.bat`; README with features, build, data, security, limitations; no-map check.

- [ ] **Step 1: Write the final checks**

```csharp
[Test] public static void NoConnectionMapInSource()
{
    string root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
    var files = Directory.GetFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories);
    foreach (var f in files)
    {
        string text = File.ReadAllText(f);
        Assert.True(!text.Contains("Карта подключения"));
        Assert.True(!text.Contains("ConnectionMap"));
        Assert.True(!text.Contains("MapForm"));
    }
}
```

- [ ] **Step 2: Run tests to verify they fail or pass**

Run: `cmd /c test.bat` — Expected: PASS if no map; FAIL with the offending file if a map remnant exists.

- [ ] **Step 3: Add update flow and README**

`update.bat`: `test.bat` → `build.bat` → kill `IPTrayNext.exe` → backup existing `%LOCALAPPDATA%\Programs\IPTrayNext\IPTrayNext.exe` → copy new exe → start → log to `update.log`; exit non-zero on any failure. `README.md` in Russian: what it is, features (no map), build, test, data paths, safe first run, admin behavior, proxy/security notes, known limitations, no telemetry. `make-icon.ps1` ensures 16/20/24/32/48/256 sizes.

- [ ] **Step 4: Full verification**

Run: `cmd /c test.bat` — Expected: PASS, 0 failed.
Run: `cmd /c build-admin.bat` — Expected: `IPTrayNext-admin.exe` built.
Run: `IPTrayNext-admin.exe --killswitch-selftest` — Expected: exit 0, network restored.
Run: `IPTrayNext.exe --gallery` and `--panel-demo` — Expected: screenshots at 100%, 125%, 150%, 200% look correct; no clipped text, no light controls, no empty holes.
Run: `cmd /c update.bat` — Expected: builds, replaces installed dev copy, starts it; `update.log` ends with `DONE`.
Manual checklist from the spec: IP/flag/ping, error/retry, kill switch, proxy, no-tunnel, timezone, autostart, single instance, no map.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "chore: add update flow, README and final verification"
```

---

## Self-Review Notes

- **Spec coverage:** Tasks 1–15 cover scaffolding, Apricot UI, tray, settings, network, panel, kill switch, proxy config/system proxy/bridge/window, timezone, autostart, coordinator, build/update. The map is explicitly excluded and checked.
- **Type consistency:** `ProxyConfig` fields match between Tasks 9–11 and 14; `AppState` fields consistent between Tasks 3, 6, 7, 14; `MenuAction` names used in Task 3, 13, 14.
- **Review Focus tests:** network error (Task 5/6), kill switch failure (Task 8), tunnel loss (Task 10/14), recovery (Task 9/12/14), dirty proxy form (Task 11).
- **Proportion:** UI tasks specify layout and states, not full drawing code; service tasks specify signatures and key algorithms; test code is limited to assertions that pin behavior.
