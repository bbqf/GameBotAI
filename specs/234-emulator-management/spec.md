# Feature Specification: Emulator management

**Feature Branch**: `234-emulator-management`  
**Created**: 2026-12-15  
**Status**: Implemented  
**Input**: User description: "I want to implement the emulator management. It should be a separate tab in the settings. Make sure the UX design is followed, think about splitting the area, as it gets crowded. I want to be able to manage available emulators, i.e. create new ones, delete existing ones and update the settings of the existing ones, so that the game can run smoothly. The settings you may obtain from the recently created LDPlayer-4. Do a refactoring how the gamebot deals with the emulators, implement an interface, so that at the moment only LDPlayer will work, but later on other emulators will be possible to use."

## Terms

- **Emulator type**: an emulator product that GameBot can control. At this time, LDPlayer is the only emulator type.
- **Emulator instance** (short: **instance**): one virtual Android device of an emulator type, for example "Farm-1" or "LDPlayer-4".
- **Recommended settings**: the set of instance settings with which the game runs smoothly. The operator can change
  them. Most default values come from the instance "LDPlayer-4" (see Assumptions).

## Clarifications

### Session 2026-12-15

- Q: How do we split the Settings area, which gets too crowded with 9 sub-tabs? → A: A grouped vertical side navigation
  in Settings with the groups "Emulators and games" and "System". The phone More page uses the same groups as section
  headings.
- Q: What happens to the device identity when GameBot copies an instance? → A: The copy gets a new random identity
  (IMEI, IMSI, SIM serial, Android ID, MAC). The model and the manufacturer stay the same.
- Q: Can the operator change the recommended settings in the UI? → A: Yes. The Emulators page has a card "Recommended
  settings". The values of LDPlayer-4 are the defaults.
- Q: Which frame rate is the default in the recommended settings? → A: 30 FPS (less CPU for each instance, so more
  instances can run at the same time).
- Q: What happens after GameBot makes a new empty instance? → A: The instance stays stopped. The success message has
  the link "Install the game", which opens Game install with this instance selected.
- Q: The service stops while it creates or copies an instance. What happens at the next service start? → A: The row
  shows Failed with the text "The service stopped during the work." The operator deletes the instance or tries again.
  GameBot does not delete it on its own.
- Q: Can the operator apply the recommended settings to many instances in one step? → A: Yes. The page header has the
  action "Apply to N emulators". One confirmation lists the instances. Instances that a queue or a job uses are skipped
  and named in the result.
- Q: How many create, copy, or delete jobs can run at the same time? → A: One at a time. Other jobs wait in line, and
  their rows show "Waiting".
- Q: Where does GameBot record emulator changes and failed jobs? → A: Each change goes to the service log with the
  instance and the old and new values. A failed job also makes an alert event.
- Q: Can the operator delete an emulator from the phone? → A: Yes, on the phone and on the desktop, with the normal
  confirmation dialog. GameBot makes an automatic account backup of the game before it deletes the emulator.
- Q: What happens when the automatic backup before a delete fails? → A: GameBot does not delete. The row shows Failed
  with the reason, and the row menu then has "Delete without backup" with its own confirmation.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - See all emulator instances (Priority: P1)

The operator opens the new page **Emulators** in the Settings area. The page shows one list with all instances of all
emulator types that GameBot can control. Each row shows the name, the emulator type, the state (Running or Stopped),
the screen size, the CPU cores, the memory, the root setting, and the number of queues that use the instance. A row
whose settings are not the recommended settings shows a mark "Not recommended".

**Why this priority**: All other stories start from this list. The list alone also helps: the operator sees which
instances exist and which instances have settings that make the game slow.

**Independent Test**: Open the Emulators page on a computer with LDPlayer and 5 instances. The list shows 5 rows with
the same names, states, and settings as the LDPlayer multi-instance manager shows.

**Acceptance Scenarios**:

1. **Given** LDPlayer has the instances Monday, Exo, Farm-1, Farm-2, and LDPlayer-4, **When** the operator opens
   Emulators, **Then** the list shows 5 rows in index order, each with the type "LDPlayer" and its state chip.
2. **Given** Farm-1 has 3072 MB memory and the recommended memory is 4096 MB, **When** the list shows, **Then** the
   Farm-1 row shows the mark "Not recommended", and its tooltip names the settings that are different.
