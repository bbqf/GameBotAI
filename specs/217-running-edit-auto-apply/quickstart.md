# Quickstart: check feature 217 by hand

1. Start the service and the web UI. Make a queue with a linked template that has three entries, one of them a Timer.
2. Start the queue.
3. **Desktop auto-save**: open the queue on the desktop. Disable an entry. The Template card shows "Saved" within
   2 seconds, with no click. The "Save to template" button is not there.
4. **Typing delay**: change a parameter value. The card shows "Saving…" only after you stop typing, then "Saved".
5. **Invalid edit**: set a Timer entry to Timer with no time. The field error shows. The card does not show "Saved"
   for this edit.
6. **Automatic apply while a sequence runs**: disable an entry while a sequence runs. The notice shows "Changes apply
   after the current sequence." When the sequence ends, the notice shows "1 change applied to the running queue." for
   about 10 seconds. The queue was never in the state "paused".
7. **Operator pause**: pause the queue, wait for "paused", then enable the entry again. The notice shows the applied
   change, and the queue stays paused. Resume it.
8. **Idle hold**: wait for an idle pause (the queue waits for the Timer). Make an edit. The change applies within
   5 seconds.
9. **Phone**: open the same queue on a phone-width window. Toggle an entry. The notice shows the same texts.
10. **Leave with an error**: stop the service, make an edit, click Back. The page asks "Some edits are not saved.
    Leave the page?".
