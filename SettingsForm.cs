using DisplayedAppSwitcher.Services;
using System.ComponentModel;
using System.Diagnostics;
using System.Security.Policy;
using System.Text.Json.Nodes;
using Windows.Win32;
using System;
using System.Management;


namespace DisplayedAppSwitcher;
public partial class SettingsForm : Form {

  public SettingsForm() {
    // Initialize settings first
    SettingsManager.InitializeSettings();
    
    InitializeComponent();
    switchers.Add(AppType.JWLibrary, new JWLibrarySwitcher());
    switchers.Add(AppType.Zoom, zoomSwitcher);
    InitializeTrayIcon();
    StartZoomSecondaryWindowWatcher();
    StartJWLibraryMinimizeWatcher();
    ScheduleCheckForUpdates();
  }

  private readonly Dictionary<AppType, ISwitcher> switchers = new();
  private readonly ZoomWorkspaceSwitcher zoomSwitcher = new();

  protected override void WndProc(ref Message m) {
    if (m.Msg == Win32Constants.WM_HOTKEY) {
      int id = m.WParam.ToInt32();
      switch (id) {
        case HotKeys.switchHotKeyId:
          DoSwitch(null, EventArgs.Empty);
          break;
        case HotKeys.oneHotKeyId:
        case HotKeys.oneHotKeySubId:
          BringToTop(AppType.JWLibrary);
          break;
        case HotKeys.secondHotKeyId:
        case HotKeys.secondHotKeySubId:
          BringToTop(AppType.Zoom);
          break;
      }
    }
    base.WndProc(ref m);
  }

  protected override void OnLoad(EventArgs e) {
    Visible = false;
    ShowInTaskbar = false;
    HotKeys.Register(Handle);
    base.OnLoad(e);

    // Show tips window if needed (new version or first run)
    ShowTipsIfNeeded();
  }

  private void ShowTipsIfNeeded() {
    if (SettingsManager.ShouldShowTips()) {
      // Use BeginInvoke to show the form after the main form is fully loaded
      BeginInvoke(new Action(() => {
        using var tipsForm = new TipsForm();
        tipsForm.ShowDialog();
      }));
    }
  }

  protected override void OnDeactivate(EventArgs e) {
    base.OnDeactivate(e);
  }

  protected override void OnClosing(CancelEventArgs e) {
    UnscheduleCheckUpdates();
    zoomSecondaryWindowWatcher?.Dispose();
    zoomSecondaryWindowWatcher = null;
    jwLibraryMinimizeWatcher?.Dispose();
    jwLibraryMinimizeWatcher = null;
    autoRestoreRetryTimer?.Dispose();
    autoRestoreRetryTimer = null;
    HotKeys.Unresister(Handle);
    base.OnClosing(e);
  }

  TrayIcon? icon;

  void InitializeTrayIcon() {
    icon = new TrayIcon();
    icon.ExitClick += (_, _) => {
      icon.Dispose();
      OnClosing(new CancelEventArgs());
      Application.Exit();
    };
    icon.SwitchClick += DoSwitch;
    icon.BringOneToTopClick += (_, _) => {
      BringToTop(AppType.JWLibrary);
    };
    icon.BringSecondToTopClick += (_, _) => {
      BringToTop(AppType.Zoom);
    };
    icon.AboutClick += (_, _) => {
      ShowAboutBox();
    };
    icon.CheckUpdateClick += CheckForUpdatesEvent(true);
    icon.AutoHideEnabled += (_, _) => {
      // While Zoom is selected, leave the window the user is looking at alone. If it is
      // not on screen at this moment, the window F10 showed stays remembered. While
      // JW Library is selected this has no effect: the secondary window is hidden
      // whenever it is on screen, which is the point of switching the option on.
      zoomSecondaryWindowWatcher?.SeedFromCurrentState();
    };
  }

  private ZoomSecondaryWindowWatcher? zoomSecondaryWindowWatcher;

