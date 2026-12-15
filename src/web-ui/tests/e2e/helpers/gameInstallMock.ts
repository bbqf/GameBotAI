import type { Page } from '@playwright/test';
import { json, mockAuthoringApi } from './authoringMock';

/**
 * A mocked API for the Game install page tests (feature 230). It sits on top of `mockAuthoringApi` (the games).
 * The first install of the Google Play source waits for the Google sign-in. The first install without Google waits
 * for the risk decision. `POST /api/installs/{id}/accept-risk` ends the job with `installed`.
 */
export type GameInstallMockState = {
  calls: string[];
  starts: unknown[];
  acceptedRisk: boolean;
};

const NOW = '2026-12-14T10:00:00.000Z';
const LATER = '2026-12-14T10:29:00.000Z';
const SHA_FILE = Array.from({ length: 32 }, () => 'AB').join(':');
const SHA_TRUSTED = Array.from({ length: 32 }, () => 'CD').join(':');

// A PNG of 1 x 1 pixel.
const PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==', 'base64');

const job = (sourceType: string, state: string, extra: Record<string, unknown> = {}) => ({
  id: 'job-1',
  runId: 'run-1',
  order: 0,
  gameId: 'g1',
  gameName: 'Alpha Game',
  packageName: 'com.example.alpha',
  instanceIndex: 0,
  instanceName: 'Monday',
  deviceSerial: 'emulator-5554',
  sourceType,
  fileNames: [],
  timeoutMinutes: 30,
  state,
  fixSteps: [],
  actions: [],
  createdAtUtc: NOW,
  ...extra
});

/** A long Android text, to check that the result shows all of it. */
export const LONG_FAILURE_DETAILS =
  'config.arm64_v8a.apk has version 385. The base file has version 154618823041. The certificates must also agree. END-OF-TEXT';

const view = (j: ReturnType<typeof job>) => {
  const installed = j.state === 'installed';
  const failed = j.state === 'failed';
  return {
    run: {
      id: 'run-1',
      gameId: 'g1',
      sourceType: j.sourceType,
      jobIds: ['job-1'],
      state: installed || failed ? 'completed' : 'running',
      summary: { installed: installed ? 1 : 0, upToDate: 0, failed: failed ? 1 : 0, cancelled: 0, total: 1 },
      createdAtUtc: NOW,
      endedAtUtc: installed || failed ? NOW : null
    },
    jobs: [j]
  };
};

export type GameInstallMockOptions = {
  /** The install without Google fails at once with `split_set_invalid` and a long Android text. */
  failWithoutGoogle?: boolean;
};

export const mockGameInstallApi = async (page: Page, options: GameInstallMockOptions = {}): Promise<GameInstallMockState> => {
  await mockAuthoringApi(page);
  const state: GameInstallMockState = { calls: [], starts: [], acceptedRisk: false };
  let current: ReturnType<typeof job> | null = null;

  await page.route('**/api/**', async (route) => {
    const request = route.request();
    const url = new URL(request.url());
    const path = url.pathname.toLowerCase();
    const method = request.method();
    const ok = (body: unknown, status = 200) => route.fulfill({ status, headers: json, body: JSON.stringify(body) });

    if (!path.startsWith('/api/installs')) return route.fallback();
    state.calls.push(`${method} ${path}${url.search}`);

    if (path === '/api/installs/emulators') {
      return ok({ ldPlayerFound: true, items: [{ index: 0, name: 'Monday', state: 'running', deviceSerial: 'emulator-5554' }] });
    }
    if (path === '/api/installs/status') {
      return ok({
        gameId: 'g1', instanceIndex: 0, instanceName: 'Monday', deviceSerial: 'emulator-5554', deviceState: 'device',
        installed: false, installSource: 'unknown', hasPlayStore: true, hasGoogleAccount: false, hasTrustedCertificate: false
      });
    }
    if (path === '/api/installs' && method === 'GET') return ok({ items: [] });
    if (path === '/api/installs/trusted-certificates') return ok({ items: [] });
    if (path === '/api/installs/package-files') {
      return ok({ folder: 'C:\\GameBot\\data\\packages', files: [
        { fileName: 'alpha-7.0.159.apkm', kind: 'apkm', sizeBytes: 524288000, modifiedAtUtc: NOW, packageName: 'com.example.alpha', versionName: '7.0.159', versionCode: 70159 }
      ] });
    }
    if (path === '/api/installs/sources' && method === 'GET') {
      return ok({ items: [{ id: 's1', name: 'Own mirror with a long name for the phone', downloadUrl: 'https://files.example.org/very/long/path/alpha-7.0.159.apk', packageName: 'com.example.alpha', createdAtUtc: NOW, updatedAtUtc: NOW }] });
    }
    if (path === '/api/installs' && method === 'POST') {
      const body = request.postDataJSON() as { sourceType: string };
      state.starts.push(body);
      current = body.sourceType === 'apkPure' && options.failWithoutGoogle
        ? job('apkPure', 'failed', {
          errorCode: 'split_set_invalid',
          userMessage: 'The selected files do not belong together.',
          fixSteps: ['Select the files of one version of the game.'],
          details: LONG_FAILURE_DETAILS,
          endedAtUtc: NOW
        })
        : body.sourceType === 'apkPure'
        ? job('apkPure', 'awaitingRiskDecision', {
          stateText: 'Waiting for your decision',
          decisionDeadlineUtc: LATER,
          certificateCheck: {
            result: 'differentFingerprint', fileSha256: SHA_FILE, fileSha1: null, sourceLabel: 'APKPure', ignored: [],
            trusted: [{ packageName: 'com.example.alpha', sha256: SHA_TRUSTED, gamepackName: 'alpha-pack', gamepackVersion: '1.0.0', signatureStatus: 'valid', origin: 'catalog' }]
          }
        })
        : job(body.sourceType, 'waitingForSignIn', { stateText: 'Waiting for the Google sign-in', signInDeadlineUtc: LATER });
      return ok(view(current), 202);
    }
    if (path === '/api/installs/runs/run-1' && current) return ok(view(current));
    if (path === '/api/installs/job-1/screen') return route.fulfill({ status: 200, headers: { 'content-type': 'image/png' }, body: PNG });
    if (path === '/api/installs/job-1/accept-risk' && method === 'POST' && current) {
      state.acceptedRisk = true;
      current = job('apkPure', 'installed', {
        installedVersionName: '7.0.315', installedVersionCode: 385,
        certificateCheck: current.certificateCheck,
        riskAcceptance: { acceptedBy: null, acceptedAtUtc: NOW, checkResult: 'differentFingerprint', fileSha256: SHA_FILE, trustedSha256: [SHA_TRUSTED] },
        endedAtUtc: NOW
      });
      return ok(current);
    }
    if (path === '/api/installs/job-1' && current) return ok(current);
    if (path === '/api/installs/runs/run-1/cancel') return route.fulfill({ status: 202 });
    return ok({ title: 'not_found', detail: 'Not in the mock.', fixSteps: [], actions: [] }, 404);
  });

  return state;
};
