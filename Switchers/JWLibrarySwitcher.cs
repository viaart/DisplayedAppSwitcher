using System.Diagnostics;
using Windows.Win32;
using DisplayedAppSwitcher.Services;

namespace DisplayedAppSwitcher;

public class JWLibrarySwitcher : ISwitcher {

  // JW Library is a Store app. Each of its windows is a frame that Windows draws, of the
  // class below, with the app's own content inside it, a separate window of the second
  // class. Windows takes the content out of the frame while the frame is minimized and puts
  // it back when the frame is restored. Out of the frame, the content is a top level window
  // of its own, hidden from view, with the same title.
  private const string FrameClassName = "ApplicationFrameWindow";
  private const string ContentClassName = "Windows.UI.Core.CoreWindow";

  // Every restore leaves the frame up without its content for a moment, 0.1 to 0.2 s in a
  // recording, before Windows puts the content back. Only longer than this counts as the
  // content missing, so that a restore under way is never taken for one that went wrong.
  private static readonly TimeSpan ContentOutSettle = TimeSpan.FromMilliseconds(400);
  private static IntPtr contentOutWindow;
  private static DateTime contentOutSince;

  /// <summary>
  /// Finds JW Library's secondary window, minimized or not, or IntPtr.Zero if there is none.
  /// </summary>
  public static IntPtr FindSecondaryWindow() {
    var switcher = new JWLibrarySwitcher();
    foreach (var hWnd in Win32Helpers.GetTopLevelWindows()) {
      if (switcher.IsTheRightWindow(Win32Helpers.GetWindowInfo(hWnd), Purpose.Show)) {
        return hWnd;
      }
    }
    return IntPtr.Zero;
  }

  /// <summary>
  /// The shared monitor: the one JW Library's secondary window is on, minimized or not.
  /// Without that window, the monitor it was last seen on, or null if that is not known.
  /// </summary>
  public static MonitorInfo? FindSharedMonitor() {
    var hWnd = FindSecondaryWindow();
    return hWnd != IntPtr.Zero
      ? MonitorService.GetMonitorFromWindow(hWnd)
      : TargetMonitorTracker.JWLibraryTargetMonitor;
  }

  /// <summary>
  /// Whether JW Library's secondary window is on screen: present, visible, not minimized,
  /// and with its content in it.
  /// </summary>
  public static bool IsSecondaryWindowUp() {
    var hWnd = FindSecondaryWindow();
    var h = new Windows.Win32.Foundation.HWND(hWnd);
    return !h.IsNull && PInvoke.IsWindowVisible(h) && !PInvoke.IsIconic(h) && !IsContentMissing(hWnd);
  }

  /// <summary>
  /// Whether JW Library's secondary window exists but the audience does not see it: it is
  /// minimized, or it is up with its content gone.
  /// </summary>
  public static bool IsSecondaryWindowDown() {
    var hWnd = FindSecondaryWindow();
    return hWnd != IntPtr.Zero
      && (PInvoke.IsIconic(new Windows.Win32.Foundation.HWND(hWnd)) || IsContentMissing(hWnd));
  }

  /// <summary>
  /// Whether the window is up, not minimized, but its content is out of it.
  ///
  /// Recorded on JW Library 15.10.9 and Zoom 7.2.5 as a meeting started: Zoom showed its
  /// secondary window on the shared monitor and gave it the foreground, and within 50 to
  /// 80 ms Windows hid JW Library's frame (cloaked by the shell) and took the content out,
  /// although the frame was not minimized. Everything that looked at the frame took JW
  /// Library to be up, and it stayed off the screen until F9, almost five minutes later
  /// in one recording. Any captioned window exactly the size of the monitor, shown there
  /// and given the foreground, does the same.
  ///
  /// Only reported when the content is actually found outside, so that a JW Library built
  /// differently, without this frame, is never taken for one with its content missing, and
  /// only once it has been out for longer than a restore takes. It is asked about on every
  /// poll, so it answers yes within one or two polls.
  /// </summary>
  public static bool IsContentMissing(IntPtr hWnd) {
    if (!IsContentOut(hWnd)) {
      if (contentOutWindow == hWnd) {
        contentOutWindow = IntPtr.Zero;
      }
      return false;
    }
    var now = DateTime.UtcNow;
    if (contentOutWindow != hWnd) {
      contentOutWindow = hWnd;
      contentOutSince = now;
    }
    return now - contentOutSince >= ContentOutSettle;
  }