  // The popup after an automatic hide appears at most this often. Every share stop now
  // triggers a hide, and Zoom can re-show the window several times while it stops, so a
  // popup per hide would keep replacing itself on the operator's screen.
  private static readonly TimeSpan AutoHideNotificationInterval = TimeSpan.FromSeconds(10);
  private DateTime lastAutoHideNotification = DateTime.MinValue;

  private void StartZoomSecondaryWindowWatcher() {
    zoomSecondaryWindowWatcher = new ZoomSecondaryWindowWatcher();
    zoomSecondaryWindowWatcher.NewSecondaryWindowDetected += (_, _) => HideZoomSecondaryWindow();
    zoomSecondaryWindowWatcher.Polled += (_, _) => {
      if (lastSwitcherIndex == (int)AppType.JWLibrary) {
        zoomSwitcher.KeepParked();
        CheckJWLibraryDown();
      }
    };
    zoomSecondaryWindowWatcher.Start();
  }

  private void HideZoomSecondaryWindow() {
    if (lastSwitcherIndex == (int)AppType.JWLibrary && JWLibrarySwitcher.IsSecondaryWindowUp()) {
      // JW Library is already on the shared screen, so only the Zoom window has to go.
      // The full F9 switch would also bring JW Library to the foreground, taking the
      // operator's focus away from whatever they are doing every time a share stops.
      HideOthers(switchers[AppType.JWLibrary]);
    } else {
      // Hiding the Zoom window alone is not enough here: a switch to Zoom, or something
      // else, has left the JW Library secondary window minimized, so it has to be
      // brought back too or the shared monitor is left showing the desktop.
      //
      // A window that Windows hid without minimizing it is left to automatic restoring:
      // bringing it back takes the keyboard focus, which only that option does.
      SwitchToJWLibraryQuietly(bringBackHidden: false);
    }

    var now = DateTime.UtcNow;
    if (now - lastAutoHideNotification >= AutoHideNotificationInterval) {
      lastAutoHideNotification = now;
      AutoHideNotificationForm.ShowNotification(
        "Zoom secondary window has been automatically"
        + "\r\nhidden by Displayed App Switcher."
        + "\r\nTip: Tap F10 to bring it back.", 5_000);
    }
  }

  private JWLibraryMinimizeWatcher? jwLibraryMinimizeWatcher;

  // Auto-restoring. The pacer decides when a restore may be made, so that the shared
  // screen is neither left down nor flickered when something keeps minimizing JW
  // Library; see JWLibraryRestorePacer. While it holds a restore back, the timer keeps
  // asking, until JW Library is back up or is no longer wanted.
  private const int AutoRestoreRetryCheckMilliseconds = 250;
  private readonly JWLibraryRestorePacer autoRestorePacer = new();
  private bool autoRestoreFightNotified;

  // Bringing back a JW Library window that is up without its content takes the keyboard
  // focus (see JWLibrarySwitcher.BringContentBack), so it is tried only this many times in
  // a row. After that F9 is asked for, rather than taking the focus over and over.
  private const int MaxEmptiedRestores = 3;
  private int emptiedRestores;
  private bool emptiedRestoresNotified;
  private System.Windows.Forms.Timer? autoRestoreRetryTimer;

  private void StartJWLibraryMinimizeWatcher() {
    autoRestoreRetryTimer = new System.Windows.Forms.Timer { Interval = AutoRestoreRetryCheckMilliseconds };
    autoRestoreRetryTimer.Tick += (_, _) => RestoreMinimizedJWLibrary();

    jwLibraryMinimizeWatcher = new JWLibraryMinimizeWatcher(switchers[AppType.JWLibrary]);
    jwLibraryMinimizeWatcher.SecondaryWindowMinimized += (_, _) => OnJWLibraryMinimized();
    jwLibraryMinimizeWatcher.Start();
  }

