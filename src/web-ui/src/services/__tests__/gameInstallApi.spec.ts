import { apiGet, apiPost } from '../../lib/api';
import {
  InstallApiError,
  cancelInstallRun,
  getInstallStatus,
  isEndState,
  listInstallEmulators,
  listInstalls,
  startInstall
} from '../gameInstallApi';

jest.mock('../../lib/api', () => ({
  ...jest.requireActual('../../lib/api'),
  apiGet: jest.fn(),
  apiPost: jest.fn()
}));

const mockGet = apiGet as jest.MockedFunction<typeof apiGet>;
const mockPost = apiPost as jest.MockedFunction<typeof apiPost>;

const ok = (body: unknown, status = 200) => ({ ok: true, status, json: async () => body }) as unknown as Response;
const fail = (status: number, body?: unknown) =>
  ({ ok: false, status, json: async () => { if (body === undefined) throw new Error('no body'); return body; } }) as unknown as Response;

describe('game install API client', () => {
  beforeEach(() => jest.resetAllMocks());

  it('reads the emulator list', async () => {
    mockGet.mockResolvedValue(ok({ ldPlayerFound: true, items: [{ index: 0, name: 'Monday', state: 'running', deviceSerial: 'emulator-5554' }] }));

    await expect(listInstallEmulators()).resolves.toMatchObject({ ldPlayerFound: true });
    expect(mockGet).toHaveBeenCalledWith('/api/installs/emulators');
  });

  it('gives empty lists for an answer of an unexpected form', async () => {
    mockGet.mockResolvedValue(ok({}));
    await expect(listInstallEmulators()).resolves.toEqual({ ldPlayerFound: false, items: [] });
    await expect(listInstalls()).resolves.toEqual([]);

    mockGet.mockResolvedValue(ok([]));
    await expect(listInstallEmulators()).resolves.toEqual({ ldPlayerFound: false, items: [] });

    mockPost.mockResolvedValue(ok({ run: { id: 'r1' } }, 202));
    await expect(startInstall({ gameId: 'g', instanceIndexes: [0], sourceType: 'googlePlay' })).resolves.toMatchObject({ run: { id: 'r1' }, jobs: [] });
  });

  it('starts a run with the request body', async () => {
    mockPost.mockResolvedValue(ok({ run: { id: 'r1' }, jobs: [] }, 202));

    await expect(startInstall({ gameId: 'g', instanceIndexes: [0, 1], sourceType: 'googlePlay' })).resolves.toMatchObject({ run: { id: 'r1' } });
    expect(mockPost).toHaveBeenCalledWith('/api/installs', { gameId: 'g', instanceIndexes: [0, 1], sourceType: 'googlePlay' });
  });

  it('maps a problem answer to InstallApiError with the fix steps and the run id', async () => {
    mockPost.mockResolvedValue(fail(409, {
      title: 'install_in_progress', detail: 'An install runs on this emulator.', fixSteps: ['Wait.'], actions: ['openRun'], runId: 'r9'
    }));

    const error = await startInstall({ gameId: 'g', instanceIndexes: [0], sourceType: 'googlePlay' }).catch((e) => e);

    expect(error).toBeInstanceOf(InstallApiError);
    expect(error).toMatchObject({ status: 409, code: 'install_in_progress', message: 'An install runs on this emulator.', fixSteps: ['Wait.'], actions: ['openRun'], runId: 'r9' });
  });

  it('gives a plain error when the answer has no body', async () => {
    mockPost.mockResolvedValue(fail(500));

    await expect(cancelInstallRun('r1')).rejects.toMatchObject({ code: 'http_500' });
  });

  it('puts only the given values in the query', async () => {
    mockGet.mockResolvedValue(ok({ items: [{ id: 'j1' }] }));

    await expect(listInstalls({ limit: 20 })).resolves.toEqual([{ id: 'j1' }]);
    expect(mockGet).toHaveBeenCalledWith('/api/installs?limit=20');

    mockGet.mockResolvedValue(ok({ gameId: 'g' }));
    await getInstallStatus('g', { instanceIndex: 0 });
    expect(mockGet).toHaveBeenLastCalledWith('/api/installs/status?gameId=g&instanceIndex=0');
  });

  it('knows the end states', () => {
    expect(isEndState('installed')).toBe(true);
    expect(isEndState('timedOut')).toBe(true);
    expect(isEndState('downloading')).toBe(false);
  });
});
