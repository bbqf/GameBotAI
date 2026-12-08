import type { Page } from '@playwright/test';
import { json, mockAuthoringApi } from './authoringMock';

/**
 * A mocked API for the Settings pages tests (feature 212): Execution logs, Configuration, Gamepacks, Update, and
 * Execution. It sits on top of `mockAuthoringApi`: a route that this file does not know goes to that mock.
 * A test can read `state.updates` (the bodies of the configuration update calls) and `state.calls`.
 */
export type SettingsMockState = {
  calls: string[];
  /** The bodies of `PUT /api/config/parameters` and `PUT /api/config/files/*`, in order. */
  updates: Array<{ path: string; body: unknown }>;
  /** The names of the gamepack install calls, in order. */
  installs: unknown[];
  updateAvailable: boolean;
  canInstallHere: boolean;
};

const NOW = '2026-11-29T10:00:00.000Z';

const run = (id: string, name: string, type: string, finalStatus: 'running' | 'success' | 'failure', childCount: number, summary: string) => ({
  id,
  timestampUtc: NOW,
  executionType: type,
  finalStatus,
  childCount,
  objectRef: { objectType: type, objectId: id, displayNameSnapshot: name },
  summary,
});

/** 14 runs: one running, one failed with 2 steps, the others done. */
export const sampleRuns = () => [
  run('r1', 'Live run', 'sequence', 'running', 1, 'The run is in progress.'),
  run('r2', 'Failed run', 'sequence', 'failure', 2, 'The run failed at step 2.'),
  ...Array.from({ length: 12 }, (_, i) => run(`r${i + 3}`, `Done run ${i + 1}`, 'command', 'success', 0, `Command ${i + 1} done.`)),
];

const failedSubtree = {
  executionId: 'r2',
  finalStatus: 'failure',
  root: {
    nodeKind: 'sequence',
    executionId: 'r2',
    order: 0,
    label: 'Failed run',
    status: 'failure',
    children: [
      { nodeKind: 'tap', order: 1, label: 'Tap start', status: 'success', message: 'Tapped.', children: [] },
      { nodeKind: 'tap', order: 2, label: 'Tap finish', status: 'failure', message: 'The image was not found.', children: [] },
    ],
  },
};

const liveSubtree = {
  executionId: 'r1',
  finalStatus: 'running',
  root: {
    nodeKind: 'sequence',
    executionId: 'r1',
    order: 0,
    label: 'Live run',
    status: 'running',
    children: [{ nodeKind: 'tap', order: 1, label: 'Tap wait', status: 'running', children: [] }],
  },
};

const parameter = (name: string, source: string, value: string, isSecret = false) => ({ name, source, value, isSecret });

/** 7 parameters with the sources File, Environment, Configuration, Default, one secret, and GAMEBOT_PORT. */
export const sampleParameters = () => ({
  GAMEBOT_TESSERACT_LANG: parameter('GAMEBOT_TESSERACT_LANG', 'File', 'eng'),
  GAMEBOT_USE_ADB: parameter('GAMEBOT_USE_ADB', 'Default', 'true'),
  GAMEBOT_ADB_PATH: parameter('GAMEBOT_ADB_PATH', 'Environment', 'C:\\adb\\adb.exe'),
  GAMEBOT_DATA_DIR: parameter('GAMEBOT_DATA_DIR', 'Configuration', 'C:\\data'),
  GAMEBOT_API_KEY: parameter('GAMEBOT_API_KEY', 'File', 'secret-value', true),
  GAMEBOT_LOG_LEVEL: parameter('GAMEBOT_LOG_LEVEL', 'File', 'info'),
  GAMEBOT_PORT: parameter('GAMEBOT_PORT', 'NetworkFile', '5081'),
});

const snapshot = (parameters: Record<string, unknown>) => ({
  generatedAtUtc: NOW,
  serviceVersion: '1.12.0',
  dynamicPort: null,
  refreshCount: 1,
  envScanned: 10,
  envIncluded: 2,
  envExcluded: 8,
  parameters,
});

const catalog = () => ({
  gamepacks: [
    {
      name: 'alpha',
      installedVersion: '1.0.0',
      versions: [
        { version: '1.2.0', changelog: 'Adds a new daily', installed: false, updateAvailable: true },
        { version: '1.0.0', changelog: 'First release', installed: true, updateAvailable: false },
      ],
    },
    { name: 'beta', installedVersion: null, versions: [{ version: '0.1.0', changelog: 'New pack', installed: false, updateAvailable: true }] },
    { name: 'gamma', installedVersion: '2.0.0', versions: [{ version: '2.0.0', changelog: 'Latest', installed: true, updateAvailable: false }] },
  ],
});