  /// <summary>
  /// JW Library's secondary window has just been minimized.
  /// </summary>
  private void OnJWLibraryMinimized() {
    autoRestorePacer.NoteMinimized(DateTime.UtcNow);
    if (!autoRestorePacer.IsFighting) {
      autoRestoreFightNotified = false;
    }
    RestoreMinimizedJWLibrary();
  }

  /// <summary>
  /// Handles JW Library's secondary window being down as if it had just been minimized,
  /// when that has not been reported. Called on every poll while JW Library is selected.
  ///
  /// Two cases need it, both seen as a meeting starts. JW Library's content can leave its
  /// window with no minimize at all. And a minimize was passed over while a meeting was
  /// starting: Zoom shows its meeting controls, which is what marks a meeting, most of a
  /// second after it shows its windows (0.73 s in a recording), and nothing looked again.
  /// </summary>
  private void CheckJWLibraryDown() {
    if (autoRestoreRetryTimer is { Enabled: true }
        || !SettingsManager.GetAutoRestoreJWLibrarySecondaryWindowEnabled()
        || !ZoomMeetingWindows.IsMeetingInProgress()) {
      return;
    }
    if (!JWLibrarySwitcher.IsSecondaryWindowDown()) {
      emptiedRestores = 0;
      emptiedRestoresNotified = false;
      return;
    }
    System.Diagnostics.Debug.WriteLine("JW Library secondary window found down by the poll");
    OnJWLibraryMinimized();
  }

  /// <summary>
  /// Brings JW Library's secondary window back if it is down and should not be: minimized,
  /// or up with its content gone. Called when the window is minimized, when a poll finds
  /// it down, and again by the retry timer while a restore is being held back.
  /// </summary>
  private void RestoreMinimizedJWLibrary() {
    // Switching to Zoom minimizes JW Library on purpose, so only restore while JW
    // Library is the application the user last asked for, by F9 or by auto-hiding.
    // Outside a meeting nothing is being shared, and restoring would only get in the
    // user's way, for example after Win+D.
    if (!SettingsManager.GetAutoRestoreJWLibrarySecondaryWindowEnabled()
        || lastSwitcherIndex != (int)AppType.JWLibrary
        || !ZoomMeetingWindows.IsMeetingInProgress()
        || !JWLibrarySwitcher.IsSecondaryWindowDown()) {
      autoRestoreRetryTimer?.Stop();
      return;
    }

    var now = DateTime.UtcNow;

    // The share picker only matters once something is fighting the restores, so it is
    // only looked for then.
    bool sharePickerOpen = autoRestorePacer.IsFighting && ZoomMeetingWindows.IsSharePickerOpen();
    if (!autoRestorePacer.MayRestore(now, sharePickerOpen)) {
      if (!autoRestoreFightNotified) {
        autoRestoreFightNotified = true;
        AutoHideNotificationForm.ShowNotification(
          "JW Library secondary window keeps going away."
          + "\r\nIt will be brought back as soon as it can stay up."
          + "\r\nTap F9 to bring it back now.", 8_000);
      }
      autoRestoreRetryTimer?.Start();
      return;
    }

    bool wasMinimized = JWLibrarySwitcher.IsSecondaryWindowMinimized();
    if (!wasMinimized) {
      // Up without its content: bringing it back takes the keyboard focus. Not while the
      // share picker is open, where that is what v1.7.3 stopped doing, and not endlessly.
      if (ZoomMeetingWindows.IsSharePickerOpen()) {
        autoRestoreRetryTimer?.Start();
        return;
      }
      if (emptiedRestores >= MaxEmptiedRestores) {
        autoRestoreRetryTimer?.Stop();
        if (!emptiedRestoresNotified) {
          emptiedRestoresNotified = true;
          AutoHideNotificationForm.ShowNotification(
            "JW Library secondary window could not be brought back."
            + "\r\nTap F9 to bring it back.", 8_000);
        }
        return;
      }
      emptiedRestores++;
    }

    autoRestoreRetryTimer?.Stop();
    autoRestorePacer.NoteRestored(now);

    SwitchToJWLibraryQuietly(bringBackHidden: true);

    // While something is fighting the restores, the notice above stays up instead of
    // being replaced on every attempt.
    if (!autoRestorePacer.IsFighting) {
      AutoHideNotificationForm.ShowNotification(
        (wasMinimized
          ? "JW Library secondary window was minimized"
          : "JW Library secondary window had gone from the screen")
        + "\r\nand has been restored by Displayed App Switcher.", 3_000);
    }
  }

