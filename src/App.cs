using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace FocusMode;

internal sealed class App : Application
{
    private readonly SettingsStore store = new();
    private readonly Dictionary<string, string> lastDialogues = [];
    private ProgramBlocker blocker = null!;
    private ProcessEvents processEvents = null!;
    private Settings settings = new();
    private Dashboard dashboard = null!;
    private Forms.NotifyIcon tray = null!;
    private DispatcherTimer schedule = null!;
    private WebsiteRulesServer? websiteRules;
    private DesktopWebsiteBlocker? desktopWebsites;
    private DateTime? nextScheduleCheck;
    private OptionsWindow? options;
    private SerinToast? toast;
    private EventWaitHandle? intentionalExit;
    private DetectionMode detection;
    private bool isLocked;
    private bool inConfirmation;
    private bool restartingAsAdministrator;
    private long lastNotice;
    private long lastWebsiteNotice;
    private long lastPermissionNotice;
    private int lastKeptPreset = -1;

    [STAThread]
    public static int Main(string[] args)
    {
        if (BrowserConnection.IsNativeLaunch(args))
        {
            return BrowserConnection.RunNativeHost();
        }

        if (args.Contains(AdminRestart.Argument) && !AdminRestart.WaitForPreviousInstance(args))
        {
            return 1;
        }

        bool recoverExit = args.Contains(ExitWatchdogProtocol.RecoveryArgument);
        bool background = recoverExit || args.Contains("--startup");
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\FocusMode.Show.v1");
        using var recoverSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\FocusMode.RecoverExit.v1");
        using var mutex = new Mutex(true, @"Local\FocusMode.SingleInstance.v1", out bool first);
        if (!first)
        {
            if (recoverExit)
            {
                recoverSignal.Set();
            }
            else if (!background)
            {
                showSignal.Set();
            }
            return 0;
        }

        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var listener = ThreadPool.RegisterWaitForSingleObject(showSignal,
            (_, _) => app.Dispatcher.BeginInvoke(new Action(app.OpenDashboard)), null, Timeout.Infinite, false);
        var recoveryListener = ThreadPool.RegisterWaitForSingleObject(recoverSignal,
            (_, _) => app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(app.RecoverExitConfirmation)),
            null, Timeout.Infinite, false);
        app.SessionEnding += (_, _) => app.intentionalExit?.Set();
        app.Startup += (_, _) => app.Initialize(background, recoverExit);
        try
        {
            return app.Run();
        }
        finally
        {
            listener.Unregister(null);
            recoveryListener.Unregister(null);
            mutex.ReleaseMutex();
        }
    }

    private void Initialize(bool background, bool recoverExit)
    {
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("Theme.xaml", UriKind.Relative) });
        string? loadWarning = null;
        try
        {
            settings = store.Load();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            loadWarning = "저장한 옵션을 읽을 수 없어 기본값으로 열었어요.";
        }
        if (recoverExit && !NeedsExitConfirmation())
        {
            Shutdown();
            return;
        }
        dashboard = new Dashboard(OpenOptions, ChangeLock, () => dashboard.Hide());
        MainWindow = dashboard;
        tray = CreateTray();
        ApplyStartup();
        if (loadWarning is not null)
        {
            Notice("설정 안내", loadWarning);
        }

        blocker = new ProgramBlocker(OnBlocked, OnBlockAccessDenied);
        websiteRules = new WebsiteRulesServer();
        desktopWebsites = new DesktopWebsiteBlocker(Dispatcher, OnWebsiteBlocked);
        processEvents = new ProcessEvents(Dispatcher, blocker.SessionId, OnProcessStarted, OnDetectionMode);
        schedule = new DispatcherTimer();
        schedule.Tick += (_, _) => RefreshSchedule();
        SystemEvents.TimeChanged += OnTimeChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        processEvents.Start();
        RefreshSchedule(announce: false);
        intentionalExit = ExitWatchdog.Start();
        if (intentionalExit is null)
        {
            Notice("종료 복구 안내", "종료 감시 프로그램을 시작할 수 없어요.");
        }
        if (recoverExit)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(RecoverExitConfirmation));
        }
        if (!background)
        {
            OpenDashboard();
        }
    }

    private Forms.NotifyIcon CreateTray()
    {
        using var resource = GetResourceStream(new Uri("Assets/FocusModeTray.ico", UriKind.Relative))!.Stream;
        using var icon = new System.Drawing.Icon(resource);
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("메인 화면 열기", null, (_, _) => OpenDashboard());
        menu.Items.Add("옵션", null, (_, _) => OpenOptions());
        var lockItem = menu.Items.Add("잠금 상태 변경", null, (_, _) => ChangeLock());
        menu.Opening += (_, _) => lockItem.Text = settings.IsLocked(DateTime.Now) ? "잠금 풀기" : "지금 잠그기";
        menu.Items.Add(new Forms.ToolStripSeparator());
        if (!AdminRestart.IsElevated())
        {
            menu.Items.Add("관리자 권한으로 다시 시작", null, (_, _) => RestartAsAdministrator());
        }
        menu.Items.Add("종료", null, (_, _) => RequestExit());
        var result = new Forms.NotifyIcon
        {
            Text = Ui.AppTitle,
            Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize),
            ContextMenuStrip = menu,
            Visible = true,
        };
        result.DoubleClick += (_, _) => OpenDashboard();
        return result;
    }

    private void OpenDashboard()
    {
        if (dashboard is null || inConfirmation || restartingAsAdministrator)
        {
            return;
        }
        if (options is not null)
        {
            options.Activate();
            return;
        }
        RefreshSchedule();
        dashboard.Show();
        dashboard.Activate();
    }

    private void OpenOptions()
    {
        if (inConfirmation || restartingAsAdministrator)
        {
            return;
        }
        if (options is not null)
        {
            options.Activate();
            return;
        }

        OpenDashboard();
        options = new OptionsWindow(settings, SaveOptions, detection,
            (heading, message, owner, kind) => Notice(heading, message, owner, kind)) { Owner = dashboard };
        try
        {
            options.ShowDialog();
        }
        finally
        {
            options = null;
        }
    }

    private bool SaveOptions(Settings updated)
    {
        bool waitsChanged = !settings.WaitSeconds.SequenceEqual(updated.WaitSeconds);
        bool targetsRemoved = settings.HasRemovedTargets(updated.Programs, updated.Websites);
        if (waitsChanged || targetsRemoved)
        {
            string heading = (waitsChanged, targetsRemoved) switch
            {
                (true, true) => "목록 및 대기 시간 변경",
                (true, false) => "해제 대기 시간 변경",
                _ => "차단 항목 삭제 대기",
            };
            if (!Confirm(heading, waitsChanged ? "변경하고 저장" : "삭제하고 저장"))
            {
                return false;
            }
        }

        store.Save(updated);
        settings = updated;
        ApplyStartup();
        RefreshSchedule();
        return true;
    }

    private void ApplyStartup()
    {
        try
        {
            FocusMode.Startup.Apply(settings.StartAtLogin);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException or InvalidOperationException)
        {
            Notice("자동 시작 안내", "Windows 자동 시작 설정을 적용할 수 없어요.");
        }
    }

    private void RefreshSchedule(bool announce = true)
    {
        schedule.Stop();
        DateTime now = DateTime.Now;
        bool locked = settings.IsLocked(now);
        bool changed = isLocked != locked;
        isLocked = locked;
        dashboard.Update(settings, now);
        if (announce && changed)
        {
            if (locked)
            {
                Voice("잠금 시작", settings.Dialogues.Locked, "", SerinNoticeKind.LockStarted);
            }
            else
            {
                Voice("잠금 해제", settings.Dialogues.Unlocked, "", SerinNoticeKind.LockEnded);
            }
        }

        string[] programs = settings.ActivePrograms(now);
        blocker.Configure(programs, programs.Length != 0);
        string[] websites = settings.ActiveWebsites(now);
        desktopWebsites?.Configure(settings.UseBrowserExtension ? [] : websites);
        websiteRules?.Publish(settings.UseBrowserExtension ? websites : []);

        nextScheduleCheck = settings.NextScheduleCheck(now);
        if (nextScheduleCheck is { } next)
        {
            TimeSpan delay = next.ToUniversalTime() - DateTime.UtcNow;
            schedule.Interval = delay > TimeSpan.Zero ? delay : TimeSpan.FromMilliseconds(1);
            schedule.Start();
        }
    }

    private void OnProcessStarted(int pid, string? name)
    {
        if (nextScheduleCheck <= DateTime.Now)
        {
            RefreshSchedule();
        }
        blocker.OnStarted(pid, name);
    }

    private void OnDetectionMode(DetectionMode value)
    {
        detection = value;
        options?.SetDetectionMode(value);
        if (value == DetectionMode.Unavailable)
        {
            Notice("감지 안내", "Windows가 실행 이벤트를 보내지 않아 새 앱을 감지할 수 없어요.");
        }
    }

    private void OnTimeChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => RefreshSchedule());

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            Dispatcher.BeginInvoke(() => RefreshSchedule());
        }
    }

    private void OnBlocked(string name)
    {
        if (!inConfirmation && (lastNotice == 0 || Stopwatch.GetElapsedTime(lastNotice).TotalSeconds >= 8))
        {
            lastNotice = Stopwatch.GetTimestamp();
            Voice("앱 차단", settings.Dialogues.Blocked, name, SerinNoticeKind.Blocked);
        }
    }

    private void OnWebsiteBlocked(string domain)
    {
        if (!inConfirmation && (lastWebsiteNotice == 0 || Stopwatch.GetElapsedTime(lastWebsiteNotice).TotalSeconds >= 8))
        {
            lastWebsiteNotice = Stopwatch.GetTimestamp();
            Voice("사이트 차단", settings.Dialogues.Blocked, domain, SerinNoticeKind.Blocked);
        }
    }

    private void OnBlockAccessDenied(string name)
    {
        if (inConfirmation || (lastPermissionNotice != 0 &&
            Stopwatch.GetElapsedTime(lastPermissionNotice).TotalSeconds < 8))
        {
            return;
        }

        lastPermissionNotice = Stopwatch.GetTimestamp();
        string message = AdminRestart.IsElevated()
            ? $"Windows가 {name}의 종료를 거부했어요."
            : $"{name}을 끝낼 권한이 없어요. 트레이에서 ‘관리자 권한으로 다시 시작’을 선택해 주세요.";
        Notice("앱 차단 권한", message, kind: SerinNoticeKind.Blocked);
    }

    private async void RestartAsAdministrator()
    {
        if (inConfirmation || options is not null || restartingAsAdministrator)
        {
            return;
        }

        restartingAsAdministrator = true;
        try
        {
            if (await AdminRestart.RequestAsync())
            {
                dashboard.AllowClose = true;
                Shutdown();
            }
            else
            {
                Notice("관리자 권한 안내", "현재 Windows 계정에서 관리자 권한으로 다시 시작할 수 없어요.");
            }
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            // The user cancelled the Windows approval dialog.
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Notice("관리자 권한 안내", "관리자 권한으로 다시 시작할 수 없어요.");
        }
        finally
        {
            restartingAsAdministrator = false;
        }
    }

    private void Voice(string heading, string lines, string app, SerinNoticeKind kind)
    {
        if (inConfirmation || !settings.Dialogues.Enabled)
        {
            return;
        }

        DateTime now = DateTime.Now;
        string time = settings.ManualLock ? "직접 해제할 때"
            : (isLocked ? settings.CurrentLockEnd(now) ?? now : now).ToString("HH:mm");
        lastDialogues.TryGetValue(heading, out string? previous);
        if (DialogueSettings.Pick(lines, app, time, previous) is { } message)
        {
            lastDialogues[heading] = message;
            Notice(heading, message, kind: kind);
        }
    }

    private void RewardKeptLock()
    {
        if (!settings.Dialogues.Enabled || !settings.IsLocked(DateTime.Now))
        {
            return;
        }

        string[] lines = settings.Dialogues.Kept;
        int[] available = Enumerable.Range(0, lines.Length).Where(i => !string.IsNullOrWhiteSpace(lines[i])).ToArray();
        if (available.Length == 0)
        {
            return;
        }
        if (available.Length > 1)
        {
            available = available.Where(i => i != lastKeptPreset).ToArray();
        }
        lastKeptPreset = available[Random.Shared.Next(available.Length)];
        if (DialogueSettings.Pick(lines[lastKeptPreset]) is { } message)
        {
            Notice("잠금 유지", message, kind: SerinNoticeKind.LockKept, sceneIndex: lastKeptPreset);
        }
    }

    private void ChangeLock()
    {
        if (inConfirmation || options is not null || restartingAsAdministrator)
        {
            return;
        }

        bool locked = settings.IsLocked(DateTime.Now);
        if (locked && !Confirm("잠금 해제 대기", "지금 잠금 풀기", chooseUnlockPreset: true))
        {
            return;
        }

        bool wasManual = settings.ManualLock;
        DateTime? previousException = settings.ScheduleExceptionUntil;
        List<SchedulePause> previousPauses = settings.PausedSchedules;
        settings.ManualLock = !locked;
        if (locked)
        {
            settings.PauseCurrentSchedules(DateTime.Now);
        }
        else
        {
            settings.ScheduleExceptionUntil = null;
            settings.PausedSchedules = [];
        }
        try
        {
            store.Save(settings);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            settings.ManualLock = wasManual;
            settings.ScheduleExceptionUntil = previousException;
            settings.PausedSchedules = previousPauses;
            Notice("잠금 안내", "잠금 상태를 저장할 수 없어요.");
        }
        RefreshSchedule();
    }

    private bool Confirm(string heading, string finalAction, bool chooseUnlockPreset = false)
    {
        inConfirmation = true;
        toast?.Close();
        var covers = new List<Window>();
        bool confirmed;
        bool keptLock;
        try
        {
            Window owner = options is not null ? options : dashboard;
            var screen = owner.IsVisible
                ? Forms.Screen.FromHandle(new WindowInteropHelper(owner).Handle)
                : Forms.Screen.PrimaryScreen ?? Forms.Screen.AllScreens[0];
            foreach (var other in Forms.Screen.AllScreens)
            {
                if (other.DeviceName != screen.DeviceName)
                {
                    Window cover = CountdownWindow.CreateBackgroundCover(other.Bounds);
                    covers.Add(cover);
                    cover.Show();
                }
            }

            DialogueSettings dialogue = settings.Dialogues;
            bool stretchPreset = chooseUnlockPreset && dialogue.PickStretchPreset();
            var confirmation = new CountdownWindow(settings.WaitSeconds, screen.Bounds, heading, finalAction,
                stretchPreset ? dialogue.GetStretchStages() : dialogue.Stages, stretchPreset);
            if (owner.IsVisible)
            {
                confirmation.Owner = owner;
            }
            else
            {
                confirmation.ShowInTaskbar = true;
            }
            confirmed = confirmation.ShowDialog() == true;
            keptLock = confirmation.KeptLock;
        }
        finally
        {
            foreach (Window cover in covers)
            {
                cover.Close();
            }
            inConfirmation = false;
        }
        if (keptLock)
        {
            RewardKeptLock();
        }
        return confirmed;
    }

    private bool NeedsExitConfirmation() => settings.IsLocked(DateTime.Now) && settings.HasTargets;

    private void RecoverExitConfirmation()
    {
        if (dashboard is not null && NeedsExitConfirmation())
        {
            RequestExit();
        }
    }

    private void RequestExit()
    {
        if (inConfirmation || options is not null || restartingAsAdministrator)
        {
            return;
        }
        if (NeedsExitConfirmation() && !Confirm("종료 확인 대기", "프로그램 종료"))
        {
            return;
        }
        dashboard.AllowClose = true;
        Shutdown();
    }

    private void Notice(string heading, string message, Window? previewOwner = null, SerinNoticeKind? kind = null,
        int? sceneIndex = null)
    {
        if (inConfirmation)
        {
            return;
        }

        toast?.Close();
        var popup = new SerinToast(heading, message, kind, sceneIndex);
        if (previewOwner is not null)
        {
            popup.Owner = previewOwner;
        }
        toast = popup;
        popup.Closed += (_, _) =>
        {
            if (toast == popup)
            {
                toast = null;
            }
        };
        popup.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        intentionalExit?.Set();
        intentionalExit?.Dispose();
        intentionalExit = null;
        SystemEvents.TimeChanged -= OnTimeChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        schedule?.Stop();
        processEvents?.Dispose();
        desktopWebsites?.Dispose();
        websiteRules?.Dispose();
        blocker?.SetLocked(false);
        if (tray is not null)
        {
            tray.Visible = false;
            var icon = tray.Icon;
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
            icon?.Dispose();
        }
        base.OnExit(e);
    }
}
