# Feature Specification: Install a Game into the Android Emulator

**Feature Branch**: `230-emulator-game-install`  
**Created**: 2026-12-14  
**Status**: Implemented  
**Input**: User description: "I want a function to push the game install into the android emulator. I want several options: 1) install from a local file(s), 2) install from an official google play (but watchout that the emulator might not be logged in - ideally it should work without login (2a), but if it is not possible (2b), error handling should be properly implemented and reported back to user), or 3) from an external site, but only the one saved previously in the configuration. Do a research on the web, check how to implement 2a, if it can be done, 3 is not a priority, otherwise check which sites offer game packages for com.global.ztmslg and clarify which ones are trustworthy and can be used like this"

**Frame requirements (added 2026-12-14)**: The user is a player with no technical knowledge. The user downloads GameBot and starts LDPlayer. The user must not visit sites, download files, extract archives, or look for files. The install is done one time for each emulator. After that, the game updates itself.

## Research Summary

This section records the web research that the user asked for. It is the basis for the scope decisions below.

### Google Play install with no sign-in (option 2a)

- **Result: not possible with the official Google Play.** The Play Store app on the emulator downloads and installs only for a signed-in Google account. When no account is signed in, the Play Store shows its sign-in screen. When the emulator image has no Play Store, the "open the store page" request fails with "unable to resolve Intent".
- **Unofficial anonymous paths exist, but this feature does not use them.** Third-party Play clients (for example Aurora Store and `apkeep`) can download from the Google Play servers with shared "anonymous" accounts, or with the token of the user's own account. Google does not approve these clients. The shared accounts are blocked often. Users report that Google blocked their own accounts. A token of the user's account in the service is a security risk.
- **Decision**: The main path uses the official Play Store app on the emulator. When no Google account is signed in, the service asks the user to sign in one time on the emulator, and continues by itself after the sign-in. Only a game that the Play Store installs gets the automatic updates of the Play Store.

### External sites for `com.global.ztmslg` (Puzzles & Survival, publisher 37GAMES)

| Site | Has this game | Trust level | Automatic download |
|------|---------------|-------------|--------------------|
| APKMirror | Yes, many versions (7.0.93 to 7.0.159 and more), publisher 37GAMES | **High**: it shows only files with the same signing certificate as earlier releases | **No**. No public API. Bot protection (Cloudflare) stops programs. GameBot must not get past this protection. |
| APKPure | Not confirmed by the research | Medium to low. Its own store app had malware in 2021. | **Yes**. The API that `apkeep` uses (`api.pureapk.com`) needs no login. The API is not documented, thus it can change. |
| Uptodown | Not confirmed | Medium | Not examined |
| Other "APK download" sites | — | **Do not use** | — |

- **Decision**: The fallback "Install without Google" downloads from APKPure. The trust does not come from APKPure. It comes from the certificate fingerprint of the original game: the service compares the certificate of the downloaded file with a list of trusted fingerprints.
- **Source of the trusted fingerprints**: the gamepack of the game, when it has a valid signature or comes from the configured catalog. GameBot already signs gamepacks (feature 146) and gets them from a remote catalog (feature 147). The maintainer gets the fingerprint one time from a Google Play install, and compares it with APKMirror ("APK certificate fingerprints") and Exodus Privacy (certificate block of the report). The fingerprint identifies the key of the developer, thus it does not change between game versions.
- **APKMirror** stays useful for a manual download in the Advanced part.

## Clarifications

### Session 2026-12-14

