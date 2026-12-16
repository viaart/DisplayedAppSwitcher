using Windows.Win32;
using DisplayedAppSwitcher.Services;
using static System.Windows.Forms.VisualStyles.VisualStyleElement;

namespace DisplayedAppSwitcher;
public class ZoomWorkspaceSwitcher : ISwitcher {

  // The shared monitor at the time the secondary window was last parked. It is the way
  // back for F10 when JW Library has been closed since and cannot be asked any more.
  private MonitorInfo? sharedMonitorWhenParked;

  // The window this application hid last, and how many times it has been parked again
  // since. The limit is there so that this never turns into a tug of war with Zoom.
  private const int MaxParkedAgain = 5;
  private IntPtr hiddenWindow = IntPtr.Zero;
  private int parkedAgain;

  public bool IsTheRightWindow(SwitcherWindowInfo info, Purpose purpose) {
    // Zoom's secondary (dual monitor) window, with or without a meeting running.
    //
    // The same rule answers for showing and for hiding, and it does not read the title,
    // so a switch does the same thing whenever it is asked for: before a meeting, while
    // one starts, during it, around a screen share and after it.
    //
    // The rule only ever names the window without the control panel, and only while the
    // other window of the pair has its panel. While Zoom is still building the pair
    // nothing is named, so nothing is shown, hidden or moved, and in particular never
    // the meeting control window. See ZoomMeetingWindows.FindSecondaryWindows.
    //
    // Before, the two states had a rule each. With no meeting, both windows passed
    // whenever they could not be told apart, so F10 then showed the control window too
    // and auto-positioning moved it to the shared screen.
    if (info.className != ZoomMeetingWindows.ClassName) {
      return false;
    }

    bool isSecondary = ZoomMeetingWindows.FindSecondaryWindows().Contains(info.hWnd);
    System.Diagnostics.Debug.WriteLine($"ZoomWorkspaceSwitcher: Window 0x{info.hWnd:X} '{info.title}' isSecondary={isSecondary}");
    return isSecondary;
  }

  public void SwitchTo(IntPtr hWnd) {
    var h = new Windows.Win32.Foundation.HWND(hWnd);

    // Restore and show the window first
    PInvoke.ShowWindow(h, Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_RESTORE);
    PInvoke.ShowWindow(h, Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_SHOW);

    // Check and apply auto-positioning every time
    // The positioning logic will skip if window is already correctly positioned
    ApplyAutoPositioning(hWnd);

    // Attempting to get Zoom to foreground through something like Stream Deck makes it simply
    // flash (apparently converting it into SetActiveWindow, FlashWindowEx sequence), perhaps
    // because of the way Stream Deck has been activated.

    //var result = PInvoke.SetForegroundWindow(h);

    // Full-Screen Zoom:
    // ===================================================
    // WS_VISIBLE                     WS_EX_LEFT
    // WS_CLIPSIBLINGS                WS_EX_LTRREADING
    // WS_CLIPCHILDREN                WS_EX_RIGHTSCROLLBAR
    // WS_MAXIMIZE
    // WS_OVERLAPPED
    //
    // (WS_MAXIMIZE disappears when Full-Screen Zoom is Moved by Zoom to the first screen upon Share Screen)
    //
    // Non-Full-Screen Zoom:
    // ===================================================
    // WS_CAPTION                     WS_EX_LEFT
    // WS_VISIBLE                     WS_EX_LTRREADING
    // WS_CLIPSIBLINGS                WS_EX_RIGHTSCROLLBAR
    // WS_CLIPCHILDREN                WS_EX_WINDOWEDGE       
    // WS_SYSMENU                     
    // WS_THICKFRAME                  
    // WS_OVERLAPPED
    // WS_MINIMIZEDBOX
    // WS_MAXIMIZEDBOX
  }
  