  /// <summary>
  /// Whether the window is up, not minimized, and its content is outside it at this moment.
  /// </summary>
  private static bool IsContentOut(IntPtr hWnd) {
    var h = new Windows.Win32.Foundation.HWND(hWnd);
    if (h.IsNull || !PInvoke.IsWindowVisible(h) || PInvoke.IsIconic(h)
        || PInvoke.FindWindowEx(h, Windows.Win32.Foundation.HWND.Null, ContentClassName, null as string) != IntPtr.Zero) {
      return false;
    }
    var title = Win32Helpers.GetWindowInfo(hWnd).title;
    foreach (var top in Win32Helpers.GetTopLevelWindows()) {
      var info = Win32Helpers.GetWindowInfo(top);
      if (info.className == ContentClassName && info.title == title) {
        return true;
      }
    }
    return false;
  }

  /// <summary>
  /// Whether JW Library's secondary window exists and is minimized.
  /// </summary>
  public static bool IsSecondaryWindowMinimized() {
    var h = new Windows.Win32.Foundation.HWND(FindSecondaryWindow());
    return !h.IsNull && PInvoke.IsIconic(h);
  }

  /// <summary>
  /// Brings the window back on screen without making it the active window, so the
  /// keyboard focus stays where it is. Used for the switches this application makes on
  /// its own; F9 uses SwitchTo.
  ///
  /// The window is topmost, so it still ends up in front of everything else on its
  /// monitor. Measured on JW Library 15.10.9: a minimized second display came back
  /// full screen and the foreground window did not change.
  /// </summary>
  /// <param name="bringBackHidden">
  /// Whether to bring back a window that Windows has hidden without minimizing it, which takes
  /// the keyboard focus (see BringContentBack). Only automatic restoring asks for that, so that
  /// taking the focus stays behind its option, its wait for Zoom's share picker and its limit.
  /// Otherwise such a window is left as it is.
  /// </param>
  public static void ShowWithoutActivating(IntPtr hWnd, bool bringBackHidden) {
    var h = new Windows.Win32.Foundation.HWND(hWnd);
    if (IsContentMissing(hWnd)) {
      if (bringBackHidden) {
        BringContentBack(hWnd);
      }
      return;
    }
    PInvoke.ShowWindow(h, Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
  }

  /// <summary>
  /// Brings back a window that is up without its content: minimizes it and restores it, which
  /// activates it. This takes the keyboard focus, which nothing else here does.
  ///
  /// Windows only shows the frame again and puts the content back in when the window is
  /// activated. Tried on the hidden frame, on JW Library 15.10.9: restoring it, and
  /// minimizing it and restoring it without activating it, both left it hidden, live in a
  /// meeting as well; minimizing it and restoring it with SW_RESTORE brought it back, and so
  /// did F9. Handing the foreground back afterwards was refused.
  /// </summary>
  private static void BringContentBack(IntPtr hWnd) {
    System.Diagnostics.Debug.WriteLine($"JW Library secondary window 0x{hWnd:X} is up without its content, bringing it back");
    var h = new Windows.Win32.Foundation.HWND(hWnd);
    PInvoke.ShowWindow(h, Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_MINIMIZE);
    PInvoke.ShowWindow(h, Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_RESTORE);
  }

  public bool IsTheRightWindow(SwitcherWindowInfo info, Purpose purpose) {
    // Only the frame. While the frame is minimized its content is a top level window with
    // the same title and no title bar, and where it happens to fill a monitor exactly, as
    // it would on a 1920x1080 primary monitor at 100% scaling, the checks below took it for
    // the secondary window. The frame was then never seen as minimized, and nothing
    // brought it back.
    if (info.className != FrameClassName) {
      return false;
    }

    // JW Library creates several windows for dual monitor.
    //
    // Both windows have the same class "ApplicationFrameWindow".
    //
    // Both windows can be made full screen, and have the WS_EX_TOPMOST flag, supposedly set internally.
    //
    // Detection strategy:
    // 1. If title is "Second Display ‎- JW Library" -> definitely secondary (has LEFT-TO-RIGHT MARK)
    // 2. If title is "JW Library":
    //    a. Check if window is fullscreen on its monitor (secondary display is always fullscreen)
    //    b. Fallback: check if window has no visible title bar
    //
    if (info.title == "Second Display ‎- JW Library") {
      // Second display has a unique name with LEFT-TO-RIGHT MARK unicode symbol
      System.Diagnostics.Debug.WriteLine($"IsTheRightWindow: hWnd=0x{info.hWnd:X} title='{info.title}' -> TRUE (Second Display title)");
      return true;
    }
    if (info.title != "JW Library") {
      return false;
    }

    // For windows with title "JW Library", check both criteria:
    // 1. Window is fullscreen on its monitor (secondary display is always fullscreen)
    // 2. Window has no visible title bar (secondary has no title bar, main does even when maximized)
    bool isFullscreen = IsWindowFullscreenOnMonitor(info.hWnd);
    bool hasVisibleTitleBar = HasVisibleTitleBar(info);

    // Require BOTH: fullscreen AND no visible title bar
    // This filters out maximized main window (which is fullscreen but HAS title bar)
    bool isSecondary = isFullscreen && !hasVisibleTitleBar;

    System.Diagnostics.Debug.WriteLine($"IsTheRightWindow: hWnd=0x{info.hWnd:X} title='{info.title}' isFullscreen={isFullscreen} hasVisibleTitleBar={hasVisibleTitleBar} -> {isSecondary}");
    return isSecondary;
    // if ((info.styleFlags & Win32Constants.WS_CAPTION) > 0 ) {
    //   return false;
    // }
    // return true;

    // if ((info.styleFlags & Win32Constants.WS_POPUP) != 0) {

    // FIXME: JW Library may occasionally starts in full screen mode,
    // possibly when the screen arrangement is swapped (secondary screen to the left).
    // In this case it is becoming harder to discriminate.

    //var toolbarFound = false;
    //var visibleToolbarFound = false;
    //while (true) {
    //  hWnd = PInvoke.FindWindowEx(hWndParent, new Windows.Win32.Foundation.HWND(hWnd), "ApplicationFrameTitleBarWindow", null as string);
    //  if (hWnd != IntPtr.Zero) {
    //    toolbarFound = true;
    //    if (PInvoke.IsWindowVisible(new Windows.Win32.Foundation.HWND(hWnd))) {
    //      visibleToolbarFound = true;
    //      break;
    //    }
    //  } else {
    //    break;
    //  }
    //}
    //if (toolbarFound) return true; // !visibleToolbarFound;
    //return false;
  }

  private bool HasVisibleTitleBar(SwitcherWindowInfo info) {
    Windows.Win32.Foundation.HWND hWndParent = new(info.hWnd);
    var hWnd = IntPtr.Zero;
    while (true) {
      hWnd = PInvoke.FindWindowEx(hWndParent, new Windows.Win32.Foundation.HWND(hWnd), "ApplicationFrameTitleBarWindow", null as string);
      if (hWnd != IntPtr.Zero) {
        if (PInvoke.IsWindowVisible(new Windows.Win32.Foundation.HWND(hWnd))) {
          return true;
        }
      } else {
        break;
      }
    }
    return false;
  }

  /// <summary>
  /// Checks if the window is fullscreen on its monitor (covers the entire monitor).
  /// The secondary display window is always fullscreen, while the main window is usually windowed.
  /// For minimized windows, checks the normal (restored) position.
  /// </summary>
  private bool IsWindowFullscreenOnMonitor(IntPtr hWnd) {
    const int tolerance = 50;
    var h = new Windows.Win32.Foundation.HWND(hWnd);

    // Get window placement to check if minimized and get normal position
    var placement = new Windows.Win32.UI.WindowsAndMessaging.WINDOWPLACEMENT();
    placement.length = (uint)System.Runtime.InteropServices.Marshal.SizeOf(placement);

    System.Drawing.Rectangle windowRect;

    if (PInvoke.GetWindowPlacement(h, ref placement)) {
      // Use rcNormalPosition for minimized windows, current rect for visible windows
      var normalPos = placement.rcNormalPosition;
      int width = normalPos.right - normalPos.left;
      int height = normalPos.bottom - normalPos.top;

      // Use normal position - this works for both minimized and visible windows
      windowRect = new System.Drawing.Rectangle(normalPos.left, normalPos.top, width, height);
    } else {
      // Fallback to current window rect
      windowRect = Win32Helpers.GetWindowRect(hWnd);
    }

    if (windowRect.IsEmpty || windowRect.Width < 100 || windowRect.Height < 100) {
      return false;
    }

    var monitor = MonitorService.GetMonitorFromWindow(hWnd);
    if (monitor == null) {
      return false;
    }

    bool isFullscreen = Math.Abs(windowRect.Width - monitor.Bounds.Width) <= tolerance &&
                        Math.Abs(windowRect.Height - monitor.Bounds.Height) <= tolerance;

    return isFullscreen;
  }

  public void SwitchTo(IntPtr hWnd) {
    var h = new Windows.Win32.Foundation.HWND(hWnd);

    // F9 is asked for by hand, so the content is brought back if it is out at this moment,
    // without waiting to see whether it comes back by itself.
    if (IsContentOut(hWnd)) {
      BringContentBack(hWnd);
    }
    PInvoke.ShowWindow(h, Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_RESTORE);
    PInvoke.ShowWindow(h, Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_SHOW);
    PInvoke.SetForegroundWindow(h);

    // User32ExLib.SetForegroundWindow(hWnd);
    //  0 - HWND_TOP
    //  1 - HWND_BOTTOM
    // -2 - HWND_NOTOPMOST
    // -1 - HWND_TOPMOST
    //var hWndInsertAfter = new Windows.Win32.Foundation.HWND(-2);

    //if (PInvoke.SetWindowPos(h, hWndInsertAfter, 0, 0, 0, 0,
    //  Windows.Win32.UI.WindowsAndMessaging.SET_WINDOW_POS_FLAGS.SWP_NOSIZE
    //  | Windows.Win32.UI.WindowsAndMessaging.SET_WINDOW_POS_FLAGS.SWP_ASYNCWINDOWPOS
    //  | Windows.Win32.UI.WindowsAndMessaging.SET_WINDOW_POS_FLAGS.SWP_NOMOVE
    //  | Windows.Win32.UI.WindowsAndMessaging.SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW
    //  | Windows.Win32.UI.WindowsAndMessaging.SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
    //  )) {
    //}
  }
  
  /// <summary>
  /// Detects the monitor location of the JW Library secondary window and stores it for auto-positioning.
  /// Only updates the stored location if the window is visible and has a reasonable size (not minimized/hidden).
  /// </summary>
  /// <param name="hWnd">Handle to the JW Library secondary window</param>
  private void DetectAndStoreMonitorLocation(IntPtr hWnd) {
    System.Diagnostics.Debug.WriteLine($"DetectAndStoreMonitorLocation called for hWnd=0x{hWnd:X}");
    try {
      var h = new Windows.Win32.Foundation.HWND(hWnd);

      // Get window rect first to show in debug output
      var windowRect = Win32Helpers.GetWindowRect(hWnd);
      System.Diagnostics.Debug.WriteLine($"JW Library window rect: X={windowRect.X}, Y={windowRect.Y}, W={windowRect.Width}, H={windowRect.Height}");

      // Check if window is minimized using GetWindowPlacement
      var placement = new Windows.Win32.UI.WindowsAndMessaging.WINDOWPLACEMENT();
      placement.length = (uint)System.Runtime.InteropServices.Marshal.SizeOf(placement);
      bool gotPlacement = PInvoke.GetWindowPlacement(h, ref placement);
      System.Diagnostics.Debug.WriteLine($"GetWindowPlacement result: {gotPlacement}, showCmd: {placement.showCmd}");

      if (gotPlacement) {
        var showCmd = placement.showCmd;
        // Skip if window is in any minimized or hidden state
        if (showCmd == Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_HIDE ||
            showCmd == Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_SHOWMINIMIZED ||
            showCmd == Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_MINIMIZE ||
            showCmd == Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_SHOWMINNOACTIVE ||
            showCmd == Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_FORCEMINIMIZE) {
          System.Diagnostics.Debug.WriteLine($"JW Library window is minimized/hidden (showCmd={showCmd}) - skipping monitor detection");
          return;
        }
      }

      // Validate the window rect - minimized windows are often at (-32000, -32000)
      // or have tiny/zero dimensions
      if (windowRect.IsEmpty || windowRect.Width < 100 || windowRect.Height < 100) {
        System.Diagnostics.Debug.WriteLine($"JW Library window has invalid size ({windowRect.Width}x{windowRect.Height}) - skipping monitor detection");
        return;
      }

      // Check for off-screen position (minimized windows are typically at -32000, -32000)
      if (windowRect.X < -10000 || windowRect.Y < -10000) {
        System.Diagnostics.Debug.WriteLine($"JW Library window is at off-screen position ({windowRect.X}, {windowRect.Y}) - skipping monitor detection");
        return;
      }

      // Get the monitor that contains this JW Library window
      var monitor = MonitorService.GetMonitorFromWindow(hWnd);

      if (monitor == null) {
        System.Diagnostics.Debug.WriteLine("Could not get monitor from JW Library window");
        return;
      }

      System.Diagnostics.Debug.WriteLine($"STORING target monitor: {monitor.Bounds}");
      // Store this as the target monitor for Zoom auto-positioning
      TargetMonitorTracker.SetJWLibraryTargetMonitor(monitor);
    } catch (Exception ex) {
      System.Diagnostics.Debug.WriteLine($"Error detecting JW Library monitor: {ex.Message}");
      // Don't throw - this is not critical functionality
    }
  }

  public void OtherSwitchedBefore(IntPtr hWnd) {
    // Detect and store the monitor location BEFORE minimizing the window
    DetectAndStoreMonitorLocation(hWnd);
    
    var h = new Windows.Win32.Foundation.HWND(hWnd);
    PInvoke.ShowWindow(h, Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_MINIMIZE);
  }

  public void OtherSwitchedAfter(IntPtr hWnd) {
  }

}

