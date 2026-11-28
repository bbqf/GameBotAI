# Quickstart: check the step editor (feature 208)

All commands run in `src/web-ui`.

1. `npm run lint` and `npm run build`: no errors.
2. `npx jest`: all tests pass. A subset run (for example `npx jest src/components/steps src/components/sequences src/pages/__tests__/SequencesPage src/components/commands`) can end with exit code 1 only because of the global coverage limits; read the test result lines.
3. Browser tests: `npm run build`, start `npm run preview -- --host --port 4174 --strictPort` in the background, then `npx playwright test tests/e2e/authoring-step-editor.spec.ts --trace off`, then all files.
4. By hand at 1280 px: open a sequence with a loop and an if; edit a step and Apply; edit and Cancel; Duplicate a loop; Move down; Delete; drag a step; open a command, edit a tap step, add a swipe step; save both and check the saved data in the list.
