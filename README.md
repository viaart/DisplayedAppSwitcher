# Displayed App Switcher

Appears as a system tray icon: ![](https://user-images.githubusercontent.com/8169082/158886879-f4c15271-7a35-477d-9edc-95f6185cb5f6.png) when run.

This tool manages which app — JW Library or Zoom — appears on the second monitor. When switching to Zoom, it _moves_ (can be turned off) Zoom's secondary window to that monitor enlarging it to full screen and minimizes JW Library; switching back restores the previous state.

* Supported OS:
  * Windows 11 (64bit)
  * Windows 10 (64bit)
* Runtime: **.NET 8.0 (LTS)** - the runtime is embedded, so .NET does not need to be installed separately.

## Installation

* Download the latest release from the [Releases](https://github.com/viaart/DisplayedAppSwitcher/releases) section - the `DisplayedAppSwitcher_<version>_Setup.exe` file.
* Run the `Setup` file and follow installation prompts.
* Run the ![](https://user-images.githubusercontent.com/8169082/158886879-f4c15271-7a35-477d-9edc-95f6185cb5f6.png) Displayed App Switcher either from the desktop link, or the Start menu.
* (Optional) Make the tray icon always visible for easy access:
  * Drag the icon from the hidden icons popup onto the system tray.
  * Or search for "Control which system tray icons appear on the taskbar" setting and toggle the switch.

## Update

* The tool notifies you when a new version is available.
  * Auto-updating is coming soon.
* Uninstall this tool when it's no longer needed.

## Usage 

The **Displayed App Switcher** icon ![Icon16x16](https://user-images.githubusercontent.com/8169082/158886879-f4c15271-7a35-477d-9edc-95f6185cb5f6.png) sits in the system tray when run. There is a context menu with available commands that becomes visible when right clicking on the tray icon.

Currently the shortcuts are assigned as follows:

* Switch to the next:
    * `Ctrl-NumPad 0`
    * Double click the tray icon.
* Switch to JW Library:
    * `Ctrl-NumPad 1`
    * `F9`
* Switch to Zoom:
    * `Ctrl-NumPad 2`
    * `F10`

### Options

Right-click the tray icon and navigate to the **Options** submenu to access additional settings:

![Options submenu](Resources/Screenshots/new-features.png)

* **Auto-position Secondary Zoom Window** - When enabled, automatically moves the secondary Zoom window to the secondary monitor if it appears on the wrong display. This is useful because Zoom's secondary window tends to appear on the primary monitor after starting or joining a meeting. While JW Library is selected, it also keeps the hidden Zoom window away from the secondary monitor, so Zoom does not bring it up there when a screen share stops.
* **Auto-hide New Secondary Zoom Window** - When enabled, hides the secondary Zoom window whenever a new one appears, such as when a meeting starts, after a reconnect, or when Zoom restarts. While JW Library is selected it is also hidden every time Zoom brings it back, such as when a screen share stops, so it only stays up after you press `F10`. A small notification confirms the window was hidden.
* **Auto-restore JW Library Secondary Window** - When enabled, brings JW Library's secondary window straight back if something minimizes it or empties it during a Zoom meeting, such as when a meeting starts or a screen share starts or stops. It only acts while JW Library is the selected app, so `F10` still switches to Zoom as usual. A small notification confirms the window was restored.

## Setup

### JW Library

Make sure to turn on "Play video on a second display" in the settings in the JW Library app. Switching it off and back on helps to resolve some secondary window disappearance issues.

### Zoom

To access Zoom settings, right-click the Zoom tray icon and select "Settings", or click on the Zoom main window and look for the settings (gear) icon.

Under the "Meetings & webinars":

- [x] "Use dual monitors"
  > [!WARNING] If you don't enable dual monitors, pressing `F10` does nothing and a notification says that Zoom's secondary window is not available, a sign that the setting was not turned on. This tool is unnecessary if you don't use dual monitors, so make sure to turn it on.
- "Enter full screen automatically":
  - [ ] Leave off if you are planning on using the Auto-Positioning feature
  - [x] Check on if you prefer to have the secondary Zoom window go full screen automatically when joining a meeting.
- [x] "Always show meeting controls"

![Zoom Recommended Settings](Resources/Screenshots/zoom-recommended-settings.gif)

  
“Use dual monitors” does not change behavior during the meeting, so it is vital to start or join with the “Use dual monitors” turned on beforehand.

> Currently Zoom completely disables participants video grid during sharing in the “Use dual monitors” mode, there is no Side-by-side setting available.

If you switch to Zoom using this utility before starting the Zoom's meeting, Zoom's window that is internally designated for the dual screen will show up as a blank canvas. This is totally harmless and is easily fixed by starting the meeting or tapping `F9`.

Initially Zoom's dual monitor window needs to be dragged to the secondary monitor and double clicked, anywhere inside the window, to make it full screen. It has no meeting controls, which makes it distinguishable from the other Zoom windows. Double clicking has to be done every time the Zoom starts or joins a meeting, if "Enter full screen automatically when starting or joining a meeting" is not checked in the settings.

During initial setup, other Zoom controls and windows may need to be moved to the desired locations, including share screen toolbar, but Zoom seems to remember at least the monitors on which the controls should stay, so this is a one time action.

## Problem Description

1. Although the Zoom application supports dual-monitor mode, screen sharing is problematic when JW Library and Zoom, in full screen mode, are being used on the secondary display(s). When the screen share begins, Zoom’s secondary window jumps to the primary screen and completely covers it. This makes it difficult to access the JW Library app to play media.

2. Moreover, when screen sharing is done, Zoom window doesn't restore itself to the secondary screen behind the JW Library window.

3. When JW Library crashes, a Zoom participant may accidentally show on the wall screens.

4. Most of the time, JW Library should be seen on the secondary monitor, but Zoom's window tends to cover it due to some Z-sorting or window priority issues. JW Library's second window may suddenly go to a minimized mode when Share Screen is initiated.

5. It can be cumbersome to use the Windows Taskbar to switch between the two apps, since there are multiple icons for both JW Library and Zoom pinned to the Taskbar. Attempts to find the right window create unnecessary pauses, or misclicks. Ideally, a well known keyboard shortcut to quickly perform the switch would help, but none of them are provided by either Zoom or JW Library.

## Solution Overview

This tool completely hides the secondary Zoom window from the system when requested to switch to JW Library with `F9`. In fact the toolbar icon that corresponds to it also disappears. If JW Library crashes or minimizes, Zoom participant does not show on the second monitor. When switching back to Zoom with `F10`, **Displayed App Switcher** restores the hidden Zoom window to its previous visible state. 

An attempt to share screen with the hidden secondary Zoom window also helps, as there is nothing to move to the main screen, as otherwise happens when it is not hidden. Zoom window stays hidden and waits to be shown back. When requested to be shown, Zoom window automatically retains its full screen mode without any additional action. The tool simultaneously minimizes the secondary JW Library window to improve predictability. This tool never attempts to hide JW Library's secondary window (and in fact it does not seem to be possible).

**Displayed App Switcher** is _not_ maintaining the state of the applications constantly, but instead only once during an actual request. This is to avoid too much meddling into the behavior of both applications.

> [!WARNING]
> The exceptions are three optional features, and both automatic ones also check about twice a second during a meeting. **Auto-hide New Secondary Zoom Window** is told by Windows the moment a Zoom meeting window appears, and also checks about twice a second. If the secondary window is on screen when it should not be, it performs the same switch `F9` performs. The window you bring up yourself with `F10` is left alone. **Auto-restore JW Library Secondary Window** is told by Windows whenever a window is minimized, and when it is JW Library's secondary window during a Zoom meeting, it performs that same `F9` switch. It also brings the window back when it finds it down without having been told, as described under How Auto-restoring Works. **Auto-position Secondary Zoom Window** checks about twice a second, while JW Library is selected, that the Zoom window it has hidden is not on the shared monitor.

## Still needed?

I evaluate the necessity of this tool as Zoom and JW Library receive updates. So far, the behavior remains unchanged.

Ideally, Zoom will eventually address the secondary window jumping issue, and JW Library will provide a more reliable way to stay on top when other applications compete for focus. If these improvements are made, **Displayed App Switcher** will no longer be needed.

## Tested Versions

### Windows

* **Windows 10 (64bit) / 11 (64bit)**

### JW Library and Zoom Workspace

| Displayed App Switcher | JW Library        | Zoom Workspace |
| ---------------------- | ----------------- | -------------- |
| `v1.7.4`               | 15.10.9 (1008520) | 7.2.5 (51704)  |
| `v1.7.3`               | 15.10.9 (1008520) | 7.2.5 (51704)  |
| `v1.7.2`               | 15.10.9 (1008520) | 7.2.5 (51704)  |
| `v1.6.0`               | 15.9.36 (893824)  | 7.1.8 (46825)  |
| `v1.5.1`               | 15.7.36 (795978)  | 7.0.2 (34412)  |
| `v1.4.0`               | 15.6.59 (749930)  | 6.7.2 (26346)  |
| `v1.3.3`               | 15.2.54 (588452)  | 6.3.11 (60501) |
| `v1.3.2`               | 15.0.398 (536532) | 6.2.7 (49583)  |
| `v1.3.1`               | 14.3.45 (429479)  | 6.0.11 (39959) |

## TODO

The following things could be done to improve the tool:

- [X] Monitor for new Zoom PID in case it crashes to restore the last state (instead implemented as Auto-hide New Secondary Zoom Window as the biggest of the bad things that might ever happen).
- [ ] Auto Building.
- [x] Auto Update.
- [x] Notification Of New Versions.
- [ ] Custom keyboard shortcuts.
- [x] Different behaviors depending on JW Library / Zoom versions.
- [ ] Turn it into a universal tool with configurations.
- [x] Sign the installer to eliminate security warnings during download and installation.

## Changelog

- v1.7.4
  - Keep the hidden secondary Zoom window off the shared screen. `F9` and automatic hiding now also move it to the screen with Zoom's main window, so if Zoom brings it back when a screen share stops, the audience does not see it. `F10` moves it back before showing it. This is part of **Auto-position Secondary Zoom Window**; with that option off, the window is not moved
  - Keep it off the shared screen on slow computers too, where Zoom may still be arranging its windows while the window is being hidden and put it back there
  - `F10` now puts Zoom on the shared screen even if JW Library was already minimized
  - `F10` keeps JW Library on the shared screen until Zoom's window is in place, so the audience does not look at the desktop while Zoom is busy
  - Bring JW Library back when it goes from the shared screen as a meeting starts. When Zoom makes its window on the shared screen the active one, Windows hides JW Library without minimizing it, which nothing noticed before; now automatic restoring brings it back, and so does `F9`. This restore takes the keyboard focus, because Windows only shows JW Library again once it is the active window
  - Bring JW Library back when it is minimized just as a meeting starts, or was already minimized when the meeting started. Before, a minimize in the moment before Zoom marks the meeting as started was never undone
  - Never take JW Library's hidden picture for its secondary window. On a computer whose main screen is 1920x1080 at 100% scaling this could happen whenever JW Library was minimized, and automatic restoring then did not bring it back
- v1.7.3
  - Tell Zoom's two windows apart by what they contain instead of by their titles. It now works in any Zoom language, and Zoom's main window, the one with the meeting controls, is never shown, hidden or moved
  - `F10` gives the same result whenever it is pressed. Before a meeting it shows only the secondary Zoom window, and that window is no longer hidden when the meeting then starts. Before, `F10` at the wrong moment could bring up Zoom's main window and move it to the shared screen
  - When Zoom's secondary window is not available, for example with "Use dual monitors" off, `F10` leaves JW Library on the screen and says so, instead of minimizing it
  - Bringing JW Library back automatically no longer takes the keyboard focus, so it does not interrupt choosing what to share in Zoom
  - Bring JW Library back when a screen share starts even if it kept being minimized while Zoom's share picker was open. Before, automatic restoring paused for a minute at exactly that point, and the share ran with JW Library minimized
- v1.7.2
  - Keep your **Options** choices when updating. Until now every update switched all three options back on. The Tips window still appears once after every update
  - Pressing `F10` before a meeting starts now shows only Zoom's secondary window, and no longer also the window that becomes the meeting controls
  - A Zoom window brought up with `F10` now stays up when **Auto-hide New Secondary Zoom Window** is switched on while that window is not on screen for a moment. Before, it was hidden the next time it appeared and JW Library was brought up instead
- v1.7.1
  - Fix the secondary Zoom window coming back on the shared screen when a screen share stops, and staying there until `F9`. While JW Library is selected it is now hidden every time it appears; it only stays up after `F10`
  - Hide it the moment it appears, instead of at the next check up to half a second later
  - Never hide Zoom's meeting controls window, even in the moment while Zoom is still building it
  - When switching back to JW Library, show it before hiding Zoom, so the shared screen shows JW Library straight away even while Zoom is busy
  - Hiding the Zoom window while JW Library is already showing no longer moves the keyboard focus, and the notification appears at most every 10 seconds
  - Automatic restoring of JW Library resumes a minute after it pauses, and notifications never appear on the shared screen
- v1.7.0
  - Add automatic restoring of JW Library's secondary window when something minimizes it during a Zoom meeting, such as when a screen share starts or stops. It is restored exactly as tapping `F9` does, and `F10` still switches to Zoom as usual
  - Stop restoring and show a notification if the window keeps being minimized again straight away, instead of flickering the shared screen
  - Tips window now covers all three Options entries
- v1.6.0
  - Add automatic hiding of the secondary Zoom window whenever a new one appears, such as when a meeting starts, after a reconnect, or when Zoom restarts. JW Library is brought back at the same time, exactly as tapping `F9` does
  - A window brought up with `F10` is left alone, so the feature never competes with switching by hand
  - Show a brief notification when the secondary Zoom window has been hidden automatically, on a monitor that is not the shared one
  - Tips window is now reachable at any time from `About... > Tips`, and its "Do not show again" checkbox can be unticked again
  - Tips window now reappears only when its content changes, instead of after every release
- v1.5.1
  - Fix auto-positioning to resize Zoom's secondary window to fill the screen even when it is already on the correct monitor
- v1.5.0
  - Setup is now signed and trusted by Microsoft
  - Upgraded to .NET 8.0 — the runtime is now embedded, so .NET no longer needs to be installed separately
  - Updated dependencies
  - Installation moved to AppData to avoid falsely reported completed upgrades and no longer requires administrator privileges
  - Minor Improvements
    - Updated README with current Zoom screenshots and up-to-date instructions
- v1.4.1
  - Fix auto-positioning to be more precise by looking for JW Library's secondary window more carefully
- v1.4.0
  - Add support for Zoom 6.7.2
  - Add automatic positioning of the secondary Zoom window to the secondary monitor if it is not there
- v1.3.3
  - Updated logic to discover new versions of JW Library
- v1.3.2
  - Implement new logic to address naming changes in JW Library
- v1.3.1
  - Make setup show uninstall dialog of the previous version instead of a doing it quietly
- v1.3.0
  - Check for updates upon wake up from hibernation or sleep
- v1.2.0
  - Update for Zoom Workspace
  - Check for new versions with menu and when the app starts
- v1.0.4 - Change keys `F5` & `F6` shortcuts to `F9` & `F10` as `F5` is clashing with the refreshing command
- v1.0.3 - Fix Zoom simply flashing when asked to go to the fore
- v1.0.2 - Filter out third Zoom window when the meeting is not running
- v1.0.0.1 - Singleton - only one app allowed to run at a time

## How Auto-positioning Works

Zoom's secondary window almost always appears on the wrong monitor (typically the primary one) after starting or joining a meeting. The auto-position feature solves this by detecting where JW Library's secondary window is displayed and moving Zoom's secondary window to that same monitor.

Here's what happens when you press `F10` (switch to Zoom):

1. The tool finds JW Library's secondary window and detects which monitor it's on.
2. If auto-positioning is enabled, the tool moves Zoom's secondary window to that monitor in full-screen mode.

This detection happens fresh every time you press `F10`, ensuring both applications always use the same "presentation" monitor without manual intervention.

When you press `F9` (switch to JW Library), or when the tool hides Zoom's secondary window by itself, the window is also moved, while hidden, to the monitor with Zoom's main window. Zoom tends to bring its hidden secondary window back when a screen share stops. If it does, the window should appear on your own screen and not in front of the audience, where **Auto-hide New Secondary Zoom Window** then hides it again. If Zoom's main window is on the shared monitor itself, another monitor is used, the primary one first.

On a slow or busy computer Zoom may still be arranging its windows at that moment and put the hidden window back on the shared monitor. While JW Library is selected the tool checks for that about twice a second and moves the window away again, up to five times in a row.

`F10` moves the window back before showing it, and JW Library stays on the shared monitor until that is done.

With the option switched off, the tool never moves Zoom's secondary window: `F9` only hides it, and `F10` shows it where it was.

Take note of the following:

* **Never minimize the main Zoom window**, otherwise the secondary Zoom window will also be restored from its hidden state when Zoom is asked to Exit Minimized Video - and this will cover the JW Library on the secondary screen. If that happened by accident, tap `F9` to return to a JW Library mode.
* If Zoom accidentally crashes, it will restore itself, and rejoin the meeting as Host. At that moment Zoom's secondary window will take over. The **Auto-hide New Secondary Zoom Window** option handles this for you. With it switched off, be ready to quickly tap `F9` while this is happening to prevent a random user being seen.
* If during an attempt to share screen JW Library accidentally hides, click `F9` to bring it back. This can be done even while the Share Screen dialog is up or right after starting the share. The video doesn't start playing until the secondary window is brought back to vision. The **Auto-restore JW Library Secondary Window** option does this for you.

## How Auto-hiding Works

Zoom does not keep one long-lived secondary window. It destroys and recreates its meeting windows every time a meeting starts, every time the connection drops and recovers, and every time Zoom restarts after a crash. Each rebuild puts the secondary window back on screen, where the audience can see it until someone taps `F9`.

Zoom also brings back the secondary window it already has. In a real meeting it re-shows it on the shared screen every time a screen share stops.

The auto-hide feature watches for both. Windows tells it the moment a Zoom meeting window appears, and as a backstop it also looks about twice a second. When the secondary window is on screen and should not be, it makes the same switch as pressing `F9`, then shows a short notification.

Running the full switch matters. Pressing `F10` to move to Zoom minimizes JW Library's secondary window, so simply hiding the Zoom window would leave the shared monitor showing the desktop. Instead the tool hides Zoom's secondary window and brings JW Library's secondary window back at the same time, as `F9` does. The one difference from `F9` is that the keyboard focus stays where you have it. For the same reason, if Windows has hidden JW Library without minimizing it (see How Auto-restoring Works), auto-hiding leaves it to **Auto-restore JW Library Secondary Window**, since bringing it back then takes the keyboard focus.

Two more details are worth knowing:

1. The secondary Zoom window only appears when you press `F10`. While JW Library is selected, every appearance is hidden, even when it is the same window coming back. After `F10` the tool remembers the window you brought up and leaves it alone, so the feature never fights your own switching; only a newly created window, after a reconnect or a Zoom restart, is hidden then.
2. Zoom's main window, the one with the meeting controls, is never touched. The tool tells Zoom's two windows apart by what they contain, not by their titles, so it works in any Zoom language and at any moment: before a meeting, during it and around a screen share. While Zoom is building its windows there is a brief moment where the two cannot yet be told apart; nothing is shown, hidden or moved until that moment has passed.

The notification never appears on the monitor that shows JW Library's secondary window, since that is the monitor being shared.

## How Auto-restoring Works

On some computers JW Library's secondary window minimizes itself when a Zoom screen share starts, and sometimes again when it stops, leaving the shared monitor showing the desktop until someone taps `F9`. It does not happen on every computer, and it is not caused by this tool: the only time this tool minimizes JW Library is when you switch to Zoom.

The auto-restore feature asks Windows to report every window that gets minimized. When JW Library's secondary window is one of them, the tool waits a tenth of a second, checks the window is still down, and then brings it back and hides Zoom's secondary window, as `F9` does, followed by a short notification. Unlike `F9` it does not take the keyboard focus, so it does not interrupt you while you are choosing what to share in Zoom.

JW Library's window can also go from the screen without being minimized. Windows draws a frame for it and puts JW Library's picture inside. When a meeting starts, Zoom shows its secondary window on the shared monitor and makes it the active window, and Windows then hides JW Library's frame and takes the picture out, while the frame still counts as open. Nothing tells the tool about this, so during a meeting it also looks about twice a second. When JW Library has been hidden like this for more than a moment, it brings it back, and `F9` does the same.

Windows only shows JW Library again once its window is made the active window, so this is the one case where automatic restoring takes the keyboard focus. It waits while Zoom's share picker is open, and after three tries it stops and shows a notification asking you to tap `F9`. Nothing else in the tool brings JW Library back in this case on its own, so with this option switched off, tap `F9`.

The same check covers a minimize that comes just as a meeting starts. Zoom marks the meeting as started a moment after it shows its windows, and a minimize in between used to be passed over for good. It also means that if JW Library's window is minimized when a meeting starts, it is brought back then.

It only acts when all of these are true:

1. JW Library is the selected app, meaning your last switch was `F9` (or an automatic hide of Zoom). Pressing `F10` minimizes JW Library on purpose, and that is left alone.
2. A Zoom meeting is in progress. Outside a meeting nothing is being shared, so minimizing JW Library, for example with `Win+D`, works as normal.
3. It is not fighting something. If the window is minimized again within a few seconds of being restored, three times in a row, the tool stops bringing it back at once, so the shared screen does not flicker, and shows a notification. It then waits until Zoom's share picker has closed, and a couple of seconds since its last try, and brings the window back again; it keeps doing that until the window stays up. Tapping `F9` or `F10` starts it afresh straight away.

> [!NOTE] The window cannot be made truly unminimizable. Windows lets any program minimize any window, and refusing it would mean injecting code into a Windows system process that hosts JW Library's windows. Restoring it the moment it is minimized is the safe equivalent.

> [!TIP] To further improve reliability of switching, a physical device, such as Elgato "Stream Deck" can be obtained. Buttons on such a deck can be assigned to playback keyboard shortcuts, and with modified pictures & labels on the buttons make it even quicker to perform an action.

## Tips & tricks

### Zoom :: Green border removal

To eliminate the green border that sometimes surrounds the shared screen / window, remove the corresponding checkbox under the Zoom settings > Share Screen > Advanced.

![Green Border](Resources/Screenshots/zoom-remove-green-border.gif)

### Windows :: Disable window animation

Currently, this utility **minimizes** JW Library when showing the Zoom window and restores it back, which makes it transition visibly between the states. This animation can be disabled for all the windows in the system through the Advanced system settings:

* Start typing in Window search (Win+S): `Advanced System Settings` and select `View advanced system settings` (Control Panel) as soon as you see it.

* Go to `Advanced` Tab, and under the first box called `Performance`, click `Settings...`.

    ![](https://user-images.githubusercontent.com/8169082/159498065-cfe0aced-ae7e-4ffd-a08c-e45f0c370886.png)

* In the Performance Options, uncheck the `Animate windows when minimizing and maximizing`.

    ![](https://user-images.githubusercontent.com/8169082/159497943-e8f8c8eb-1a62-45a8-baf5-9e2781e4d3e3.png)

* Keep clicking OK until all the setting windows are closed.

## Build from source

To build from source, clone the repository and open `*.csproj` in "Microsoft Visual Studio 2022". Community Edition is enough to compile and use this open source project.

## New version release steps

### Release

* Ensure you are logged in to Azure CLI: `az login` (once per session).
* Abort running Displayed App Switcher, using Exit on its tray icon so the hotkeys unregister cleanly.
  * A running instance can hold a lock on the published executable while it is being signed. The release script checks for this and stops before changing anything.
* Commit the changes, but do not push yet.
  * The next step rewrites tracked files, so this is the checkpoint to return to if it fails.
* `mise run release`, enter the version number.
  * This will:
    * Check the Azure CLI login and pin `AZURE_TENANT_ID` to that account's tenant, so signing never falls back to an interactive browser login against the wrong tenant. If you are not logged in it stops here, before changing anything.
    * Update the version number in 3 files: `VERSION`, `InnoSetupScript.iss` and `DisplayedAppSwitcher.csproj`.
    * Call Publish through `dotnet` which outputs to `bin\Release\net8.0-windows\publish`.
    * Sign the published executable and DLL with Azure Trusted Signing.
    * Run `InnoSetupScript.iss` which outputs generated Setup to `Setup` folder (Setup exe and uninstaller are also signed).
    * Verify all signatures (exe, dll, and installer).
    * Write a `.sha256` checksum next to the generated Setup.
* `git commit -a --amend --no-edit` to fold the version bump into the commit.
  * `-a` matters: the release script rewrites the version files but does not stage them.
  * Keeps one commit per release, and makes the tag point at a commit whose version files match its name. Safe because nothing has been pushed yet.
* Tag the commit, `git tag v<version>`, then push both: `git push && git push --tags`.
* Release from the tag, uploading **both** files from the `Setup` folder:
  * `DisplayedAppSwitcher_<version>_Setup.exe`
  * `DisplayedAppSwitcher_<version>_Setup.exe.sha256`