  /// <summary>
  /// Clears the fight guard. Any switch the user makes by hand is a fresh start.
  /// </summary>
  private void ResetAutoRestoreGuard() {
    emptiedRestores = 0;
    emptiedRestoresNotified = false;
    autoRestoreRetryTimer?.Stop();
    autoRestoreFightNotified = false;
    autoRestorePacer.Reset();
  }

  /// <summary>
  /// The switch to JW Library that this application makes on its own: after hiding a
  /// Zoom window that appeared, or on finding JW Library minimized.
  ///
  /// It does what F9 does, bringing JW Library's secondary window back and hiding Zoom's,
  /// except that JW Library's window is not made the active window. The keyboard focus
  /// stays wherever the operator has it. That matters most while Zoom's share picker is
  /// open: recorded with the F9 switch here, the restore took the focus away from the
  /// picker in the middle of choosing what to share.
  ///
  /// The exception is a JW Library window that Windows hid without minimizing it, which only
  /// comes back by being activated. That is done only when bringBackHidden says so.
  /// </summary>
  /// <param name="bringBackHidden">See JWLibrarySwitcher.ShowWithoutActivating.</param>
  private void SwitchToJWLibraryQuietly(bool bringBackHidden) {
    var jwLibrary = switchers[AppType.JWLibrary];
    lastSwitcherIndex = (int)AppType.JWLibrary;

    // JW Library first, as in BringToTop: it is topmost and fills the shared monitor,
    // so the audience sees it straight away, however long Zoom takes to hide.
    foreach (var hWnd in Win32Helpers.GetTopLevelWindows()) {
      if (jwLibrary.IsTheRightWindow(Win32Helpers.GetWindowInfo(hWnd), Purpose.Show)) {
        JWLibrarySwitcher.ShowWithoutActivating(hWnd, bringBackHidden);
      }
    }
    HideOthers(jwLibrary);

    if (zoomSecondaryWindowWatcher != null) {
      zoomSecondaryWindowWatcher.JWLibrarySelected = true;
    }
  }

  private ManagementEventWatcher? powerEventWatcher;

  private void ScheduleCheckForUpdates() {
    // Once when the app starts
    _ = CheckForUpdates(false);
    // Create a ManagementEventWatcher to listen for power management events
    powerEventWatcher = new ManagementEventWatcher(
        new WqlEventQuery("SELECT * FROM Win32_PowerManagementEvent"));
    // Subscribe to the event
    powerEventWatcher.EventArrived += PowerEventWatcher_EventArrived;
    // Start listening for events
    powerEventWatcher.Start();
  }

  private void PowerEventWatcher_EventArrived(object sender, EventArrivedEventArgs e) {
    // Extract the event type
    ushort eventType = (ushort)e.NewEvent.Properties["EventType"].Value;
    if (eventType == 7) {
      // EventType 7 indicates the system has resumed from sleep or hibernation
      // Giving a few seconds for networks to join
      // TODO: Turn this into attempts
      wakeUpTimer = new System.Timers.Timer(10_000); 
      wakeUpTimer.Elapsed += (_, _) => {
        _ = CheckForUpdates(false);
      };
      wakeUpTimer.AutoReset = false; // Make sure the timer triggers only once
      wakeUpTimer.Start();
    }
  }

  private static System.Timers.Timer? wakeUpTimer;

  private void UnscheduleCheckUpdates() {
    powerEventWatcher?.Stop();
  }

