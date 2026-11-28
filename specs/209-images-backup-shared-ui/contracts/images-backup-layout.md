# Contract: Images and Backup & Restore layout (feature 209)

Desktop, 1280 px, unless a row says other.

| ID | Check |
|----|-------|
| I-01 | Images header: "Images", "Refresh" (secondary), "Upload image" (primary, last). The filter "Filter by ID" is above the list. |
| I-02 | "Images table": each row 56 px (±1); the thumbnail column 64 px (±1); each thumbnail (`.ui-thumb`) 40 x 40 px (±1). |
| I-03 | The filter "gold" shows only ids with "gold" (any case). |
| I-04 | A row click opens the detail: "Back" button, heading = the id, "Delete" in the header. |
| I-05 | Detail: `.ui-detail-grid` with the right column 320 px (±1) holding "Replace image" and "Detect"; the left column holds "Preview" and "Details". |
| I-06 | Delete (row menu or header) opens "Delete image <id>?"; confirm → the list with "Image deleted.". |
| I-07 | "Upload image" opens "New image" with the cards "Upload a file" and "Capture from emulator" and the footer bar (Cancel, Upload last). Upload with no id shows "Enter an image ID.". |
| B-01 | Backup & Restore: header "Backup & Restore"; radio group "Mode" with "Backup" (checked) and "Restore". |
| B-02 | Backup: "Select all" rows and item rows are 56 px (±1); "Select all" shows "<n> of <m>"; after one item click the select-all checkbox is mixed. |
| B-03 | Footer: "0 items selected" and "Download backup" off; after a click on "Select all" of Commands: "<m> items selected" and the button on. |
| B-04 | Restore (mocked check with 3 conflicts of 209 items): card "2. Check the content" with "These items exist and will be replaced:"; footer "209 items · 3 replaced"; Restore opens "Restore 209 items?" with "3 items will be replaced. You cannot undo this.". |
| B-05 | Switch to Restore and back: the Backup selection stays. |
| X-01 | At 1024 x 768: no sideways scroll on the images list, the image detail, and Backup & Restore. |