3. **Given** no emulator type is installed on the computer, **When** the operator opens Emulators, **Then** the page
   shows the empty state "No emulator found." and the text that tells which emulator types GameBot supports.
4. **Given** an instance starts or stops outside GameBot, **When** the operator selects **Refresh** or opens the page
   again, **Then** the row shows the new state.

---

### User Story 2 - Change the settings of an instance (Priority: P1)

The operator selects a row. The edit form opens (on the desktop in the side panel, on the phone as a page). The form
shows the settings of the instance in cards. The operator changes values and saves. The operator can also select
**Use recommended settings** to fill the form with the recommended settings, or select the row action
**Apply recommended settings** to apply them in one step.

**Why this priority**: The user wants the game to run smoothly. Wrong settings (small memory, a frame rate limit, a wrong
screen size) make the game slow or make image detection fail. This story gives the direct fix.

**Independent Test**: Open Farm-1, select **Use recommended settings**, and save. Read the settings of Farm-1 in LDPlayer.
They are the same as the recommended settings, and the "Not recommended" mark is gone.

**Acceptance Scenarios**:

1. **Given** Farm-1 is stopped, **When** the operator changes the memory to 4096 MB and selects **Save**, **Then** the
   system writes the value, the row shows 4096 MB, and the instance uses the value at its next start.
2. **Given** Farm-1 is running and no running queue uses it, **When** the operator saves a change, **Then** the system
   asks "Restart Farm-1 to apply the changes?". **Restart** stops the instance, writes the values, and starts the
   instance again. **Cancel** keeps the form open and writes nothing.
3. **Given** a running queue uses Farm-1, **When** the operator saves a change, **Then** the system writes nothing and
   shows the error "Queue <name> uses Farm-1. Pause or stop the queue first."
4. **Given** the operator types a value out of range (for example a DPI of 20), **When** the operator selects **Save**,
   **Then** the field shows the error text under it and the system writes nothing.
5. **Given** Farm-1 and Farm-2 are "Not recommended" and a running queue uses Farm-2, **When** the operator selects
   **Apply to 2 emulators** and confirms, **Then** Farm-1 gets the recommended settings, and the result says "1
   emulator changed. Skipped: Farm-2 (queue <name> uses it)."
6. **Given** an account backup job changed the root setting of an instance and did not set it back yet, **When** the
   operator opens that instance, **Then** the root field is read-only and shows why.

---

### User Story 3 - Do all emulator work through one emulator type contract (Priority: P1)

All parts of GameBot that control an emulator (ensure the emulator runs, restart, device recovery of queues, session
restart in Monitor, root change of account backups, the emulator selection of game install, and the new Emulators page)
use one common contract for an emulator type. LDPlayer is the only implementation. A new emulator type later needs a new
implementation of the contract and no change in the parts that use it.

**Why this priority**: The user asks for this refactoring. It must not break the functions that work now, and the
Emulators page must use the contract from the start.

**Independent Test**: Run all existing tests and the regression pass for the emulator functions. All results are the same
as before the change. A test emulator type (a fake) can show in the Emulators list and pass the same functions.

**Acceptance Scenarios**:

1. **Given** a queue with device recovery "restart the emulator", **When** the device goes offline, **Then** the
   recovery restarts the instance in the same way as before the change.
2. **Given** a test emulator type that supports no root setting, **When** the Emulators page shows its instance,
   **Then** the root field does not show, and no error occurs.
3. **Given** the action "Ensure emulator running" with an instance name, **When** the sequence runs, **Then** the
   result is the same as before the change.

---

### User Story 4 - Create a new instance (Priority: P2)

The operator selects **New emulator** (the primary button of the page). A form asks for the emulator type, the name,
and the start point: "Empty" or "Copy of <instance>". The recommended settings are on by default. The system makes the
instance and adds the row. The row shows "Creating" while the work continues.

**Why this priority**: The operator needs more instances to run more accounts. This is less frequent than the change of
settings.

**Independent Test**: Make the instance "Farm-3" as "Empty" with the recommended settings. LDPlayer shows Farm-3 with the
recommended settings, and Game install lists Farm-3 as a target.

**Acceptance Scenarios**:

