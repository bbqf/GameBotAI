# Quickstart: Back Up and Restore Game Accounts

**Feature**: 231-game-account-backup | **Date**: 2026-12-14

## Before you start

1. Start the GameBot service on Windows with LDPlayer 9 installed.
2. Make sure that the game record of PNS has the package name `com.global.ztmslg`. Open Authoring > Games, edit "PNS", and set the package name. (The PNS record in the current data has no package name, research R-005.)
3. Make sure that the game is installed and logged in on the source instance.

## Back up an account (User Story 1)

1. Open **Account backups** (Games page > "Backups" on PNS, or Settings > Account backups, or More > Account backups on a phone).
2. Select the game "PNS" and the instance, for example "Farm-1".
3. Type a name, for example "Farm-1 main". You can leave the name empty.
4. Click **Back up**.
5. When root access is off, GameBot shows "GameBot must restart Farm-1 two times (root access on, then off). Continue?". Click **Continue**.
6. Wait for "Backup made". The list shows the backup.

Result to check:
- The folder `<data>\account-backups\<id>\` has `backup.json` and `files\private\shared_prefs\RIVERSDK_LOGIN_SP_STORAGE.xml`, and the `files\shared\files\river_sdk\` files that exist on the instance.
- In the LDPlayer settings of Farm-1, root access is off again.

## Restore an account to a different instance (User Story 2)

1. In the list, select the backup and click **Restore**.
2. Select the target, for example "Farm-2".
3. GameBot shows the warning "The account on the target emulator will be replaced. GameBot does not keep a copy of it. Make a backup first if you need it." Click **Back up first** to keep the old account, or **Restore** to continue.
4. Confirm the root restart when GameBot asks.
5. Wait for "Restored. The game on Farm-2 now uses the account Farm-1 main."
6. Look at the game on Farm-2: it shows the account of the backup.

## Manage backups (User Story 3)

- Rename a backup or add a note with the edit action.
- Click **Download** to get a `.gbaccount.zip` file. Read the warning: the file gives access to the account.
- Click **Import** and select a `.gbaccount.zip` file to add it to the list.
- Click **Delete** and confirm to remove a backup.

## API example

```powershell
$base = "http://localhost:8080/api/account-backups"
$auth = @{ Authorization = "Bearer $env:GAMEBOT_AUTH_TOKEN" }
Invoke-RestMethod -Method Post -Uri "$base/precheck" -Headers $auth -ContentType "application/json" -Body '{"kind":"backup","gameId":"8ac4dc382f4c42778b33ea1270b669c4","instanceIndex":2}'
Invoke-RestMethod -Method Post -Uri $base -Headers $auth -ContentType "application/json" -Body '{"gameId":"8ac4dc382f4c42778b33ea1270b669c4","instanceIndex":2,"name":"Farm-1 main","confirmations":["rootRestart"]}'
```

## Real test of the PNS declaration (FR-021, research R-014)

Do this test one time on real instances before the feature is complete:

1. Back up the account of one instance.
2. Restore it to a different instance that has a different account.
3. Start the game on the target and check the account name in the game.
4. Check that root access is off on the two instances after the operations.
5. Record the result, the `su` form, and the PNS versions in the PR description.

When the game does not show the account of the backup, add the missing files to the built-in PNS declaration, and do the test again.
