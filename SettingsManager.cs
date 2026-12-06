using DisplayedAppSwitcher.Properties;
using System.Reflection;

namespace DisplayedAppSwitcher;

/// <summary>
/// Centralized settings management with thread-safe access to user settings.
/// </summary>
public static class SettingsManager {

    private static readonly object _lockObject = new();

    /// <summary>
    /// Gets the current application version in short format (Major.Minor.Build).
    /// </summary>
    public static string CurrentVersion {
        get {
            try {
                var version = Assembly.GetExecutingAssembly().GetName().Version;
                if (version != null) {
                    return $"{version.Major}.{version.Minor}.{version.Build}";
                }
            } catch { }
            return "0.0.0";
        }
    }
    
    /// <summary>
    /// Gets whether auto-positioning of Zoom window is enabled.
    /// </summary>
    public static bool GetAutoPositionEnabled() {
        lock (_lockObject) {
            return Settings.Default.AutoPositionZoomWindow;
        }
    }
    
    /// <summary>
    /// Sets whether auto-positioning of Zoom window is enabled.
    /// </summary>
    /// <param name="enabled">True to enable auto-positioning, false to disable</param>
    public static void SetAutoPositionEnabled(bool enabled) {
        lock (_lockObject) {
            Settings.Default.AutoPositionZoomWindow = enabled;
            SaveSettings();
        }
    }
    
    /// <summary>
    /// Gets whether newly appeared secondary Zoom windows are hidden automatically.
    /// </summary>
    public static bool GetAutoHideZoomSecondaryWindowEnabled() {
        lock (_lockObject) {
            return Settings.Default.AutoHideZoomSecondaryWindow;
        }
    }

    /// <summary>
    /// Sets whether newly appeared secondary Zoom windows are hidden automatically.
    /// </summary>
    /// <param name="enabled">True to enable auto-hiding, false to disable</param>
    public static void SetAutoHideZoomSecondaryWindowEnabled(bool enabled) {
        lock (_lockObject) {
            Settings.Default.AutoHideZoomSecondaryWindow = enabled;
            SaveSettings();
        }
    }

    /// <summary>
    /// Gets whether JW Library's secondary window is restored automatically when
    /// something minimizes it during a Zoom meeting.
    /// </summary>
    public static bool GetAutoRestoreJWLibrarySecondaryWindowEnabled() {
        lock (_lockObject) {
            return Settings.Default.AutoRestoreJWLibrarySecondaryWindow;
        }
    }

    /// <summary>
    /// Sets whether JW Library's secondary window is restored automatically when
    /// something minimizes it during a Zoom meeting.
    /// </summary>
    /// <param name="enabled">True to enable auto-restoring, false to disable</param>
    public static void SetAutoRestoreJWLibrarySecondaryWindowEnabled(bool enabled) {
        lock (_lockObject) {
            Settings.Default.AutoRestoreJWLibrarySecondaryWindow = enabled;
            SaveSettings();
        }
    }

    /// <summary>
    /// Loads settings from the user configuration file.
    /// </summary>
    public static void LoadSettings() {
        lock (_lockObject) {
            try {
                Settings.Default.Reload();
            } catch (System.Configuration.ConfigurationErrorsException) {
                // Handle corrupted settings file by resetting to defaults
                ResetToDefaults();
            }
        }
    }
    
    /// <summary>
    /// Saves current settings to the user configuration file.
    /// </summary>
    public static void SaveSettings() {
        lock (_lockObject) {
            try {
                Settings.Default.Save();
            } catch (System.Configuration.ConfigurationErrorsException) {
                // Log error but don't throw - settings will use defaults
                // TODO: Add logging when logging infrastructure is available
            }
        }
    }
    
    /// <summary>
    /// Resets all settings to their default values.
    /// </summary>
    public static void ResetToDefaults() {
        lock (_lockObject) {
            try {
                Settings.Default.Reset();
                // Reset puts UpgradeRequired back to true. Left like that, the next start
                // would copy the previous version's values over whatever the user has
                // chosen since this reset.
                Settings.Default.UpgradeRequired = false;
                SaveSettings();
            } catch (System.Configuration.ConfigurationErrorsException) {
                // If reset fails, manually set known defaults
                Settings.Default.AutoPositionZoomWindow = true;
                Settings.Default.AutoHideZoomSecondaryWindow = true;
                Settings.Default.AutoRestoreJWLibrarySecondaryWindow = true;
                Settings.Default.UpgradeRequired = false;
            }
        }
    }