  /// <summary>
  /// Applies auto-positioning logic to move Zoom window to JW Library's monitor location.
  /// </summary>
  /// <param name="hWnd">Handle to the Zoom secondary window</param>
  private void ApplyAutoPositioning(IntPtr hWnd) {
    try {
      // Check if auto-positioning is enabled
      if (!SettingsManager.GetAutoPositionEnabled()) {
        System.Diagnostics.Debug.WriteLine("Auto-positioning is DISABLED");
        return;
      }

      // If we cannot find the JW Library secondary window location, do nothing
      var targetMonitor = FindTargetMonitor();
      if (targetMonitor == null) {
        System.Diagnostics.Debug.WriteLine("Target monitor is NULL - no JW Library location known");
        return;
      }

      System.Diagnostics.Debug.WriteLine($"Target monitor: {targetMonitor.Bounds}");

      // Get current window position
      var windowRect = Win32Helpers.GetWindowRect(hWnd);
      System.Diagnostics.Debug.WriteLine($"Zoom window rect: {windowRect}");

      if (windowRect.IsEmpty || windowRect.Width < 100 || windowRect.Height < 100) {
        System.Diagnostics.Debug.WriteLine("Zoom window has invalid size - skipping repositioning");
        return;
      }

      // Skip if Zoom window is already correctly positioned on the target monitor
      if (IsWindowCorrectlyPositioned(windowRect, targetMonitor)) {
        System.Diagnostics.Debug.WriteLine("Zoom window already correctly positioned - skipping");
        return;
      }

      // Move Zoom window to the target monitor with full-screen positioning
      bool result = WindowPositioningService.MoveWindowToMonitor(hWnd, targetMonitor, true);

    } catch (Exception ex) {
      System.Diagnostics.Debug.WriteLine($"Error in auto-positioning: {ex.Message}");
      // Don't throw - this is not critical functionality, should gracefully fall back
    }
  }

  /// <summary>
  /// The monitor F10 shows Zoom on.
  ///
  /// Normally that is the one recorded a moment ago, when this switch minimized JW
  /// Library. Nothing is recorded when JW Library was already minimized, or is closed.
  /// The window used to be left where it was then, which is no longer an option: it is
  /// parked on the operator's screen.
  /// </summary>
  private MonitorInfo? FindTargetMonitor() {
    if (TargetMonitorTracker.IsTargetMonitorValid()) {
      return TargetMonitorTracker.JWLibraryTargetMonitor;
    }
    var monitor = JWLibrarySwitcher.FindSharedMonitor() ?? sharedMonitorWhenParked;
    // The remembered one may have been unplugged or rearranged since.
    return monitor != null && Screen.AllScreens.Any(s => s.Bounds == monitor.Bounds) ? monitor : null;
  }

  /// <summary>
  /// Brings the secondary window back from where it was parked while it is still hidden,
  /// so it does not flash up on the operator's screen when it is shown.
  ///
  /// To be called before JW Library is minimized. Each move waits until Zoom has handled
  /// it, and with JW Library already down the audience would look at the desktop for that
  /// long: about 2 s instead of 0.5 s with a test window that took 400 ms per move.
  /// </summary>
  public void PrepareToShow() {
    try {
      if (!SettingsManager.GetAutoPositionEnabled()) {
        return;
      }
      foreach (var hWnd in ZoomMeetingWindows.FindSecondaryWindows()) {
        if (PInvoke.IsWindowVisible(new Windows.Win32.Foundation.HWND(hWnd))) {
          continue;
        }
        var targetMonitor = FindTargetMonitor();
        if (targetMonitor != null && !IsWindowCorrectlyPositioned(Win32Helpers.GetWindowRect(hWnd), targetMonitor)) {
          Win32Helpers.MoveHiddenWindow(hWnd, targetMonitor.Bounds);
        }
      }
    } catch (Exception ex) {
      // ApplyAutoPositioning still moves the window once it is shown.
      System.Diagnostics.Debug.WriteLine($"Error moving the hidden Zoom window back: {ex.Message}");
    }
  }

