# Contract: Web UI

## Navigation

- **N-01**: Each of these controls calls `navigateTo`:
  - the main tabs, the Authoring sub-tabs, and the Settings side navigation
  - the phone tab bar, and the rows and the back control of the More page
  - the desktop-only notice, and the configuration link of the connection banner
- **N-02**: `navigateTo` opens the main view of the target, also when the target is already open.
- **N-03**: The main tab Authoring opens the sub-tab Sequences. The main tab Settings opens Emulators.
- **N-04**: The order of the sub-tabs is Sequences, Commands, Games, Images, Backup & Restore. Sequences is the default.
- **N-05**: `?tab=<name>` opens the named sub-tab, also "Backup & Restore".
- **N-06**: After a navigation, the address has no item parameter (data-model, section 7). An old path that names an item (`/commands/...`, `/games/...`, `/sequences/...`, `/images/...`) or the old page `/triggers` changes to `/`.
- **N-07**: On a phone, a navigation adds one history entry when the position is different. Browser back opens the page that the operator left, with its session, queue, or entry.
- **N-08**: On the desktop, no history entry is added.
- **N-09**: Browser back and forward on a phone open the correct page for each area, also Emulators, Game install, and Account backups.

## Leave guard

- **G-01**: With unsaved edits, a navigation control asks one time. The question is the one that the editor shows on its back arrow.
- **G-02**: "Stay" (or Cancel) changes nothing: the editor, the edits, the active tab, and the address stay.
- **G-03**: "Leave" opens the main view of the selected target.
- **G-04**: With no unsaved edits, there is no question.
- **G-05**: The guards are: command, sequence, and game editors; the queue settings page (new and edit); a running queue whose automatic save failed or still runs; the entry page of a queue on a phone. The old trigger editor gets the guard too, because it uses the same hook.
- **G-06**: The phone back step asks as it does now. "Leave" then goes back.

## Queue status

- **S-01**: The chip, the filter, and the activity text follow the table in data-model, section 5. The Queues list, the phone cards, and the header of both detail pages use the same functions.
- **S-02**: The chip "Idle" has the class `ui-chip--idle` and the text "Idle".
- **S-03**: The options of the status filter are: All, Running, Idle, Paused, Stopped.
- **S-04**: The mark "Not live" shows in the Activity column of the desktop list and in the second line of the phone card.
- **S-05**: A queue with a failure-policy pause has the action "Resume" (row, phone menu, detail header, phone footer). After one Resume, the page reads the state again. The action stays "Resume" when a second pause is in force.
- **S-06**: An idle queue has the same actions as a running queue.
- **S-07**: This rule applies to the "Now" row of the card "Now running". When no sequence runs, the row shows "Paused after failures" or "Waiting for the device" if the activity text has this value. When `hasDueWork` is `false`, the words "Running — waiting until" and "Running — nothing scheduled" change to "Idle — waiting until" and "Idle — nothing scheduled".

## Monitor page

- **M-01**: The desktop columns are Name, State, Activity. The columns Device, Queue, and Sequence are removed.
- **M-02**: The Activity column and the second line on a phone show `sessionActivity` (data-model, section 6).
- **M-03**: The mark "Queue check failed" (test ID `queue-check-chip`) shows after the activity text when `ownerQueueDeviceLiveness` is `not_live`, for each State.
- **M-04**: The detail page has no row Device, and a row Queue only when the title does not contain the queue name.
- **M-05**: When the device check failed, the detail page has the row "Queue check". The row has the mark "Queue check failed" and this text: "The queue holds its work because its device check failed."
- **M-06**: When the queue name is not in the title, the list shows it one time, in its own line below the title. On the desktop this line is in the Name column.

## Device link

- **D-01**: The detail page of a running queue has two Device values: in "Now running" and in the Queue card. They are links when the monitor gives a `sessionId`. Without a `sessionId` they are plain text.
- **D-02**: The link is an `<a>` with the address `?area=monitoring&session=<sessionId>&fromQueue=<queueId>`. A normal click stays in the page. A click with Ctrl opens a new browser tab.
- **D-03**: The accessible name is "`<value>`, open the monitor of this emulator".
- **D-04**: The link asks the leave guard first.
- **D-05**: The Monitor detail page opens and the Monitor tab is active.
- **D-06**: The back arrow of this page opens the detail page of the queue. On a phone it is a step back in the history. When the queue does not exist, the Queues list shows with an error message.
- **D-07**: The touch target of the link is 44 px high or more on a phone.