    /// <summary>
    /// Carries the user's option choices over from the previous version, the first time
    /// a new version starts.
    ///
    /// The settings file lives in a folder named after the version, so a new version
    /// starts with no file of its own. Without this every update put the three options
    /// back to enabled, whatever the user had chosen.
    ///
    /// Only the options are carried over. Two values are deliberately left behind:
    ///   - The Tips dismissal. The Tips window is meant to appear after every release,
    ///     so "Do not show again" lasts until the next update, not for ever.
    ///   - The update postponement. It belonged to the update that has now been
    ///     installed, and would otherwise delay the check for the one after it.
    ///
    /// UpgradeRequired is true until this has run once for the current version. Upgrade
    /// copies the values of the newest older version into this version's file; with no
    /// older version it does nothing.
    ///
    /// Nothing is copied when this version already has a settings file. A file can
    /// exist without the flag in it: one written by a build of the same version from
    /// before this was added. Copying then put the older version's values over the
    /// newer ones, which reset a dismissed Tips window the first time this was tried.
    /// </summary>
    private static void CarryOverFromPreviousVersion() {
        if (!Settings.Default.UpgradeRequired) {
            return;
        }

        if (IsFirstRun()) {
            try {
                Settings.Default.Upgrade();
                Settings.Default.TipsLastDismissedRevision = 0;
                Settings.Default.UpdatePostponedUntil = DateTime.MinValue;
            } catch (System.Configuration.ConfigurationErrorsException) {
                // The previous version's file cannot be read. This version starts from
                // the defaults, and the flag below stops the attempt being repeated on
                // every start.
            }
        }

        Settings.Default.UpgradeRequired = false;
        SaveSettings();
    }
    
    /// <summary>
    /// Initializes settings on application startup.
    /// Handles migration from previous versions if needed.
    /// </summary>
    public static void InitializeSettings() {
        lock (_lockObject) {
            try {
                // First, so that everything below sees the user's own values.
                CarryOverFromPreviousVersion();

                // Check if this is the first run or settings need upgrade
                if (Settings.Default.AutoPositionZoomWindow == false && IsFirstRun()) {
                    // This might be a fresh install, set default to true
                    Settings.Default.AutoPositionZoomWindow = true;
                    SaveSettings();
                }
                
                LoadSettings();
            } catch (System.Configuration.ConfigurationErrorsException) {
                ResetToDefaults();
            }
        }
    }
    
    /// <summary>
    /// Determines if this is the first run of the application.
    /// This is a simple heuristic and could be enhanced with version tracking.
    /// </summary>
    private static bool IsFirstRun() {
        // Simple check - if the setting file doesn't exist yet
        // This is a basic implementation that could be enhanced
        try {
            var userConfigPath = System.Configuration.ConfigurationManager.OpenExeConfiguration(
                System.Configuration.ConfigurationUserLevel.PerUserRoamingAndLocal).FilePath;
            return !System.IO.File.Exists(userConfigPath);
        } catch {
            return true; // Assume first run if we can't determine
        }
    }

    /// <summary>
    /// Which revision of the Tips content this build ships.
    ///
    /// The Tips window is shown after every release, on purpose: the dismissal is not
    /// carried over when updating (see CarryOverFromPreviousVersion), so "Do not show
    /// again" lasts until the next update.
    ///
    /// Within one installed version, the dismissal is recorded as this number.
    /// Incrementing it shows the window again to everyone who ticked "Do not show
    /// again", without waiting for a version change, which matters for a build that
    /// keeps its version, such as a local one. Nothing else needs renaming.
    ///
    /// History:
    ///   1  Auto-positioning
    ///   2  Auto-hiding, and the Options submenu gaining a second entry
    ///   3  Auto-restoring JW Library, the third Options entry
    /// </summary>
    public const int TipsContentRevision = 3;

    /// <summary>
    /// Gets the Tips revision that the user last dismissed. Zero means never dismissed.
    /// </summary>
    public static int GetTipsLastDismissedRevision() {
        lock (_lockObject) {
            return Settings.Default.TipsLastDismissedRevision;
        }
    }

    /// <summary>
    /// Records the Tips revision that the user has dismissed.
    /// </summary>
    /// <param name="revision">The revision to record as dismissed</param>
    public static void SetTipsLastDismissedRevision(int revision) {
        lock (_lockObject) {
            Settings.Default.TipsLastDismissedRevision = revision;
            SaveSettings();
        }
    }

    /// <summary>
    /// Determines if the Tips window should be shown.
    /// Returns true until the user dismisses the revision this build ships.
    /// A "less than" comparison rather than an equality check, so that a user who
    /// skipped several releases still sees the newest content exactly once.
    /// </summary>
    public static bool ShouldShowTips() {
        lock (_lockObject) {
            return Settings.Default.TipsLastDismissedRevision < TipsContentRevision;
        }
    }

    /// <summary>
    /// Marks the Tips content shipped by this build as dismissed.
    /// </summary>
    public static void DismissCurrentTips() {
        SetTipsLastDismissedRevision(TipsContentRevision);
    }

    /// <summary>
    /// Clears any dismissal, so the Tips window is shown again on the next start.
    /// </summary>
    public static void RestoreTips() {
        SetTipsLastDismissedRevision(0);
    }

    public static DateTime GetUpdatePostponedUntil() {
        lock (_lockObject) {
            return Settings.Default.UpdatePostponedUntil;
        }
    }

    public static void SetUpdatePostponedUntil(DateTime until) {
        lock (_lockObject) {
            Settings.Default.UpdatePostponedUntil = until;
            SaveSettings();
        }
    }

    public static bool IsUpdatePostponed() {
        return GetUpdatePostponedUntil() > DateTime.UtcNow;
    }
}