- Q: How can an install start? → A: Only manually: the user starts it from the web UI or the API. Sequence steps and automatic installs are not in scope.
- Q: Where do local files come from? → A: Only from a package folder on the service computer that the operator configured. The UI shows a list of the files in it. Upload from the web UI is not in scope. (Since the frame requirements: this is part of Advanced.)
- Q: Must the service read bundle archives? → A: Yes. The service accepts `.apk` files, and also `.apkm` and `.xapk` archives, which it extracts.
- Q: Must the service remember the expected signing certificate of each game, and check local files against it? → A: Superseded by the next answers. The trusted fingerprints now come from the gamepack, and the service checks each file that it does not get from the Play Store.
- Q: Must the main flow ask the user to sign in to Google one time on the emulator? → A: Yes.
- Q: Must the service give a fallback "Install without Google" through APKPure? → A: Yes. The game then does not update itself from the Play Store.
- Q: What happens to the package folder and the saved sources? → A: They stay, in a closed "Advanced" part.
- Q: Where does the trusted fingerprint come from when the user has no Google account? → A: From the signed gamepack of the game. The maintainer gets it one time from Google Play and checks it against APKMirror and Exodus Privacy.
- Q: What happens when no trusted fingerprint is available, or when the fingerprint does not agree? → A: The service does not install at once. It shows a warning that tells the danger, and the user can accept the risk and install with a manual override.
- Q: Must the Games page link to the install function? → A: Yes. Each game gets an "Install" action.
- Q: Which gamepacks can give trusted fingerprints? → A: A gamepack with a valid gamepack signature, or a gamepack that came from the configured catalog. A gamepack that the user imported from a file with no valid signature does not give trust: the check result is "no trusted fingerprint", with the warning.
- Q: What happens when LDPlayer is not running? → A: The wizard lists all LDPlayer instances by name, running or not. When the user selects an instance that is not running, the wizard starts it, waits until it is ready, and then continues. The wizard does not make new instances.
- Q: What happens when no trusted fingerprint is installed, but the configured catalog has a gamepack with one? → A: Before the download, the wizard offers **Get the gamepack first** (recommended) and **Continue without it**. After the gamepack install, the wizard continues by itself.
- Q: Can one wizard run install on more than one emulator? → A: Yes. The user can select more than one instance. GameBot makes one install for each instance and runs them one after another. "Install without Google" downloads the file one time and uses it for all instances.
- Q: What happens when the Play Store uses a language that is not English? → A: The service uses the button identifiers first, and texts for English only. When it cannot find the button and the emulator language is not English, it stops with `play_store_language_not_supported` and the fix "Set the emulator language to English, or use Install without Google".
- Q: How does a game installed without Google get updates? → A: Only by hand: the user opens the wizard and clicks **Update**. GameBot does not check for new versions in the background and does not update by itself.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Get the game from Google Play with a wizard (Priority: P1)

The user opens "Install the game" (from the Games page, or from Settings > Game install, or on the phone from More > Game install). The user selects the game and the emulator (an LDPlayer instance by name, also a stopped one). When there is only one game and one instance, the wizard selects them. When the instance is stopped, the wizard starts it first. The user clicks **Install the game**. The service checks the emulator, the Play Store, and the Google account, and shows a check mark for each. When no Google account is signed in, the wizard shows the live emulator screen and asks the user to sign in there. The service sees the sign-in and continues with no click. The service opens the Play Store page of the game, starts the install, and shows the progress. At the end, the wizard says that the game is installed and that the Play Store updates it.

**Why this priority**: This is the only path that is official, needs no file, and gives automatic updates. It fits the frame requirements best.

**Independent Test**: Use an emulator with no Google account and no game. Start the wizard, sign in on the emulator when the wizard asks, and make sure that the install continues and ends with "installed", with no other action of the user.

**Acceptance Scenarios**:

1. **Given** an emulator with the Play Store and a signed-in Google account, **When** the user clicks **Install the game**, **Then** the wizard shows the checks, the progress ("Downloading 45%"), and at the end "Puzzles & Survival 7.0.159 is installed. It updates itself from Google Play."
2. **Given** an emulator with no Google account, **When** the user clicks **Install the game**, **Then** in less than 30 seconds the wizard shows the live emulator screen and the text "Sign in with your Google account in the emulator window." The service does not try to sign in.
3. **Given** the wizard waits for the sign-in, **When** the user signs in on the emulator, **Then** the wizard continues the install in less than 10 seconds after the sign-in, with no click.
4. **Given** the wizard waits for the sign-in, **When** 15 minutes pass with no sign-in, **Then** the wizard stops and offers two buttons: **Try again** and **Install without Google**.
5. **Given** an emulator image with no Play Store, **When** the user clicks **Install the game**, **Then** the wizard says "This emulator has no Google Play Store." and offers **Install without Google**.
6. **Given** the Play Store shows "device not compatible", "not available in your country", "no connection", or "not enough storage", **When** the install runs, **Then** the wizard shows one simple sentence for the cause and a button that fits (for example **Try again** or **Install without Google**). The technical details are in a closed "Details" part.
7. **Given** the game is already installed with the current Play version, **When** the user clicks **Install the game**, **Then** the wizard says "The game is installed and up to date."
8. **Given** the Games page, **When** the user clicks "Install" on a game, **Then** the wizard opens with this game selected.
9. **Given** three instances are selected, **When** the user clicks **Install the game**, **Then** the wizard installs on the first instance, then on the second, then on the third. Each sign-in step comes in its turn. At the end, the wizard shows "Installed on 3 of 3 emulators".