  private void ShowAboutBox() {
    AboutBoxForm b = new(newVersionAvailable);
    b.ShowDialog();
  }

  private string newVersionAvailable = "";

  private EventHandler<EventArgs> CheckForUpdatesEvent(Boolean forceBalloon) {
    return async (_, _) => {
      await CheckForUpdates(forceBalloon);
    };
  }

  private async Task CheckForUpdates(bool forceBalloon) {
    // Skip auto-check if user postponed updates (manual check always proceeds)
    if (!forceBalloon && SettingsManager.IsUpdatePostponed()) {
      return;
    }

    (bool yes, string newVersion) = await CheckForNewReleaseAsync();
    if (yes) {
      newVersionAvailable = newVersion;
      ShowUpdateForm();
    } else {
      newVersionAvailable = "";
      if (newVersion != "" && forceBalloon) {
        string message =
        $"No updates found.\nYou are using the latest version, v{AboutBoxForm.ShortAssemblyVersion}, of Displayed App Switcher.";
        const string caption = "Check for Updates";
        _ = MessageBox.Show(message, caption,
                                     MessageBoxButtons.OK,
                                     MessageBoxIcon.Question);
      }
    }
  }

  private void ShowUpdateForm() {
    using var form = new UpdateForm(newVersionAvailable, AboutBoxForm.ShortAssemblyVersion);
    form.ShowDialog();
  }

  private async
  Task<(bool, string)>
CheckForNewReleaseAsync() {
    using HttpClient client = new();
    try {
      client.DefaultRequestHeaders.UserAgent.TryParseAdd("request"); // Set the User Agent to avoid GitHub API rejection
      string url = $"https://api.github.com/repos/viaart/DisplayedAppSwitcher/releases/latest";
      HttpResponseMessage response = await client.GetAsync(url);
      response.EnsureSuccessStatusCode();

      string responseBody = await response.Content.ReadAsStringAsync();
      var release = JsonObject.Parse(responseBody);
      if (release != null) {
        string latestVersion = release["tag_name"]?.ToString() ?? "";
        if (IsNewerVersion(latestVersion, AboutBoxForm.ShortAssemblyVersion)) {
          return (true, latestVersion);
        } else {
          return (false, latestVersion);
        }
      }
      return (false, "");
    } catch (HttpRequestException) {
      // TODO: Catch a network exception
      return (false, "");
    } catch (Exception) {
      // TODO: Catch version parsing errors
      return (false, "");
    }
  }

  private bool IsNewerVersion(string latestVersion, string currentVersion) {
    Version latest = new Version(latestVersion.TrimStart('v')); // Trim 'v' if present
    Version current = new Version(currentVersion);
    return latest.CompareTo(current) > 0;
  }


  private int lastSwitcherIndex = 0;

  void DoSwitch(object? _, EventArgs __) {
    BringToTop((AppType)((lastSwitcherIndex + 1) % switchers.Count));
  }

