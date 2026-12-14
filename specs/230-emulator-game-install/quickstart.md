# Quickstart: Install a Game into the Android Emulator

**Feature**: 230-emulator-game-install | **Date**: 2026-12-14 (rewritten for the frame requirements)

This guide shows how to check the feature by hand, after the implementation. The automatic tests are in `tests/unit`, `tests/integration`, `tests/contract`, and `src/web-ui`.

## Before you start

1. Start the service and the LDPlayer emulator. Set the language of the emulator to English. (Language check: set it to German, and start a Google Play install. When the service cannot find the button, the wizard must show "The Play Store uses a language that GameBot cannot read." with **Install without Google**.)
2. Make sure that `GET /api/adb/devices` shows the emulator in the state `device`.
3. Make sure that the game "Puzzles & Survival" has the package name `com.global.ztmslg`.
4. Stop all queues that use the emulator.

## 0. Maintainer: get the trusted fingerprint (one time)

1. On a test emulator with a Google account, install the game with the wizard (section 1).
2. Do a local install of the same version from the package folder (section 4). Copy the SHA-256 and SHA-1 values from "Details".
3. Compare the SHA-256 value with the "APK certificate fingerprints" of the game on APKMirror, when the page shows them. Compare the SHA-1 value with the certificate block of the Exodus Privacy report of `com.global.ztmslg`.
4. When the values agree, add them to the gamepack of the game:

   ```json
   "games": [ { "packageName": "com.global.ztmslg", "trustedCertificateSha256": ["AA:BB:...:FF"] } ]
   ```

5. Sign the gamepack (feature 146) and publish it in the catalog (feature 147).

## 1. Wizard with Google Play (User Story 1)

1. Use an emulator with no Google account and no game.
2. Open Authoring > Games and click **Install** on Puzzles & Survival. The wizard must open with the game selected. (Or open Settings > Game install. On the phone: More > Game install.)
3. Click **Install the game**. In less than 30 s, the wizard must show the live emulator screen and "Sign in with your Google account in the emulator window."
4. Sign in on the LDPlayer window. In less than 10 s after the sign-in, the wizard must continue with no click.
5. The wizard must show the download progress, then "Puzzles & Survival <version> is installed. It updates itself from Google Play."
6. Click **Install the game** again. The wizard must say "The game is installed and up to date."

## 2. Install without Google (User Story 2)

1. Install the gamepack with the trusted fingerprint (section 0).
2. Use an emulator with no game. Click **Install without Google**. The wizard must say that the game then does not update itself.
3. The install must end in "installed" with no warning, and the result must say that the file is the original game.
4. **Mismatch**: change one character of the fingerprint in a test copy of the gamepack, install it, and start again. The wizard must show the red warning with the danger text and the two fingerprints. **Install anyway** must not be available before you mark "I understand the risk".
5. Click **Cancel**. The job must end as "cancelled", and `<data>\installs\tmp\` must be empty.
6. Start again, mark "I understand the risk", and click **Install anyway**. The result must show "Installed with your risk acceptance". The Execution logs page (kind Install) must show the risk acceptance and the two fingerprints.
7. **No fingerprint**: remove the gamepack, and start again. The wizard must show the warning "GameBot cannot check that this file is the original game."

8. **Catalog offer**: remove the gamepack, make sure that the configured catalog has it (with `gamePackages`), and start again. The wizard must offer **Get the gamepack first**. Click it. The gamepack must install, and the install must continue with no warning.
9. **Imported gamepack**: import the same gamepack from a file with no valid signature (not from the catalog). The wizard must show the warning "GameBot cannot check that this file is the original game.", and say that the gamepack is not from the catalog.

## 2a. More than one emulator, and a stopped emulator

1. Stop all LDPlayer instances. Open the wizard. The list must show all instances with "stopped".
2. Select two instances and click **Install without Google**. The wizard must start the first instance ("Starting the emulator…"), install, then start and install on the second.
3. The download must happen one time only (one file in `<data>\installs\tmp\run-<runId>\` during the run, and none after it).
4. Start a queue on the second instance before its turn. The second install must fail with the queue name, and the summary must show "Installed on 1 of 2 emulators" with **Try again**.

## 3. Errors of the wizard

- Stop the network of the computer, and click **Install without Google**. The wizard must say "The download service is not available now." with **Try again** and **Install from Google Play**.
- Start a queue on the emulator, then open the wizard. The emulator list must show the queue name for this emulator. Start the install on it: the install on this emulator must fail with the queue name, and the summary must show it with **Try again**.

## 4. Advanced (User Story 3)

1. Download the game from APKMirror (publisher 37GAMES) with a browser.
2. Put the `.apk`, `.apkm`, or `.xapk` file in the package folder (default `<data>\packages`).
3. Open **Advanced** in the wizard. The file list must show the file with `com.global.ztmslg` and the version.
4. Select the file and click **Start install**. The result must show the version.
5. Select a package of a different app. The result must be "This file is not Puzzles & Survival." with the two package names in Details, and no override.

## 5. Restart

1. Start a large install.
2. Stop the service during "Installing".
3. Start the service. The job must show "interrupted", and `<data>\installs\tmp\` must be empty.

## 6. Phone

1. Open the web UI on a phone, or in a browser window of 375 px.
2. Do sections 1 and 2. The live screen, the warning, and all buttons must work, with no horizontal scroll.

## API examples

```powershell
Invoke-RestMethod -Method Get -Uri "http://localhost:8080/api/installs/status?gameId=puzzles-survival&instanceIndex=0" -Headers @{ Authorization = "Bearer $env:GAMEBOT_AUTH_TOKEN" }
```

```powershell
Invoke-RestMethod -Method Post -Uri "http://localhost:8080/api/installs" -ContentType "application/json" -Headers @{ Authorization = "Bearer $env:GAMEBOT_AUTH_TOKEN" } -Body '{"gameId":"puzzles-survival","instanceIndexes":[0,1],"sourceType":"apkPure"}'
```