---

### User Story 2 - Install without Google, with a check of the original certificate (Priority: P2)

The user does not want a Google account on the emulator, or the emulator has no Play Store. The user clicks **Install without Google**. The wizard says that the game then does not update itself. The service downloads the newest game file from APKPure, checks that its certificate is a trusted certificate of the original game, and installs it. When no trusted fingerprint is available, or when the fingerprint does not agree, the service does not install at once. It shows a warning that tells the danger, and the user can accept the risk and install with a manual override.

**Why this priority**: It is the one-click path with no Google account. The certificate check makes it safe without trust in the site.

**Independent Test**: With a gamepack that has the correct fingerprint, the install ends in "installed" with no warning. With a changed fingerprint in the gamepack, the wizard shows the danger warning. "Cancel" deletes the file. "Install anyway" installs it and the log shows the override.

**Acceptance Scenarios**:

1. **Given** the gamepack has a trusted fingerprint and the downloaded file has this fingerprint, **When** the user clicks **Install without Google**, **Then** the service installs the game with no warning, and the result says "The file is the original game. Its certificate agrees with the certificate in the gamepack."
2. **Given** the downloaded file has a different fingerprint, **When** the check runs, **Then** the service does not install it, and shows the warning "This file is not signed by the original developer. It can be a changed game with malware. Malware in the emulator can steal your game account and attack your computer." The warning shows the two fingerprints.
3. **Given** no installed gamepack has a trusted fingerprint, and the catalog has a gamepack for the game, **When** the user clicks **Install without Google**, **Then** the wizard offers **Get the gamepack first** and **Continue without it**. **Get the gamepack first** installs the gamepack, and the install continues with no warning when the fingerprint agrees.
4. **Given** no installed gamepack has a trusted fingerprint, and the user clicked **Continue without it** or the catalog has no gamepack for the game, **When** the check runs, **Then** the service does not install it, and shows the warning "GameBot cannot check that this file is the original game. It can be a changed game with malware." The warning shows the fingerprint of the file.
5. **Given** a warning shows, **When** the user does not mark "I understand the risk", **Then** the **Install anyway** button is not available.
6. **Given** a warning shows, **When** the user marks "I understand the risk" and clicks **Install anyway**, **Then** the service installs the file, and the result and the log record that the user accepted the risk.
7. **Given** a warning shows, **When** the user clicks **Cancel**, or does nothing for 30 minutes, **Then** the service deletes the file and the job ends as "cancelled".
8. **Given** APKPure is not available or its answer changed, **When** the download runs, **Then** the wizard says "The download service is not available now." and offers **Try again** and **Install from Google Play**.
9. **Given** the game was installed without Google, **When** the user opens the wizard again, **Then** the wizard shows the installed version and an **Update** action that does the same install with the newest file.

---

### User Story 3 - Advanced: package folder and saved sources (Priority: P3)

A user with technical knowledge, or a computer with no internet for the emulator, can open the closed "Advanced" part. There, the user can install from the package folder on the service computer (`.apk`, a split set, `.apkm`, or `.xapk`) or from a saved external source. The same certificate check and the same warning with the manual override apply.

**Why this priority**: It is not part of the main flow. It stays for special cases.

**Independent Test**: Put a valid `.apkm` file in the package folder, select it in Advanced, and install. Make sure that a package of a different app gives a clear error, and that a file with an unknown certificate gives the danger warning.

**Acceptance Scenarios**:

1. **Given** a valid single package file, split set, `.apkm`, or `.xapk` archive in the package folder, **When** the user selects it in Advanced and starts the install, **Then** the service installs it as one app and shows the version.
2. **Given** a package whose package name is not the package name of the game, **When** the user starts the install, **Then** the service does not install it and shows the two package names. No override is possible.
3. **Given** the installed game has a newer version than the file, **When** the user starts the install, **Then** the service does not install it and shows "The installed version is newer." The service does not remove the game.
4. **Given** the installed game has a different certificate than the file, **When** the user starts the install, **Then** Android refuses it. The service says that an install needs the removal of the installed game first, and that a removal deletes the game data on the emulator. No override is possible.
5. **Given** a saved source with a download address, **When** the user installs from it, **Then** the service downloads only from this address, and does the same checks as for the package folder.
6. **Given** a file whose certificate is not a trusted fingerprint, **When** the check runs, **Then** the same danger warning and manual override as in User Story 2 apply.
7. **Given** a file that is not a valid package, an archive that the service cannot read, or an incomplete split set, **When** the user starts the install, **Then** the service shows which file is incorrect or which split is missing.

---

### Edge Cases

- The selected LDPlayer instance is stopped: the wizard shows "Starting the emulator…", starts it, and continues when it is ready.
- The instance does not become ready in the boot wait limit, or LDPlayer is not installed or not found: the wizard says "GameBot cannot start the emulator." with **Try again**. Details show the cause.
- LDPlayer has no instance: the wizard says "Make an emulator in LDPlayer first, then try again."
- In a run with more than one instance, one instance is busy or fails: the wizard shows the cause for this instance and continues with the next one. The summary shows which instances failed, with **Try again** for them only.
- In a run with more than one instance, the game is already installed and up to date on one instance: the wizard shows "up to date" for it and continues.
- A queue, a sequence run, or a step-through uses the emulator when its install starts: this install fails with the name of the queue, and the run continues with the next emulator (FR-004).
- A new run comes for an emulator that has an active run: the service refuses the new run and shows the run that is active.
- The emulator does not have sufficient free storage: the wizard shows "Not enough storage on the emulator" and the size that the game needs, when it knows the size.
- The package needs a newer Android version, or a processor type that the emulator does not have: the wizard shows the cause.
- The user cancels the install: the service stops it and removes the temporary files.
- The service restarts during an install, or during a warning: the install is shown as "interrupted", the temporary files are removed, and the user can start it again.
- The game has no package name: the wizard and the Games page action say "Set the package name of the game first."
- The developer changes the signing key of the game: all new files give the mismatch warning until the maintainer adds the new fingerprint to the gamepack. The warning text tells the user to update the gamepack.
- Two installed gamepacks give fingerprints for the same game: the service trusts the fingerprints of all of them that are trusted (FR-031).
- The only gamepack with a fingerprint is a gamepack that the user imported from a file with no valid signature: the check result is "no trusted fingerprint", and the warning says that the gamepack is not from the catalog and has no valid signature.
- A gamepack that gave fingerprints is changed or rolled back: the service uses the fingerprints of the installed version only.

## Requirements *(mandatory)*

### Functional Requirements

**General**

- **FR-001**: The system MUST let the user install a game on one or more selected emulators (FR-001a) from one of these sources: Google Play (main path), APKPure ("Install without Google"), the package folder (Advanced), or a saved external source (Advanced). Only the user starts an install, from the web UI or the API. Sequences, queues, and the "ensure game running" step MUST NOT start an install.
- **FR-001a**: The user MUST be able to select one or more emulator instances in one wizard run. The system MUST make one install for each instance, and run them one after another in the order of the list. Each install claims its emulator only while it runs. A failed install MUST NOT stop the next installs. The wizard MUST show the state of each instance and a summary at the end ("Installed on 2 of 3 emulators").
- **FR-001b**: In a run with more than one instance, "Install without Google" MUST download the file one time and use it for all instances. The gamepack offer (FR-039) and the certificate warning (FR-033) MUST be shown one time for the run. The answer of the user applies to all installs of this run that use the same file. Cancel of the run MUST stop the install that runs and all installs that did not start.
- **FR-002**: The system MUST use the package name of the selected game for each install. When the game has no package name, the system MUST refuse the install with the message "Set the package name of the game first."
- **FR-003**: The system MUST make sure that the emulator is running and connected before it starts an install. The wizard MUST list all LDPlayer instances by name, with the state "running" or "stopped". When the selected instance is stopped, the system MUST start it and wait until it is ready (with the boot wait limit of the existing emulator start function), and then continue the install with no click. The system MUST NOT make new instances.
- **FR-004**: The system MUST refuse a new run when one of its emulators already has an install run that is active. When a queue, a sequence run, or a step-through uses an emulator at the time when the install on it starts, the system MUST end that install as failed with the name of the user of the emulator, and continue with the next install of the run.
- **FR-005**: The system MUST show the state of the install during the install (for example: starting the emulator, checking, waiting for sign-in, waiting for your decision about the game data, downloading, waiting for your decision, installing, installed, failed, cancelled, timed out).
- **FR-006**: At the end of each install, the system MUST give a result with: the source, the package name, the installed version (on success), and on failure an error code, one simple sentence for the user, the steps to fix the problem, and technical details. The UI MUST show the simple sentence first and the technical details in a closed part.
- **FR-007**: The system MUST NOT remove an installed game or its data. It has no function for this.
- **FR-008**: The system MUST write each install and its result in the standard log, with no secrets. When the user accepted a certificate risk, the log entry MUST say so, with the two fingerprints and the user name (when authentication is on).
- **FR-009**: The user MUST be able to cancel an install that runs. The system MUST then remove the temporary files.