  /// <summary>
  /// The switch the user asks for, with F9, F10, the toggle or the tray menu. The
  /// switches this application makes on its own go through SwitchToJWLibraryQuietly.
  /// </summary>
  /// <param name="appTypeIndex">Application to bring forward</param>
  void BringToTop(AppType appTypeIndex) {
    ISwitcher switcher = switchers[appTypeIndex]; // Throws an exception if not found. We are fine with the early error discovery.

    // Zoom has its meeting windows, but the secondary one cannot be picked out at this
    // moment: Zoom is in the middle of building them, or its dual monitor mode is off.
    // Going ahead would minimize JW Library and show nothing, leaving the shared screen
    // on the desktop, and guessing is what used to bring up and move Zoom's control
    // window. So nothing changes, the selection included, and F10 a moment later
    // works once Zoom is ready.
    if (appTypeIndex == AppType.Zoom
        && ZoomMeetingWindows.AnyPresent()
        && ZoomMeetingWindows.FindSecondaryWindows().Count == 0) {
      AutoHideNotificationForm.ShowNotification(
        "Zoom's secondary window is not available right now."
        + "\r\nJW Library stays on the screen."
        + "\r\nCheck that \"Use dual monitors\" is on in Zoom.", 5_000);
      return;
    }

    // And remember the last one in case it's called aside of switch
    lastSwitcherIndex = (int)appTypeIndex;

    // A switch made by hand is a fresh start for automatic restoring.
    ResetAutoRestoreGuard();

    // Clear target monitor at the start of each switch to Zoom
    // This ensures fresh detection of JW Library's monitor location
    if (appTypeIndex == AppType.Zoom) {
      TargetMonitorTracker.ClearTargetMonitor();
    }

    if (appTypeIndex == AppType.JWLibrary) {
      // Show JW Library before hiding Zoom. JW Library's secondary window is topmost and
      // fills the shared monitor, so the audience sees it straight away. Hiding Zoom
      // waits until Zoom processes it, which takes seconds while Zoom is busy, as it is
      // when a share stops (measured at about 3 s while a meeting was starting).
      ShowTarget(switcher);
      HideOthers(switcher);
    } else {
      // Zoom's hidden window is brought into place while JW Library is still up, however
      // long Zoom takes for that.
      zoomSwitcher.PrepareToShow();

      // Minimize JW Library before showing Zoom: that is when its monitor is recorded,
      // and auto-positioning needs it.
      HideOthers(switcher);
      ShowTarget(switcher);
    }

    foreach (var hWnd in Win32Helpers.GetTopLevelWindows()) {
      var p = Win32Helpers.GetWindowInfo(hWnd);
      foreach (var s in switchers.Values) {
        if (!s.Equals(switcher) && s.IsTheRightWindow(p, Purpose.Hide)) {
          s.OtherSwitchedAfter(hWnd);
        }
      }
    }

    // The secondary Zoom window only appears on F10. While JW Library is selected
    // the watcher hides every appearance of it, including Zoom bringing the same
    // window back when a screen share stops.
    //
    // After a switch to Zoom, the window F10 just showed is remembered so the watcher
    // leaves it alone. Without this, a secondary window that was already hidden when
    // the application started would be hidden again a moment after the first switch
    // to Zoom, because the watcher had never seen it before.
    //
    // Nothing is remembered after a switch to JW Library. Doing so is what let 1.7.0
    // keep the window on the shared screen: when Zoom re-showed it during the switch,
    // it was recorded as wanted and never hidden again.
    if (zoomSecondaryWindowWatcher != null) {
      zoomSecondaryWindowWatcher.JWLibrarySelected = appTypeIndex == AppType.JWLibrary;
      if (appTypeIndex == AppType.Zoom) {
        zoomSecondaryWindowWatcher.SeedFromCurrentState();
      }
    }
  }

  /// <summary>
  /// Runs OtherSwitchedBefore on every window of the other applications: hides Zoom's
  /// secondary window when JW Library is the target, minimizes JW Library's when Zoom is.
  /// </summary>
  private void HideOthers(ISwitcher target) {
    foreach (var hWnd in Win32Helpers.GetTopLevelWindows()) {
      var p = Win32Helpers.GetWindowInfo(hWnd);
      foreach (var s in switchers.Values) {
        if (!s.Equals(target) && s.IsTheRightWindow(p, Purpose.Hide)) {
          s.OtherSwitchedBefore(hWnd);
        }
      }
    }
  }

  /// <summary>
  /// Brings the target application's secondary window forward.
  /// </summary>
  private void ShowTarget(ISwitcher target) {
    foreach (var hWnd in Win32Helpers.GetTopLevelWindows()) {
      if (target.IsTheRightWindow(Win32Helpers.GetWindowInfo(hWnd), Purpose.Show)) {
        target.SwitchTo(hWnd);
      }
    }
  }
}

public class TrayIcon {
  private NotifyIcon trayIcon;
  private ContextMenuStrip trayMenu;