export const mockSettingsApi = async (page: Page): Promise<SettingsMockState> => {
  await mockAuthoringApi(page);
  const state: SettingsMockState = { calls: [], updates: [], installs: [], updateAvailable: true, canInstallHere: true };
  let parameters: Record<string, unknown> = sampleParameters();

  await page.route('**/api/**', async (route) => {
    const request = route.request();
    const url = new URL(request.url());
    const path = url.pathname.toLowerCase();
    const method = request.method();
    const ok = (body: unknown) => route.fulfill({ status: 200, headers: json, body: JSON.stringify(body) });

    if (path === '/api/execution-logs' && method === 'GET') {
      state.calls.push(`${method} ${path}${url.search}`);
      const status = url.searchParams.get('filterStatus');
      const name = (url.searchParams.get('filterObjectName') ?? '').toLowerCase();
      const items = sampleRuns().filter((r) => (!status || r.finalStatus === status) && (!name || r.objectRef.displayNameSnapshot.toLowerCase().includes(name)));
      return ok({ items });
    }
    // Feature 228: the standard log and the verbose log setting.
    if (path === '/api/execution-logs/standard' && method === 'GET') {
      state.calls.push(`${method} ${path}${url.search}`);
      return ok({ items: [], nextCursor: null });
    }
    if (path === '/api/execution-logs/settings' && method === 'GET') return ok({ verboseEnabled: true, updatedAtUtc: null });
    if (path === '/api/execution-logs/r2/subtree') return ok(failedSubtree);
    if (path === '/api/execution-logs/r1/subtree') return ok(liveSubtree);

    if (path === '/api/config' && method === 'GET') return ok(snapshot(parameters));
    if (path === '/api/config/parameters' && method === 'PUT') {
      const body = request.postDataJSON() as { updates: Record<string, string | null> };
      state.updates.push({ path, body });
      for (const [key, value] of Object.entries(body.updates)) {
        const current = parameters[key] as { name: string; source: string; value: string; isSecret: boolean } | undefined;
        if (current) parameters = { ...parameters, [key]: { ...current, value: value ?? 'default', source: value === null ? 'Default' : 'File' } };
      }
      return ok(snapshot(parameters));
    }
    if (path === '/api/config/parameters/reorder' && method === 'PUT') return ok(snapshot(parameters));
    const file = /^\/api\/config\/files\/([^/]+)$/.exec(path);
    if (file && method === 'GET') {
      return ok({ fileName: decodeURIComponent(file[1]), parameters: { MaxEntries: parameter('MaxEntries', 'File', '500'), KeepDays: parameter('KeepDays', 'File', '30') } });
    }
    if (file && method === 'PUT') {
      state.updates.push({ path, body: request.postDataJSON() });
      return ok({ fileName: decodeURIComponent(file[1]), parameters: { MaxEntries: parameter('MaxEntries', 'File', '500'), KeepDays: parameter('KeepDays', 'File', '30') } });
    }

    if (path === '/api/gamepacks/catalog' && method === 'GET') return ok(catalog());
    if (path === '/api/gamepacks/catalog/settings') return ok({ location: 'C:\\catalog', allowInsecure: false, tokenSet: true });
    if (path === '/api/gamepacks/catalog/install' && method === 'POST') {
      state.installs.push(request.postDataJSON());
      return ok({ dryRun: false, valid: true, created: 1, updated: 0, removed: 0 });
    }

    if (path === '/api/update/status') {
      return ok({
        installedVersion: '1.12.0',
        canInstallHere: state.canInstallHere,
        installBlockedReason: state.canInstallHere ? null : 'notInstalled',
        lastCheck: state.updateAvailable
          ? { status: 'updateAvailable', installedVersion: '1.12.0', latestVersion: '1.13.0', notes: 'New daily view\n- Faster list\n- Fewer errors', checkedAtUtc: NOW }
          : null,
      });
    }
    if (path === '/api/update/check' && method === 'POST') {
      return ok({ status: 'updateAvailable', installedVersion: '1.12.0', latestVersion: '1.13.0', notes: 'New daily view\n- Faster list\n- Fewer errors', checkedAtUtc: NOW });
    }

    if (path === '/api/sessions/running') {
      return ok({ sessions: [{ sessionId: 's-1', gameId: 'g1', emulatorId: 'emulator-5554', startedAtUtc: NOW, lastHeartbeatUtc: NOW, status: 'Running' }] });
    }
    if (path === '/api/adb/devices') return ok([{ serial: 'emulator-5554', state: 'device' }]);

    return route.fallback();
  });

  return state;
};