  /// <summary>
  /// Parks the window this application hid once more if it is on the shared monitor after
  /// all. Called regularly while JW Library is selected.
  ///
  /// Parking once is not enough when the timing is unlucky, which a slow PC makes likely.
  /// The hide can land in the middle of Zoom's own sequence, and Zoom then carries on and
  /// positions the window after it was parked. Or JW Library's window could not be
  /// recognized at that moment, so the shared monitor was not known. Either way the window
  /// is hidden, but the next time Zoom shows it, it would be in front of the audience.
  /// </summary>
  public void KeepParked() {
    try {
      if (hiddenWindow == IntPtr.Zero
          || parkedAgain >= MaxParkedAgain
          || !SettingsManager.GetAutoPositionEnabled()
          || PInvoke.IsWindowVisible(new Windows.Win32.Foundation.HWND(hiddenWindow))
          || !ZoomMeetingWindows.FindSecondaryWindows().Contains(hiddenWindow)) {
        return;
      }
      var sharedMonitor = JWLibrarySwitcher.FindSharedMonitor();
      var currentMonitor = MonitorService.GetMonitorFromWindow(hiddenWindow);
      if (sharedMonitor == null || currentMonitor == null || currentMonitor.Handle != sharedMonitor.Handle) {
        return;
      }
      parkedAgain++;
      System.Diagnostics.Debug.WriteLine($"Hidden Zoom window is on the shared monitor, parking it again ({parkedAgain})");
      ParkOffSharedMonitor(hiddenWindow);
    } catch (Exception ex) {
      System.Diagnostics.Debug.WriteLine($"Error keeping the Zoom window parked: {ex.Message}");
    }
  }

  /// <summary>
  /// Moves the hidden secondary window off the shared monitor, to the one with Zoom's
  /// main window.
  ///
  /// Zoom shows its hidden secondary window again when a screen share stops, apparently at
  /// the place the window has at that moment. Left on the shared monitor, it appeared in
  /// front of the audience until it was hidden again. Tried on a PC that had the problem:
  /// with the window on the same screen as Zoom's main window, stopping a share did not
  /// disturb the shared screen.
  ///
  /// Only done while auto-positioning is on. That is what brings the window back on F10,
  /// and with the option off this application never moves Zoom's window.
  /// </summary>
  private void ParkOffSharedMonitor(IntPtr hWnd) {
    try {
      if (!SettingsManager.GetAutoPositionEnabled()) {
        return;
      }
      var sharedMonitor = JWLibrarySwitcher.FindSharedMonitor();
      var currentMonitor = MonitorService.GetMonitorFromWindow(hWnd);
      if (sharedMonitor == null || currentMonitor == null) {
        return;
      }
      var safeMonitor = ChooseSafeMonitor(sharedMonitor, currentMonitor);
      if (safeMonitor == null) {
        System.Diagnostics.Debug.WriteLine("No other monitor to park the Zoom window on");
        return;
      }
      sharedMonitorWhenParked = sharedMonitor;
      // A maximized window may still have its restored position on the shared monitor, for
      // example after Zoom itself moved it here, so that one is moved in any case.
      if (safeMonitor.Handle == currentMonitor.Handle && !Win32Helpers.IsWindowMaximized(hWnd)) {
        return;
      }

      // The size is kept where it fits, so Zoom has the least to lay out again on F10.
      // A minimized window has no useful size of its own, and it only adapts to the scale
      // of the new monitor when it is restored. Half the monitor leaves room for that;
      // a larger size grew past the edge and onto the shared monitor in a test.
      var area = safeMonitor.WorkArea;
      var size = PInvoke.IsIconic(new Windows.Win32.Foundation.HWND(hWnd))
        ? area.Size / 2
        : Win32Helpers.GetWindowRect(hWnd).Size;
      var parked = new System.Drawing.Rectangle(area.Location,
        new System.Drawing.Size(Math.Min(size.Width, area.Width), Math.Min(size.Height, area.Height)));
      bool moved = Win32Helpers.MoveHiddenWindow(hWnd, parked);
      System.Diagnostics.Debug.WriteLine($"Parked Zoom window 0x{hWnd:X} at {parked}: {moved}");
    } catch (Exception ex) {
      // The window is hidden already, which is what matters most.
      System.Diagnostics.Debug.WriteLine($"Error parking the Zoom window: {ex.Message}");
    }
  }

