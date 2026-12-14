import type { Page } from '@playwright/test';
import { json, mockAuthoringApi } from './authoringMock';

/**
 * A mocked API for the Account backups page tests (feature 231). It sits on top of `mockAuthoringApi` (the games, with
 * the game g1 and the package com.example.alpha). Monday has root access off; Exo has root access on. A backup ends at
 * once with `done`.
 */
export type AccountBackupsMockState = {
  calls: string[];
  backups: unknown[];
  restores: unknown[];
};

const NOW = '2026-12-14T10:00:00.000Z';
const PACKAGE = 'com.example.alpha';

const backup = (id: string, name: string, instance: string) => ({
  id,
  name,
  note: id === 'b1' ? 'Farm account with a long note that must wrap on the phone screen and not make it scroll sideways' : null,
  gameId: 'g1',
  gameName: 'Alpha Game',
  packageName: PACKAGE,
  sourceInstanceName: instance,
  sourceInstanceIndex: 0,
  sourceDeviceSerial: 'emulator-5554',
  gameVersionName: '7.0.241',
  gameVersionCode: 70241,
  createdAtUtc: NOW,
  reason: 'manual',
  files: []
});

export const mockAccountBackupsApi = async (page: Page): Promise<AccountBackupsMockState> => {
  await mockAuthoringApi(page);
  const state: AccountBackupsMockState = { calls: [], backups: [], restores: [] };
  const job = (kind: string, state2: string, extra: Record<string, unknown> = {}) => ({
    id: `job-${kind}`, kind, state: state2, packageName: PACKAGE, gameName: 'Alpha Game', instanceName: 'Monday', instanceIndex: 0,
    deviceSerial: 'emulator-5554', confirmations: [], createdAtUtc: NOW, fixSteps: [], actions: [], ...extra
  });

  await page.route('**/api/**', async (route) => {
    const request = route.request();
    const url = new URL(request.url());
    const path = url.pathname.toLowerCase();
    const method = request.method();
    const ok = (body: unknown, status = 200) => route.fulfill({ status, headers: json, body: JSON.stringify(body) });

    if (!path.startsWith('/api/account-backups')) return route.fallback();
    state.calls.push(`${method} ${path}${url.search}`);

    if (path === '/api/account-backups/declarations') {
      return ok({ items: [{ packageName: PACKAGE, paths: [{ location: 'private', path: 'shared_prefs/login.xml', optional: false }], source: 'gamepack' }] });
    }
    if (path === '/api/account-backups/emulators') {
      return ok({ ldPlayerFound: true, items: [
        { index: 0, name: 'Monday', state: 'running', deviceSerial: 'emulator-5554', rootMode: false },
        { index: 1, name: 'Exo with a long instance name', state: 'running', deviceSerial: 'emulator-5556', rootMode: true }
      ] });
    }
    if (path === '/api/account-backups/precheck') {
      const body = request.postDataJSON() as { kind: string; instanceIndex?: number };
      const name = body.instanceIndex === 1 ? 'Exo with a long instance name' : 'Monday';
      const needs = body.kind === 'restore' ? ['replaceAccount'] : body.instanceIndex === 0 ? ['rootRestart'] : [];
      return ok({ instanceName: name, instanceStopped: false, gameInstalled: true, needsConfirmation: needs });
    }
    if (path === '/api/account-backups' && method === 'GET') {
      return ok({ items: [backup('b1', 'Main account', 'Monday'), backup('b2', 'Second', 'Exo with a long instance name')], lastRestores: [] });
    }
    if (path === '/api/account-backups' && method === 'POST') {
      state.backups.push(request.postDataJSON());
      return ok(job('backup', 'done', { backupName: 'Alpha Game 2026-12-14 10:00' }), 202);
    }
    if (path === '/api/account-backups/restores') {
      state.restores.push(request.postDataJSON());
      return ok(job('restore', 'done', { backupName: 'Main account', instanceName: 'Exo with a long instance name' }), 202);
    }
    if (path.startsWith('/api/account-backups/jobs/')) return ok(job('backup', 'done', { backupName: 'Alpha Game 2026-12-14 10:00' }));
    return ok({ title: 'not_found', detail: 'Not found.', fixSteps: [], actions: [] }, 404);
  });
  return state;
};
