# Quickstart: Settings pages

1. Run `npm --prefix C:\src\GameBot\src\web-ui run dev` against a service, or run the browser tests with the mock
   helper `tests/e2e/helpers/settingsMock.ts`.
2. Desktop: open Settings and each sub-tab. Compare with `docs/ui-guidelines/6-settings-pages.png`.
3. Execution logs: filter by "Failed", open a run with the chevron, check the chips and the row heights.
4. Configuration: Edit a parameter, Apply, and check that one update call has one key; check a read-only row.
5. Gamepacks: check the main action per row, the "⋮" menu, the switches, and the catalog card.
6. Update: check the key-value card, the header actions, and the confirm dialog.
7. Execution: start a session, click its row, run a command; no SessionId field.
8. Phone (360 px): More › Configuration, Gamepacks, Update.
9. Tests (from `src/web-ui`): `npx jest`; `npx playwright test tests/e2e/settings-pages-layout.spec.ts tests/e2e/settings-pages-layout.mobile.spec.ts --trace off`.