**Google Play wizard (User Story 1)**

- **FR-010**: The system MUST install from Google Play only through the official Play Store app on the emulator. It MUST NOT use unofficial Play clients, shared anonymous accounts, or token dispensers, and it MUST NOT keep Google credentials.
- **FR-011**: Before the install, the system MUST find out whether the emulator has the Play Store and whether a Google account is signed in.
- **FR-012**: When no Google account is signed in, the system MUST show the live emulator screen and ask the user to sign in on the emulator. It MUST NOT try to sign in. It MUST check for the account at least every 5 seconds, and continue by itself when the account is present. It MUST stop after 15 minutes with no sign-in.
- **FR-013**: The system MUST find these Play Store problems and give a simple sentence for each: no Play Store, device not compatible, not available in the region, no network, not sufficient storage, and the install button not found.
- **FR-014**: The system MUST monitor the Google Play install until the game is installed, a problem is found, or the time limit is reached. The default time limit is 30 minutes, and the user can change it in the details of the wizard.
- **FR-015**: When the game is already installed and Google Play has no newer version, the system MUST report "The game is installed and up to date."
- **FR-016**: At the end of a Google Play install, the system MUST tell the user that the Play Store updates the game.
- **FR-017**: The system MUST find the Play Store controls by their identifiers first, and by their English texts second. It MUST NOT change the language of the emulator. When it cannot find a control, and the emulator language is not English, it MUST stop with the error "The Play Store uses a language that GameBot cannot read." and the fix "Set the emulator language to English, or use Install without Google." The **Install without Google** button MUST be available on this error.

**Install without Google (User Story 2)**

- **FR-020**: The system MUST download the newest file of the game from APKPure by the package name, with no login. The file can be an `.apk` or an `.xapk`.
- **FR-021**: Before the download, the wizard MUST tell the user that a game installed without Google does not update itself from the Play Store.
- **FR-022**: When APKPure gives no file, an answer that the system cannot read, or an error, the system MUST say "The download service is not available now." and offer **Try again** and **Install from Google Play**.
- **FR-023**: The wizard MUST show the installed version and the source of the install. The system MUST record the source, the version, and the date of the last successful install of each game on each emulator, and MUST keep this record also after the install history removes old installs. It MUST NOT get the source from the installer value of Android, because a file install can set the Play Store as the installer. For a game installed without Google, it MUST offer an **Update** action that installs the newest file in the same way, and say "This game does not update itself. Click Update when the game asks for a new version." The system MUST NOT check for new versions in the background, and MUST NOT update the game by itself.

**Certificate check and manual override (User Stories 2 and 3)**