  public TrayIcon() {
    ToolStripMenuItem v;

    trayMenu = new ContextMenuStrip();

    v = new ToolStripMenuItem("Switch", null, OnSwitchClick);
    v.ShortcutKeyDisplayString = "Ctrl+NumPad0";
    trayMenu.Items.Add(v);
    trayMenu.Items.Add(new ToolStripSeparator());

    v = new ToolStripMenuItem("JW Library", null, OnBringOneToTopClick);
    trayMenu.Items.Add(v);

    v.ShortcutKeyDisplayString = "F9  |  Ctrl+NumPad1";
    v = new ToolStripMenuItem("Zoom", null, OnBringSecondToTopClick);
    trayMenu.Items.Add(v);

    v.ShortcutKeyDisplayString = "F10  |  Ctrl+NumPad2";
    trayMenu.Items.Add(new ToolStripSeparator());

    // Options submenu
    var optionsMenu = new ToolStripMenuItem("Options");
    
    // Auto-position Zoom Window checkbox
    var autoPositionMenuItem = new ToolStripMenuItem("Auto-position Secondary Zoom Window", null, OnAutoPositionToggleClick);
    autoPositionMenuItem.CheckOnClick = true;
    autoPositionMenuItem.Checked = SettingsManager.GetAutoPositionEnabled();
    optionsMenu.DropDownItems.Add(autoPositionMenuItem);

    // Auto-hide new secondary Zoom windows checkbox
    var autoHideMenuItem = new ToolStripMenuItem("Auto-hide New Secondary Zoom Window", null, OnAutoHideToggleClick);
    autoHideMenuItem.CheckOnClick = true;
    autoHideMenuItem.Checked = SettingsManager.GetAutoHideZoomSecondaryWindowEnabled();
    autoHideMenuItem.ToolTipText = "Keeps the secondary Zoom window hidden unless you bring it up with F10.";
    optionsMenu.DropDownItems.Add(autoHideMenuItem);

    // Auto-restore JW Library secondary window checkbox
    var autoRestoreMenuItem = new ToolStripMenuItem("Auto-restore JW Library Secondary Window", null, OnAutoRestoreToggleClick);
    autoRestoreMenuItem.CheckOnClick = true;
    autoRestoreMenuItem.Checked = SettingsManager.GetAutoRestoreJWLibrarySecondaryWindowEnabled();
    autoRestoreMenuItem.ToolTipText = "Brings JW Library's secondary window back if something minimizes it during a Zoom meeting.";
    optionsMenu.DropDownItems.Add(autoRestoreMenuItem);

    trayMenu.Items.Add(optionsMenu);
    trayMenu.Items.Add(new ToolStripSeparator());

    trayMenu.Items.Add(new ToolStripMenuItem("About...", null, OnAboutClick));
    trayMenu.Items.Add(new ToolStripMenuItem("Check for updates...", null, OnCheckUpdateClick));
    
    trayMenu.Items.Add(new ToolStripMenuItem("Exit", null, OnExitClick));

    trayIcon = new NotifyIcon {
      Text = "Displayed App Switcher",
      Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath),
      ContextMenuStrip = trayMenu,
      Visible = true,
    };
    trayIcon.DoubleClick += OnSwitchClick;
    