1. **Given** the name "Farm-3" is not in use, **When** the operator makes an empty instance, **Then** the list shows
   Farm-3, Stopped, with the recommended settings and no "Not recommended" mark. The success message has the link
   "Install the game". The link opens Game install with Farm-3 selected.
2. **Given** the operator selects "Copy of Farm-1", **When** the copy completes, **Then** Farm-3 has the apps and data of
   Farm-1, a new device identity, and the system applies the recommended settings if the switch is on.
3. **Given** the name "Farm-1" is in use, **When** the operator types it, **Then** the name field shows "An emulator with
   this name exists." and **Create** is off.
4. **Given** the copy source is running, **When** the operator starts the copy, **Then** the system shows "Stop Farm-1
   before you copy it." and does not start.
5. **Given** the emulator tool fails during the work, **When** the work stops, **Then** the row shows the error and the
   list shows only the instances that exist.

---

### User Story 5 - Delete an instance (Priority: P2)

The operator selects **Delete** in the "⋮" menu of a row, on the desktop or on the phone. A confirmation dialog shows.
After the confirmation the system makes an account backup of the game on the instance, and then removes the instance
and its data. The backup stays after the delete.

**Why this priority**: The operator removes instances that are broken or no longer in use. This is rare, but the
operator must not need the LDPlayer manager for it.

**Independent Test**: Delete a test instance with no queues. The row goes away, and LDPlayer does not list the instance.

**Acceptance Scenarios**:

1. **Given** LDPlayer-4 has the game with a signed-in account and no queue uses it, **When** the operator selects
   Delete, **Then** the dialog "Delete emulator LDPlayer-4?" says "GameBot backs up the game account first. Then it
   removes the emulator with all its apps. You cannot undo this." The red button **Delete** starts the job. Account
   backups shows the new backup, and LDPlayer does not list LDPlayer-4.
2. **Given** queues use the instance, **When** the operator selects Delete, **Then** the dialog names the queues and
   **Delete** is off. The text says "Change these queues to use another emulator first."
3. **Given** the instance is running, **When** the operator confirms, **Then** the system makes the backup, stops the
   instance, and then removes it.
4. **Given** the backup fails (for example the game is not signed in, or root cannot be turned on), **When** the job
   stops, **Then** the system does not delete the instance. The row shows Failed with the reason, and the row "⋮" menu
   has **Delete without backup**.
5. **Given** the backup failed, **When** the operator selects **Delete without backup** and confirms the dialog
   "Delete LDPlayer-4 without a backup?", **Then** the system removes the instance with no backup.
6. **Given** the game is not installed on the instance, **When** the operator deletes it, **Then** the system makes no
   backup and removes the instance.
7. **Given** the phone, **When** the operator deletes an instance, **Then** the same dialog and the same job run as on
   the desktop.

---

### User Story 6 - Start and stop an instance (Priority: P3)

Each row has a Start or Stop icon button. The operator can start or stop an instance without the LDPlayer manager.

**Why this priority**: It helps when the operator changes settings or prepares a new instance. Queues already start
instances on their own.

**Independent Test**: Select Start on a stopped instance. The chip changes to Running. Select Stop. The chip changes to
Stopped.

**Acceptance Scenarios**:

1. **Given** a stopped instance, **When** the operator selects Start, **Then** the instance starts and the chip shows
   Running.
2. **Given** a running queue uses the instance, **When** the operator selects Stop, **Then** the system asks for a
   confirmation that names the queue.

---

### User Story 7 - A Settings area that is not crowded (Priority: P2)

The Settings area gets one more page. On the desktop, a vertical side navigation on the left of the Settings area
replaces the sub-tab row. It has two groups with a heading each:

- **Emulators and games**: Emulators, Game install, Account backups, Gamepacks.
- **System**: Execution logs, Alert settings, Execution, Configuration, Update.

The selected page has the selected style. The page content is on the right of the side navigation. On the phone, the
More page shows the same two groups as section headings over its menu rows, in the same order.

**Why this priority**: The user asks for it. With 9 pages, the sub-tab row does not fit at 1024 px.

**Independent Test**: Open Settings at 1024 px width. All pages are reachable with no sideways scroll, and the groups show
on the desktop and on the phone (More page) in the same order.

**Acceptance Scenarios**:

1. **Given** the desktop at 1024 px width, **When** the operator opens Settings, **Then** the side navigation shows the
   two groups with all 9 pages, and each page is reachable with one click and no sideways scroll.
