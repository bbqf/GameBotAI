# Quickstart: check Images and Backup & Restore (feature 209)

All commands run in `src/web-ui`.

1. `npm run lint` and `npm run build`: no errors.
2. `npx jest`: all tests pass. A subset run (for example `npx jest src/components/ui src/components/images src/pages/__tests__/BackupRestorePage src/pages/images`) can end with exit code 1 only because of the global coverage limits; read the test result lines.
3. Browser tests: `npm run build`, start `npm run preview -- --host --port 4174 --strictPort` in the background, then `npx playwright test tests/e2e/authoring-images-backup-layout.spec.ts --trace off`, then all files.
4. By hand at 1280 px: open Images, filter, open an image, overwrite it, run detect, delete it; upload a new image; open Backup & Restore, select items, download; switch to Restore, select a backup file, restore.
