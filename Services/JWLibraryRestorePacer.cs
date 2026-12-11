namespace DisplayedAppSwitcher.Services;

/// <summary>
/// Decides when JW Library's secondary window may be brought back automatically, so
/// that the shared screen is neither left down nor flickered.
///
/// A minimize that follows one of our restores closely means something is minimizing
/// the window as fast as it comes back. The first few times the window is brought
/// straight back. After that the restores are held: until Zoom's share picker has
/// closed, which is when this happens on the computers where it happens at all, and
/// until a short delay has passed since the last attempt. They never stop.
///
/// Two earlier ways of doing this failed, both recorded against a real meeting with the
/// window minimized again 0.3s after each restore:
///   - Pausing for a minute after three quick rounds. The pause began just before the
///     screen share did, and the share ran with JW Library minimized until F9.
///   - Deciding whether the last restore had been undone at the moment of the next
///     attempt instead of at the moment of the minimize. While a restore is held the
///     clock keeps running, the last restore soon looks old, and the fight looks over:
///     three restores, a three second wait, three more, for as long as the picker
///     stayed open.
///
/// This class keeps no timer and touches no window. The caller tells it what happened
/// and when, which is what lets the timing be tested with a made up clock.
/// </summary>
public sealed class JWLibraryRestorePacer {

  // A minimize this soon after a restore counts as undoing it. Separate share starts
  // and stops are seconds apart and do not count.
  public static readonly TimeSpan QuickReminimizeWindow = TimeSpan.FromSeconds(3);

  // How many times in a row a restore may be undone before restores are held.
  public const int MaxQuickReminimizes = 3;

  // The least time between restores while they are being held.
  public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

  private DateTime lastRestore = DateTime.MinValue;
  private int quickReminimizeCount;

  /// <summary>
  /// Whether something keeps minimizing the window as fast as it is brought back.
  /// </summary>
  public bool IsFighting => quickReminimizeCount >= MaxQuickReminimizes;

  /// <summary>
  /// The window has just been minimized. Whether that undid one of our restores is
  /// judged here, when it happens, not when the next restore is made.
  /// </summary>
  public void NoteMinimized(DateTime now) {
    bool undidOurRestore = now - lastRestore < QuickReminimizeWindow;
    quickReminimizeCount = undidOurRestore ? quickReminimizeCount + 1 : 0;
  }

  /// <summary>
  /// Whether the window may be brought back at this moment.
  /// </summary>
  public bool MayRestore(DateTime now, bool sharePickerOpen) {
    if (!IsFighting) {
      return true;
    }
    return !sharePickerOpen && now - lastRestore >= RetryDelay;
  }

  /// <summary>
  /// The window has just been brought back.
  /// </summary>
  public void NoteRestored(DateTime now) {
    lastRestore = now;
  }

  /// <summary>
  /// Forgets everything. Any switch the user makes by hand is a fresh start.
  /// </summary>
  public void Reset() {
    lastRestore = DateTime.MinValue;
    quickReminimizeCount = 0;
  }
}
