using Windows.Win32;

namespace DisplayedAppSwitcher.Services;

/// <summary>
/// Finds Zoom's meeting windows and tells them apart, without reading their titles.
///
/// Zoom keeps two top level windows of the same class: the meeting control window and
/// the secondary (dual monitor) window. It creates both hidden when it starts, shows
/// them when a meeting starts, destroys them when the meeting ends and creates a fresh
/// hidden pair a few seconds later.
///
/// Titles are not used. Zoom translates them, and it rewrites them on its own: recorded
/// on Zoom 7.2.5, the control window went from "Zoom Workplace" to "Zoom Meeting" to
/// "Zoom participant ID: ..." and back within a quarter of a second as a meeting started.
///
/// What was recorded instead, on Zoom 7.2.5, with no meeting, in a meeting, during a
/// screen share, and while Zoom was rebuilding the pair after a meeting:
///   - Both windows contain a video container. That is what marks a window of this
///     class as one of the pair.
///   - Only the control window contains the control panel (the meeting toolbar). It is
///     there before a meeting and stays for the whole of a screen share, when Zoom hides
///     the control window. Everything else in the secondary window is also in the
///     control window, so the secondary window has no mark of its own.
///   - The control panel is hidden until a meeting starts, shown from then until the
///     meeting ends, including through screen shares. That is what marks a meeting.
///   - Styles, owner and window properties are the same for both windows.
/// </summary>
public static class ZoomMeetingWindows {

  public const string ClassName = "ConfMultiTabContentWndClass";
  public const string ControlPanelClassName = "ZPControlPanelClass";

  private const string VideoContainerClassName = "VideoContainerWndClass";
  private const string SharePickerClassName = "ZPShareEntranceClass";

  // The control panel and the video container sit two levels down.
  private const int SearchDepth = 3;

  /// <summary>
  /// Whether a Zoom meeting is currently running, on screen or not.
  /// </summary>
  public static bool IsMeetingInProgress() {
    foreach (var hWnd in MeetingWindows()) {
      var controlPanel = FindControlPanel(hWnd);
      if (controlPanel != IntPtr.Zero && IsShown(controlPanel)) {
        return true;
      }
    }
    return false;
  }

  /// <summary>
  /// Whether Zoom has any of its meeting windows, with or without a meeting running.
  /// </summary>
  public static bool AnyPresent() {
    return MeetingWindows().Count > 0;
  }

  /// <summary>
  /// The secondary windows: meeting windows without a control panel, but only while
  /// another meeting window has one. Empty otherwise.
  ///
  /// The lack of a control panel alone is not enough to tell them apart. The control
  /// window is without its panel for a moment while Zoom builds or rebuilds it (about
  /// 200ms after Zoom created the window, in the recording), and the window events this
  /// application listens to arrive within a millisecond, well inside that gap. On a
  /// test bench, the panel check alone hid the control window when it was shown a
  /// moment before its panel was added. Requiring a sibling that has the panel means
  /// nothing qualifies while Zoom is midway, so nothing is touched, and the next event
  /// or poll acts once Zoom has finished.
  ///
  /// The same answer is given with or without a meeting running, so a switch to Zoom
  /// does the same thing whenever it is asked for, and the control window is never the
  /// one that is shown, hidden or moved.
  /// </summary>
  public static List<IntPtr> FindSecondaryWindows() {
    var withoutPanel = new List<IntPtr>();
    var anyWithPanel = false;
    foreach (var hWnd in MeetingWindows()) {
      if (HasControlPanel(hWnd)) {
        anyWithPanel = true;
      } else {
        withoutPanel.Add(hWnd);
      }
    }
    return anyWithPanel ? withoutPanel : new List<IntPtr>();
  }

  /// <summary>
  /// Zoom's main meeting window, the one with the meeting controls, on screen or not.
  /// IntPtr.Zero if there is none, or while Zoom is still building it.
  /// </summary>
  public static IntPtr FindControlWindow() {
    return MeetingWindows().Find(HasControlPanel);
  }

  /// <summary>
  /// Whether the window owns Zoom's control panel, which only the meeting control window
  /// does. A window without one is not necessarily the secondary window: the control
  /// window is without its panel while Zoom builds it.
  /// </summary>
  public static bool HasControlPanel(IntPtr hWnd) {
    return FindControlPanel(hWnd) != IntPtr.Zero;
  }

  /// <summary>
  /// Whether Zoom's "choose what to share" window is on screen.
  /// </summary>
  public static bool IsSharePickerOpen() {
    var zeroHWND = new Windows.Win32.Foundation.HWND(IntPtr.Zero);
    var hWnd = IntPtr.Zero;
    while (true) {
      hWnd = PInvoke.FindWindowEx(zeroHWND, new Windows.Win32.Foundation.HWND(hWnd), SharePickerClassName, null as string);
      if (hWnd == IntPtr.Zero) {
        return false;
      }
      if (PInvoke.IsWindowVisible(new Windows.Win32.Foundation.HWND(hWnd))) {
        return true;
      }
    }
  }

  private static IntPtr FindControlPanel(IntPtr hWnd) {
    return Win32Helpers.FindChildWindow(hWnd, ControlPanelClassName, null, SearchDepth);
  }

  /// <summary>
  /// Whether the window itself is marked as shown. Unlike IsWindowVisible this does not
  /// depend on its parents, which matters during a screen share: Zoom hides the control
  /// window for the whole share, and its control panel inside stays marked as shown.
  /// </summary>
  private static bool IsShown(IntPtr hWnd) {
    var style = (uint)PInvoke.GetWindowLong(new Windows.Win32.Foundation.HWND(hWnd),
      Windows.Win32.UI.WindowsAndMessaging.WINDOW_LONG_PTR_INDEX.GWL_STYLE);
    return (style & Win32Constants.WS_VISIBLE) != 0;
  }

  /// <summary>
  /// Zoom's pair of meeting windows: top level windows of the meeting class that contain
  /// a video container. The second condition keeps out any other window Zoom may build
  /// on the same class.
  /// </summary>
  private static List<IntPtr> MeetingWindows() {
    var windows = new List<IntPtr>();
    var seen = new HashSet<IntPtr>();
    var zeroHWND = new Windows.Win32.Foundation.HWND(IntPtr.Zero);
    var hWnd = IntPtr.Zero;
    while (true) {
      hWnd = PInvoke.FindWindowEx(zeroHWND, new Windows.Win32.Foundation.HWND(hWnd), ClassName, null as string);
      // A repeat means the Z order moved while walking it; stop rather than go round.
      if (hWnd == IntPtr.Zero || !seen.Add(hWnd)) {
        return windows;
      }
      if (Win32Helpers.FindChildWindowRecursive(hWnd, VideoContainerClassName, null, SearchDepth)) {
        windows.Add(hWnd);
      }
    }
  }
}