- **FR-030**: A gamepack MUST be able to give, for one or more games, the package name and a list of trusted certificate fingerprints (SHA-256). When the system installs or changes a gamepack, it MUST save these fingerprints. When it rolls back a gamepack, it MUST use the fingerprints of the restored version.
- **FR-031**: For each file that does not come from the Play Store, the system MUST compare the certificate fingerprint of the file with the trusted fingerprints of the game. A fingerprint is trusted only when its gamepack has a valid gamepack signature, or when its gamepack came from the configured catalog. The system MUST ignore the fingerprints of other gamepacks.
- **FR-032**: When the fingerprint agrees, the system MUST install the file with no warning, and the result MUST say that the file is the original game, and which gamepack confirmed it.
- **FR-033**: When no trusted fingerprint is available for the game, or when the fingerprint does not agree, the system MUST NOT install the file at once. It MUST keep the file, change the state to "waiting for your decision", and show a warning with: the danger ("It can be a changed game with malware. Malware in the emulator can steal your game account and attack your computer."), the cause (no trusted fingerprint, or different fingerprint), the fingerprint of the file, the trusted fingerprints (when they exist), and the source of the file.
- **FR-034**: The user MUST be able to install the file anyway with a manual override. The **Install anyway** action MUST be available only after the user marks "I understand the risk". The override MUST apply to this one install only, or to the installs of this one run that use the same file (FR-001b). It MUST NOT add the fingerprint to the trusted list.
- **FR-035**: When the user cancels the warning, or does nothing for 30 minutes, the system MUST delete the file and end the install as "cancelled".
- **FR-036**: The API MUST need an explicit risk acceptance field for the override. A request without it MUST be refused.
- **FR-037**: The result of an install with an override MUST show "Installed with your risk acceptance", the date, the user (when authentication is on), and the two fingerprints.
- **FR-038**: A package name that is not the package name of the game, a version that is older than the installed version, and a certificate that Android refuses because it is not the certificate of the installed game MUST NOT have an override.
- **FR-039**: Before an "Install without Google" download, when no trusted fingerprint is installed for the game, the system MUST look in the configured catalog for a gamepack that names the package of the game. When it finds one, the wizard MUST offer **Get the gamepack first** (the recommended button) and **Continue without it**. **Get the gamepack first** MUST install the newest catalog version of the gamepack with the existing catalog install, and then continue the install with no click. When the catalog is not configured, is not available, or has no such gamepack, the wizard MUST continue with no question. When the user gives no answer in 30 minutes, the system MUST end the install as "cancelled" with the message "You did not answer about the game data in 30 minutes."

**Advanced: package folder (User Story 3)**

- **FR-040**: The wizard MUST have a closed "Advanced" part with the package folder and the saved sources.
- **FR-041**: The system MUST accept one package file, one set of split package files, or one `.apkm` or `.xapk` archive for one install. The files MUST come from the package folder that the user configured on the service computer. The system MUST refuse a file path outside this folder.
- **FR-042**: Before the install, the system MUST read the package name, the version, the minimum Android version, and the signing certificate from the files, and MUST refuse files whose package name is not the package name of the game.
- **FR-043**: The system MUST refuse a split set where the files have different package names, different versions, or different signing certificates, or where the base file is missing.
- **FR-044**: The system MUST refuse a version that is older than the installed version (no override, FR-038). When Android refuses the certificate because it is not the certificate of the installed game (no override, FR-038), the message MUST say that an install needs the removal of the game, and that a removal deletes the game data on the emulator.
- **FR-045**: The system MUST show a list of the package files in the package folder, with the file name, the size, the change date, and (when the system can read them) the package name and the version.
- **FR-046**: When the package folder is not configured, is missing, or has no package files, the system MUST show a specific message that tells the user to set the folder or to put the files in it.
- **FR-047**: For a `.apkm` or `.xapk` archive, the system MUST extract the archive to a temporary folder and do the same checks. When the archive has expansion data files of the game, the system MUST copy them to the correct game data location on the emulator after the install.
- **FR-048**: The system MUST refuse an archive that it cannot read (damaged, encrypted, or with no base package file), and MUST show the cause.
- **FR-049**: The system MUST remove the temporary files after each install, also after a failed or cancelled install, and at the start of the service.

**Advanced: saved sources (User Story 3)**

- **FR-050**: The system MUST download from a saved external source only from the address that the user saved. It MUST refuse each other address.
- **FR-051**: Each saved source MUST have: a name, a download address that uses a secure connection, and the package name. A saved source MAY have its own trusted fingerprint. This fingerprint is trusted in addition to the fingerprints of the gamepacks, for this source only.
- **FR-052**: When the site refuses the download, the system MUST show the cause and tell the user to use the package folder.

**User interface**

