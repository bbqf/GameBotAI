import type { Page } from '@playwright/test';
import { json, mockAuthoringApi } from './authoringMock';

/**
 * A mocked API for the Emulators page tests (feature 234). It sits on top of `mockAuthoringApi`. Monday is stopped and
 * has the recommended settings. Exo is running and has 2048 MB of memory.
 */
export type EmulatorsMockState = {
  calls: string[];
  bodies: unknown[];
  rows: Record<string, unknown>[];
};

const DEFAULTS = { width: 540, height: 960, dpi: 240, cpuCores: 4, memoryMb: 4096, frameRate: 30, lockWindow: true, autoRotate: true, root: false };

const LIMITS = {
  allowedMemoryMb: [1024, 2048, 4096, 8192], allowedFrameRates: [20, 30, 40, 60], cpuCoresMin: 1, cpuCoresMax: 4, dpiMin: 120, dpiMax: 640,
  sizeMin: 320, sizeMax: 4096, nameMaxLength: 40, nameForbiddenCharacters: ',"\\/:*?<>|'
};

const row = (index: number, name: string, state: string, memoryMb: number) => ({
  key: `ldplayer:${index}`, typeId: 'ldplayer', typeName: 'LDPlayer', index, name, state, deviceSerial: `emulator-${5554 + index * 2}`,
  settings: { ...DEFAULTS, memoryMb }, effectiveFrameRate: 30,
  differences: memoryMb === 4096 ? [] : [{ name: 'memory', actual: String(memoryMb), expected: '4096' }],
  queues: [], rootLocked: false
});

export const mockEmulatorsApi = async (page: Page): Promise<EmulatorsMockState> => {
  await mockAuthoringApi(page);
  const state: EmulatorsMockState = { calls: [], bodies: [], rows: [row(0, 'Monday', 'stopped', 4096), row(1, 'Exo', 'running', 2048)] };

  await page.route('**/api/**', async (route) => {
    const request = route.request();
    const url = new URL(request.url());
    const path = url.pathname.toLowerCase();
    const method = request.method();
    const ok = (body: unknown, status = 200) => route.fulfill({ status, headers: json, body: JSON.stringify(body) });

    if (!path.startsWith('/api/emulators')) return route.fallback();
    state.calls.push(`${method} ${path}${url.search}`);
    if (request.postData()) state.bodies.push(JSON.parse(request.postData() as string));

    if (path === '/api/emulators' && method === 'GET') {
      const notRecommended = state.rows.filter((r) => (r.differences as unknown[]).length > 0).length;
      return ok({ anyTypeAvailable: true, items: state.rows, recommendedCount: state.rows.length - notRecommended, notRecommendedCount: notRecommended });
    }
    if (path === '/api/emulators/types') {
      return ok({ items: [{ typeId: 'ldplayer', name: 'LDPlayer', available: true, version: '9.1', capabilities: ['start', 'stop', 'frameRate', 'root'], limits: LIMITS }], hostCpuCores: 8, hostMemoryMb: 16384 });
    }
    if (path === '/api/emulators/recommended') return ok({ typeId: 'ldplayer', settings: DEFAULTS, defaults: DEFAULTS, isDefault: true });
    if (path.endsWith('/settings') && method === 'PUT') return ok(state.rows[0]);
    if (path.endsWith('/apply-recommended')) return ok({ batchId: 'b1', jobs: [{ id: 'j1', kind: 'apply-recommended', typeId: 'ldplayer', instanceName: 'Exo', state: 'waiting' }] }, 202);
    if (path === '/api/emulators' && method === 'POST') return ok({ id: 'j2', kind: 'create', typeId: 'ldplayer', instanceName: 'Farm-3', state: 'waiting' }, 202);
    if (method === 'DELETE') return ok({ id: 'j3', kind: 'delete', typeId: 'ldplayer', instanceName: 'Monday', state: 'waiting' }, 202);
    if (path.endsWith('/start') || path.endsWith('/stop')) return ok(state.rows[0], 202);
    return ok({ items: [] });
  });
  return state;
};