    // Set initial tooltip with auto-positioning status
    UpdateTrayIconTooltip();
  }

  public void Dispose() {
    trayIcon.ContextMenuStrip?.Dispose();
    trayIcon.ContextMenuStrip = null;
    trayIcon.Dispose();
  }

  public event EventHandler<EventArgs>? BringOneToTopClick;
  public event EventHandler<EventArgs>? BringSecondToTopClick;

  public event EventHandler<EventArgs>? SwitchClick;

  public event EventHandler<EventArgs>? AboutClick;
  public event EventHandler<EventArgs>? CheckUpdateClick;

  public event EventHandler<EventArgs>? ExitClick;
  public event EventHandler<EventArgs>? SettingsClick;

  /// <summary>
  /// Raised when the user switches auto-hiding on, so the watcher can treat a
  /// currently visible secondary window as already handled.
  /// </summary>
  public event EventHandler<EventArgs>? AutoHideEnabled;

  private void OnBringOneToTopClick(object? sender, EventArgs e) {
    BringOneToTopClick?.Invoke(this, e);
  }

  private void OnBringSecondToTopClick(object? sender, EventArgs e) {
    BringSecondToTopClick?.Invoke(this, e);
  }

  private void OnSwitchClick(object? sender, EventArgs e) {
    SwitchClick?.Invoke(this, e);
  }

  private void OnExitClick(object? sender, EventArgs e) {
    ExitClick?.Invoke(this, e);
  }

  private void OnAboutClick(object? sender, EventArgs e) {
    AboutClick?.Invoke(this, e);
  }

  private void OnCheckUpdateClick(object? sender, EventArgs e) {
    CheckUpdateClick?.Invoke(this, e);
  }

  private void OnAutoPositionToggleClick(object? sender, EventArgs e) {
    try {
      if (sender is ToolStripMenuItem menuItem) {
        // Update the setting
        SettingsManager.SetAutoPositionEnabled(menuItem.Checked);
        
        // Update tooltip to reflect the change
        UpdateTrayIconTooltip();
      }
    } catch (Exception ex) {
      MessageBox.Show($"Failed to update auto-positioning setting: {ex.Message}", 
                      "Settings Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
  }

  private void OnAutoHideToggleClick(object? sender, EventArgs e) {
    try {
      if (sender is ToolStripMenuItem menuItem) {
        SettingsManager.SetAutoHideZoomSecondaryWindowEnabled(menuItem.Checked);

        if (menuItem.Checked) {
          AutoHideEnabled?.Invoke(this, EventArgs.Empty);
        }

        UpdateTrayIconTooltip();
      }
    } catch (Exception ex) {
      MessageBox.Show($"Failed to update auto-hide setting: {ex.Message}",
                      "Settings Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
  }

  private void OnAutoRestoreToggleClick(object? sender, EventArgs e) {
    try {
      if (sender is ToolStripMenuItem menuItem) {
        SettingsManager.SetAutoRestoreJWLibrarySecondaryWindowEnabled(menuItem.Checked);
        UpdateTrayIconTooltip();
      }
    } catch (Exception ex) {
      MessageBox.Show($"Failed to update auto-restore setting: {ex.Message}",
                      "Settings Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
  }

  private void OnSettingsClick(object? sender, EventArgs e) {
    SettingsClick?.Invoke(this, e);
  }

  /// <summary>
  /// Updates the tray icon tooltip to reflect the current auto-positioning status.
  /// </summary>
  private void UpdateTrayIconTooltip() {
    try {
      bool autoPositionEnabled = SettingsManager.GetAutoPositionEnabled();
      bool autoHideEnabled = SettingsManager.GetAutoHideZoomSecondaryWindowEnabled();
      bool autoRestoreEnabled = SettingsManager.GetAutoRestoreJWLibrarySecondaryWindowEnabled();
      string baseTooltip = "Displayed App Switcher";
      // NotifyIcon.Text is limited to 127 characters. This is 96 at its longest.
      string statusTooltip =
        $"{baseTooltip}\nAuto-positioning: {(autoPositionEnabled ? "Enabled" : "Disabled")}"
        + $"\nAuto-hiding: {(autoHideEnabled ? "Enabled" : "Disabled")}"
        + $"\nAuto-restoring: {(autoRestoreEnabled ? "Enabled" : "Disabled")}";

      if (trayIcon != null) {
        trayIcon.Text = statusTooltip;
      }
    } catch (Exception ex) {
      System.Diagnostics.Debug.WriteLine($"Error updating tray icon tooltip: {ex.Message}");
    }
  }

}

public class BrintToTopEventArgs : EventArgs {
  int index;
  public BrintToTopEventArgs(int index) => this.index = index;

}


