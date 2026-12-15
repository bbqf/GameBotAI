# Quickstart: Emulator management

**Feature**: 234-emulator-management | **Date**: 2026-12-15

## Automatic checks

Run these commands from the repository root. Each command must pass with no error.

```powershell
dotnet build "C:\src\GameBot\GameBot.sln" -c Debug
```

```powershell
dotnet test "C:\src\GameBot\tests\unit\GameBot.UnitTests.csproj" --filter "FullyQualifiedName~Emulators"
```

```powershell
dotnet test "C:\src\GameBot\tests\contract\GameBot.ContractTests.csproj" --filter "FullyQualifiedName~Emulators"
```

```powershell
npm --prefix "C:\src\GameBot\src\web-ui" run test -- EmulatorsPage SideNav MorePage navigation
```

Then run the full test suites. The refactor touches the ensure-emulator-running action, the device recovery, the
session restart, the account backups, and the game install, so their existing tests must pass with no change of the
expected results (SC-003).

## Manual test on LDPlayer (research R-016)

Use only new test instances. Do not change Monday, Exo, Farm-1, Farm-2, or LDPlayer-4.

1. Start the service and open **Settings**. Make sure that the side navigation shows the groups "Emulators and games" and
   "System" with 9 pages. Make the window 1024 px wide. Make sure that all pages are visible with no sideways scroll.
2. Open **Emulators**. Make sure that the list shows the 5 instances with the same names, states, and settings as the
   LDPlayer multi-instance manager. Make sure that LDPlayer-4 has no "Not recommended" mark (its frame rate is the
   global 30 FPS). Make sure that Farm-1 and Farm-2 have the mark, with "memory" and "frame rate" in the tooltip.
3. Select **New emulator**. Type `Test-1`, select "Empty", keep "Use recommended settings" on, and select **Create**.
   Make sure that the row shows "Waiting" or "Creating" and then "Stopped" with no mark. Open
   `C:\LDPlayer\LDPlayer9\vms\config\leidian<n>.config` and make sure that `advancedSettings.memorySize` is 4096 and
   `basicSettings.fps` is 30.
4. Select the link "Install the game" in the message. Make sure that Game install opens with `Test-1` selected. Install
   the game and sign in with a test account.
5. Open `Test-1` and change the memory to 2048. Start `Test-1`, then select **Save**. Make sure that the dialog "Restart
   Test-1 to apply the changes?" shows. Select **Restart**. Make sure that the instance restarts and the row shows
   2048 MB and the mark "Not recommended".
6. Select **Apply to 1 emulators** in the header, and confirm. Make sure that `Test-1` gets 4096 MB again and loses the
   mark.
7. Stop `Test-1`. Select **Copy** in its "⋮" menu, type `Test-2`, and create. Make sure that `Test-2` has the apps of
   `Test-1`. Open both configuration files and make sure that `propertySettings.phoneIMEI` and
   `propertySettings.phoneAndroidId` are different, and that `propertySettings.phoneModel` is the same.
8. Create a queue that uses `Test-2`. Select **Delete** on `Test-2`. Make sure that the dialog names the queue and
   **Delete** is off. Delete the queue.
9. Select **Delete** on `Test-1` and confirm. Make sure that the job makes an account backup ("Before delete Test-1 …"
   in Account backups) and then removes the instance. `ldconsole list2` must not list `Test-1`.
10. Sign out the game on `Test-2` so that the backup fails, or remove the root option for the test. Select **Delete** and
    confirm. Make sure that the row shows **Failed** with the reason, and an alert event "Emulator Test-2: …" shows on
    the Alerts page. Select **Delete without backup** and confirm. Make sure that the instance goes away.
11. Open **Settings** > **Emulators** > **Recommended settings** > **Edit**. Change the frame rate to 40 and save. Make
    sure that all rows with 30 FPS now show "Not recommended". Select **Reset to defaults** and save.
12. On a phone (375 px), open **More**. Make sure that the rows show in the two groups. Open **Emulators** and make sure
    that the list shows phone rows with Start or Stop and "⋮".

## Regression check of the refactor

1. Run a queue with the action "Ensure emulator running" on a stopped test instance. The instance starts.
2. Set the device recovery of a test queue to "reboot-instance", and stop the ADB connection of the instance. The
   recovery restarts the instance.
3. On the Monitor page, select **Restart** on a session of a test instance. The instance restarts.
4. Make an account backup of a test instance with root off. The service turns root on and sets it back.