2. **Given** the desktop, **When** the operator selects the Settings tab, **Then** Execution logs opens, as now
   (rule N4).
3. **Given** the phone, **When** the operator opens More, **Then** the rows show in the same groups and order as on the
   desktop. The Execution page stays hidden on the phone, and the "Desktop only" group stays last.
4. **Given** an old link to a Settings page (for example `/game-install`), **When** the operator opens it, **Then** the
   same page opens.

---

### Edge Cases

- The emulator software is not installed or GameBot cannot find it: the page shows the empty state and no actions.
- An instance is added, removed, or renamed outside GameBot: the next refresh shows the change. A form that is open for a
  removed instance shows "This emulator does not exist anymore." on save.
- The settings file of an instance is missing or damaged: the row shows "—" for the values, and the edit form shows an
  error and is read-only.
- A name has characters that the emulator tool cannot use (for example a comma or a quote): the name field shows an error.
- The CPU cores or the memory are more than the computer has: the form shows a warning, but the operator can save.
- Two browser tabs change the same instance: the last save wins, and the list shows the values that the emulator has.
- An account backup job or a game install runs on the instance: create, delete, settings change, start, and stop of that
  instance are off, and the tooltip tells why.
- A queue refers to an instance by index, and an instance with a lower index is deleted: the system does not change the
  index of other instances (LDPlayer keeps the indexes), so the queue stays correct.
- Create or copy takes a long time: the page stays usable, and the row shows "Creating" until the work ends.
- The service stops during a create or copy: at the next service start, the row shows Failed with the text "The service
  stopped during the work." GameBot does not delete the instance on its own (FR-017b).

## Requirements *(mandatory)*

### Functional Requirements

**Emulator type contract**

- **FR-001**: The system MUST do all emulator control through one common contract for emulator types. The contract MUST
  cover: find the emulator, list the instances with their state and settings, start, stop, restart, read the settings,
  change the settings, create, copy, delete, and change the root setting.
- **FR-002**: Each emulator type MUST tell which functions and settings it supports. The page MUST hide a setting that
  the type does not support and turn off an action that the type does not support.
- **FR-003**: LDPlayer MUST be the only emulator type at this time. The existing functions (ensure emulator running,
  restart, device recovery of queues, session restart, root change of account backups, emulator selection of game
  install) MUST use the contract and MUST give the same results as before the change.
- **FR-004**: Each instance MUST have a key that is unique over all emulator types (the emulator type and the instance
  index or name). Queues and actions that refer to an LDPlayer instance now MUST work with no change in their stored data.

**List**

- **FR-005**: The Emulators page MUST show all instances in one list with the columns: name, emulator type, state chip
  (Running, Stopped, Waiting, Creating, Deleting, Failed), screen size (width x height, DPI), CPU cores, memory, root
  (On, Off), and number of queues that use the instance.
- **FR-006**: The list MUST mark each instance whose settings are not the recommended settings and MUST name the
  settings that are different.
- **FR-007**: The page MUST have a **Refresh** action. The page MUST read the state again when it opens.

**Settings**

- **FR-008**: The operator MUST be able to change these settings of an instance: screen width, screen height, DPI, CPU
  cores (1 to 4), memory (one of the values the emulator type allows), frame rate (one of the values the emulator type
  allows), lock window, auto rotate, and root.
- **FR-009**: The form MUST check each value before the save and MUST show the error under the field (rule F5).
- **FR-010**: For a running instance, the system MUST ask for a restart before it writes the settings. The system MUST
  stop the instance, write the settings, and start the instance again.
- **FR-011**: The system MUST NOT change the settings of an instance or delete it while a running queue, an account
  backup job, or a game install uses it. The message MUST name the user (the queue or the job). The account backup that
  a delete job makes itself (FR-018a) does not block that delete. Stop follows FR-020.
- **FR-012**: The form MUST have **Use recommended settings**, which fills all fields with the recommended values. The
  row "⋮" menu MUST have **Apply recommended settings**, which applies them with the same rules as a save.