  /// <summary>
  /// The monitor with Zoom's main window, unless that is the shared one. Zoom's main window
  /// has been seen on the shared monitor around a screen share; then the window stays where
  /// it is if that is off the shared monitor, and otherwise goes to the primary monitor, or
  /// to any other. Null if the shared monitor is the only one.
  /// </summary>
  private static MonitorInfo? ChooseSafeMonitor(MonitorInfo sharedMonitor, MonitorInfo currentMonitor) {
    var zoomMonitor = MonitorService.GetMonitorFromWindow(ZoomMeetingWindows.FindControlWindow());
    if (zoomMonitor != null && zoomMonitor.Handle != sharedMonitor.Handle) {
      return zoomMonitor;
    }
    if (currentMonitor.Handle != sharedMonitor.Handle) {
      return currentMonitor;
    }
    MonitorService.InvalidateCache();
    return MonitorService.GetAllMonitors()
      .Where(m => m.Handle != sharedMonitor.Handle)
      .OrderByDescending(m => m.IsPrimary)
      .FirstOrDefault();
  }

  /// <summary>
  /// Checks if a window is correctly positioned on the target monitor.
  /// A window is correctly positioned if its top-left corner aligns with the monitor
  /// and its size matches the monitor size.
  /// </summary>
  /// <param name="windowRect">Current window rectangle</param>
  /// <param name="monitor">Target monitor to compare against</param>
  /// <param name="tolerance">Pixel tolerance for position/size comparison (default: 20)</param>
  /// <returns>True if the window is correctly positioned on the monitor</returns>
  private bool IsWindowCorrectlyPositioned(System.Drawing.Rectangle windowRect, MonitorInfo monitor, int tolerance = 20) {
    try {
      // Check if window position matches monitor position (top-left alignment)
      bool positionMatches = Math.Abs(windowRect.X - monitor.Bounds.X) <= tolerance &&
                             Math.Abs(windowRect.Y - monitor.Bounds.Y) <= tolerance;

      // Check if window size matches monitor size
      bool sizeMatches = Math.Abs(windowRect.Width - monitor.Bounds.Width) <= tolerance &&
                         Math.Abs(windowRect.Height - monitor.Bounds.Height) <= tolerance;

      System.Diagnostics.Debug.WriteLine($"Position check: window({windowRect.X},{windowRect.Y}) vs monitor({monitor.Bounds.X},{monitor.Bounds.Y}) = {positionMatches}");
      System.Diagnostics.Debug.WriteLine($"Size check: window({windowRect.Width}x{windowRect.Height}) vs monitor({monitor.Bounds.Width}x{monitor.Bounds.Height}) = {sizeMatches}");

      return positionMatches && sizeMatches;
    } catch (Exception ex) {
      System.Diagnostics.Debug.WriteLine($"Error checking window position: {ex.Message}");
      return false;
    }
  }

  public void OtherSwitchedBefore(IntPtr hWnd) {
    // The trick is to hide Zoom window when we are switching to JW Library.
    // This is because otherwise, if you are trying to share screen, you are getting
    // into a trouble of Zoom secondary monitor window attempting to get back to the first screen,
    // and then it completely covers the whole screen, being in a full screen mode.
    //
    // However, hiding it, seems to not only removing it from the equation, but also,
    // when we show it back, it restores WITH all the flags, like full screen.
    // 
    var h = new Windows.Win32.Foundation.HWND(hWnd);
    PInvoke.ShowWindow(h, Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_HIDE);

    // Hidden first, so the audience does not see it move.
    hiddenWindow = hWnd;
    parkedAgain = 0;
    ParkOffSharedMonitor(hWnd);
  }

  public void OtherSwitchedAfter(IntPtr hWnd) {

  }

}