- **FR-060**: The web UI MUST have a "Game install" area with the wizard and the list of the last installs.
- **FR-061**: Each game on the Games page (Authoring) MUST have an "Install" action that opens the wizard with this game selected. A game with no package name MUST show the action as not available, with the reason. The Games page stays desktop-only on a phone.
- **FR-062**: The "Game install" area MUST have full phone support: the wizard, the sign-in step with the live emulator screen, the warning with the override, Advanced, and the result MUST work on a phone. It MUST follow docs/mobile-ui-principles.md.
- **FR-063**: The wizard text MUST be simple, with no technical words in the main text. Technical words (package name, fingerprint, error code) MUST be only in the "Details" part and in Advanced.

### Key Entities

- **Install Job**: One install on one emulator. It has the game, the emulator (the LDPlayer instance and its debug serial), the source type (Google Play, APKPure, package folder, saved source), the state, the time limit, who started it, the certificate check result, the risk acceptance (when it exists), and the result (version, error code, simple sentence, fix steps, details).
- **Install Run**: One wizard run for one game on one or more emulators. It has the list of its installs in order, the shared downloaded file (for "Install without Google"), the decisions of the user that apply to all installs, and the summary.
- **Certificate Check**: The result of the comparison of the file certificate with the trusted fingerprints: agrees, no trusted fingerprint, or does not agree. It has the fingerprint of the file, the trusted fingerprints, and the gamepacks that gave them, with their signature status.
- **Risk Acceptance**: The decision of the user to install a file with a certificate warning. It has the user, the time, and the two fingerprints.
- **Trusted Game Certificate**: One fingerprint of one game from one gamepack. It has the package name, the fingerprint, and the gamepack (name, version, signature status, and origin: catalog or file) that gave it. It is trusted only for a valid signature or the origin "catalog".
- **Installed Game Record**: The last successful install of one game on one emulator: the emulator, the package name, the source type, the version, the date, and the install. The wizard uses it to show the source and the **Update** action.
- **Package Folder**: The folder on the service computer for the files of Advanced.
- **Package File Set**: One or more package files for one install, from the package folder, from an archive, or from a download. Each file has a package name, a version, a certificate fingerprint, and a role (base or split).
- **Saved Install Source**: An external source of Advanced. It has a name, a secure download address, the package name, and an optional trusted fingerprint.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A user with no technical knowledge can install the game from Google Play on a running emulator with one click, plus the one-time Google sign-in on the emulator, and with no other action.
- **SC-002**: In 100% of the tests on an emulator with no Google account, the wizard asks for the sign-in in less than 30 seconds, and continues in less than 10 seconds after the sign-in.
- **SC-003**: In 100% of the tests, the service does not install a file with a missing or different trusted fingerprint without the explicit risk acceptance of the user.
- **SC-004**: In 100% of the tests, the service does not install a package with an incorrect package name, an older version, or a certificate that Android refuses.
- **SC-005**: Each failed install shows a specific cause. No more than 5% of the failures in tests show only a "general error" message.
- **SC-006**: No install removes an installed game or its data.
- **SC-007**: The service keeps no Google account credentials.
- **SC-008**: The main flow (Google Play, and Install without Google) needs no file, no folder, no site visit, and no technical word in the main text of the wizard.

## Assumptions

- The emulator is the LDPlayer instance that the service already controls through its debug connection. LDPlayer has the Google Play Store.
- The Play Store on the emulator updates the game automatically with its default settings. The service does not change the Play Store settings.
- A game installed without Google gets updates only when the user clicks **Update**. A background version check and automatic updates are out of scope.
- The service uses the Play Store button identifiers first, and English texts second. For another emulator language, the install works only when the identifiers are sufficient; if not, the service gives a clear language error (FR-017).
- The APKPure API is not documented and can change. When it changes, the fallback gives "The download service is not available now." until a GameBot update fixes it.
- A game that the service installs from a file does not get updates from the Play Store. The wizard says this to the user. (The plan examines whether an install with the Play Store as the "installer" lets the Play Store update the game later.)
- The maintainer of the gamepack gets the trusted fingerprint one time from Google Play, and compares it with APKMirror and Exodus Privacy. This work is outside the service.
- The user can install a gamepack with fingerprints from the remote catalog with one click (feature 147).
- The user is responsible for a manual override. The service records it.
- The `.apkm` and `.xapk` archives are zip archives that hold the package files. Other archive formats are not in scope.
- Game data after an install (log-in to the game account, game downloads in the game) is not in scope.
- A sequence step "Install game" and an automatic install from the "ensure game running" step are not in scope. A later feature can add them.
- Upload of files from the web UI is not in scope.
