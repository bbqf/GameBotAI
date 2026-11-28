# Quickstart: check the queue detail pages (feature 210)

All commands run in `src/web-ui`.

1. `npm run lint`, `npm run build`, and `npx tsc --noEmit -p .`: no errors.
2. `npx jest`: all tests pass. A subset run (for example `npx jest src/components/queues src/pages/__tests__/QueuesPage src/__tests__`) can end with exit code 1 only because of the global coverage limits; read the test result lines.
3. Browser tests: `npm run build`, start `npm run preview -- --host --port 4174 --strictPort` in the background, then `npx playwright test tests/e2e/queue-detail-layout.spec.ts tests/e2e/queue-detail-layout.mobile.spec.ts --trace off`, then all files.
4. By hand at 1280 px and 360 x 640: open a stopped queue, edit an entry and Apply, save to template, open Settings and save, create a queue, start the queue, pause, resume, stop; on the phone open a queue, open an entry, change a value, go back.