- **FR-012a**: When N instances (N ≥ 1) are "Not recommended", the page header MUST show the secondary button
  **Apply to N emulators**. The button opens the shared confirmation dialog "Apply the recommended settings to N
  emulators?", which lists the instances and says that running instances restart. After the confirmation, the system
  applies the settings to each instance with the rules of FR-010 and FR-011. It MUST skip an instance that a running
  queue or a job uses. The result MUST tell how many instances changed and MUST name each skipped instance with the
  reason.
- **FR-013**: The root field MUST be read-only while an account backup root change record exists for the instance.

**Create, copy, delete, start, stop**

- **FR-014**: The operator MUST be able to make a new instance of an emulator type with a name, as "Empty" or as
  "Copy of" a stopped instance.
- **FR-014a**: A copy MUST get a new random device identity (IMEI, IMSI, SIM serial, Android ID, MAC address), so
  that the game does not see two instances as one device. The model and the manufacturer MUST stay the same as in the
  source.
- **FR-015**: The name MUST be unique in its emulator type, 1 to 40 characters, and MUST NOT contain characters that the
  emulator type cannot use. The form MUST tell the operator why a name is not valid.
- **FR-016**: The switch "Use recommended settings" MUST be on by default in the create form. When it is on, the system
  MUST apply the recommended settings after it makes the instance.
- **FR-017**: Create, copy, and delete MUST run in the background as emulator jobs. Only one emulator job MUST run at a
  time. Other jobs MUST wait in line in the order of the requests. The row MUST show "Waiting", then "Creating" (or
  "Deleting"), and then the result.
- **FR-017a**: A new instance MUST stay stopped after the system makes it. The success message of an empty instance
  MUST have the link "Install the game", which opens Game install with this instance selected.
- **FR-017b**: The system MUST store each emulator job, so that the job stays after a service restart. At the start,
  the service MUST set each job that did not end to Failed with the text "The service stopped during the work." The
  system MUST NOT delete the instance of such a job on its own. The operator can delete it or start the job again.
- **FR-017c**: The row "⋮" menu of a failed job MUST have **Try again**, which starts the same job again, and
  **Dismiss**, which removes the job result from the row. When a failed create or copy made no instance, Dismiss also
  removes the row.
- **FR-018**: Delete MUST ask for a confirmation with the shared dialog (rule D1), on the desktop and on the phone. The
  dialog MUST say that GameBot backs up the game account first, that the apps are lost, and that the operator cannot
  undo this.
- **FR-018a**: Before the delete, the delete job MUST make an account backup of the game on the instance with the account
  backup function (feature 231). The job MUST start the instance for the backup when it is stopped, and MUST stop it
  before the delete. The backup MUST stay after the delete. When the game is not installed on the instance, the job
  MUST skip the backup.
- **FR-018b**: When the backup fails, the system MUST NOT delete the instance. The row MUST show Failed with the reason,
  and the row "⋮" menu MUST then have **Delete without backup**. This action MUST ask for its own confirmation
  ("Delete <name> without a backup?") and then delete with no backup.
- **FR-019**: The system MUST NOT delete an instance that a queue refers to. The dialog MUST name these queues.
- **FR-020**: The operator MUST be able to start and stop an instance from its row. Stop of an instance that a running
  queue uses MUST ask for a confirmation.

**Recommended settings**

- **FR-021**: The system MUST have the recommended settings. Their default values are the values of "LDPlayer-4":
  screen 540 x 960 at 240 DPI, 4 CPU cores, 4096 MB memory, lock window on, auto rotate on, and root off. The default
  frame rate is 30 FPS, so that more instances can run at the same time.
- **FR-022**: The Emulators page MUST show a card "Recommended settings" under the list, with the values as key-value
  rows (rule P3) and an **Edit** button. **Edit** opens the same form as an instance, in the side panel (rule D2), with
  the same checks (FR-009). **Save** stores the values on the service, so that they stay after a restart and an update.
  The form MUST have **Reset to defaults**, which fills the fields with the default values (FR-021).
- **FR-022a**: A change of the recommended settings MUST NOT change any instance. The list MUST compare each instance
  with the new values at once (FR-006).

**Logs and alerts**

- **FR-022b**: The system MUST write each emulator change (settings change, apply of the recommended settings, create,
  copy, delete, start, stop, change of the recommended settings) to the service log. The entry MUST have the emulator
  type, the instance name and index, the action, and for a settings change the old and the new values.
- **FR-022c**: A failed emulator job or a failed settings change MUST make an alert event with the instance name and the
  error text, so that the alert targets can send it.

**Navigation and UX**

- **FR-023**: The Emulators page MUST be a page of the Settings area and MUST follow docs/ui-guidelines.md: the shared
  list component (L1 to L14), the side panel for the edit form (D2), the form rules (F1 to F6), and the confirmation
  dialog (D1). Row actions on the desktop MUST be Start or Stop, Edit, and "⋮" (Apply recommended settings, Copy,
  Delete as the last item).
- **FR-024**: On the desktop, the Settings area MUST show a vertical side navigation with the groups "Emulators and
  games" (Emulators, Game install, Account backups, Gamepacks) and "System" (Execution logs, Alert settings, Execution,
  Configuration, Update), in this order, in place of the sub-tab row. All pages MUST be reachable at 1024 px width with
  no sideways scroll. The phone More page MUST show the same groups as section headings. Old page addresses MUST still
  work. The Authoring sub-tab row does not change.
- **FR-025**: docs/ui-guidelines.md (rules N4 and N5, and a new rule for the Emulators page) and
  docs/mobile-ui-principles.md MUST describe the new navigation and the new page.
- **FR-026**: The phone support level of the Emulators page MUST be `full`: the list as phone rows, Start or Stop as the
  row action, the edit form and the create form as full pages, and Delete in "⋮". The page MUST follow
  docs/mobile-ui-principles.md.
- **FR-027**: All new text on the page MUST be STE.

### Key Entities

- **Emulator type**: an emulator product. Attributes: name (for example "LDPlayer"), found or not found, the version, and
  the list of supported functions and settings.
- **Emulator instance**: one virtual device. Attributes: emulator type, index, name, state, settings, device address
  for the device connection, and the list of queues and jobs that use it.
- **Instance settings**: screen width, screen height, DPI, CPU cores, memory, frame rate, lock window, auto rotate, root.
- **Recommended settings**: one stored set of instance settings that the operator can change. The system compares it
  with each instance and applies it on request. It has default values (FR-021).
- **Emulator job**: a create, copy, or delete work that runs in the background. Only one job runs at a time. Attributes:
  instance, kind, state (Waiting, Running, Done, Failed), request time, error text, and for a delete the account backup
  that it made (or "backup failed" / "no game"). Jobs are stored and stay after a service restart.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: The operator can change an instance to the recommended settings in at most 3 clicks from the Emulators page.
- **SC-002**: The operator can make a new instance with the recommended settings in less than 1 minute of own work, with
  no use of the LDPlayer manager.
- **SC-003**: After the change, 100% of the existing emulator functions (ensure emulator running, restart, device
  recovery, session restart, root change, game install selection) give the same results as before, and all existing
  tests pass.
- **SC-004**: An instance that the operator made with the recommended settings runs the game with the same image
  detection results as LDPlayer-4.
- **SC-005**: At 1024 px width, each Settings page is reachable with 1 click and no sideways scroll.
- **SC-006**: The list shows the state of 10 instances in less than 3 seconds after the page opens.
- **SC-007**: A test emulator type can show in the list and pass the emulator function tests with no change outside its
  own implementation.

## Assumptions

- The recommended settings come from the file of LDPlayer-4 (`leidian4.config`, read on 2026-12-15): resolution
  540 x 960, DPI 240, 4 CPU cores, 4096 MB memory, lock window on, auto rotate on, root off. LDPlayer-4 has the frame
  rate value 0 (the LDPlayer default). The operator chose 30 FPS as the default in place of it (Clarifications).
  Settings that are the same on all instances (network, hotkeys, device identity) are not part of the recommended
  settings and are not on the form.
- The LDPlayer command line tool supports add, copy, remove, modify (resolution, CPU, memory, lock window, auto rotate,
  root), launch, quit, and reboot. The frame rate is not a `modify` option; the plan decides how to write it while the
  instance is stopped.
- Rename of an instance is out of scope, because queues can refer to an instance by name.
- The edit form does not show device identity settings (model, manufacturer, IMEI, phone number, MAC address). The
  only identity change is the new random identity of a copy (FR-014a).
- The service runs on the same Windows computer as the emulator, as now.
- The list does not refresh on its own. The operator uses Refresh or opens the page again.
- No second emulator type is part of this feature. Only a test fake proves the contract.
