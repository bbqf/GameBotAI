import { apiDelete, apiGet, apiPost, apiPut } from '../../lib/api';
import {
  EmulatorApiError,
  applyRecommended,
  changeEmulatorSettings,
  createEmulator,
  deleteEmulator,
  dismissEmulatorJob,
  getRecommended,
  isJobActive,
  listEmulatorJobs,
  listEmulatorTypes,
  listEmulators,
  retryEmulatorJob,
  saveRecommended,
  startEmulator,
  stopEmulator,
  toEmulatorError
} from '../emulatorsApi';

jest.mock('../../lib/api', () => ({
  ...jest.requireActual('../../lib/api'),
  apiGet: jest.fn(),
  apiPost: jest.fn(),
  apiPut: jest.fn(),
  apiDelete: jest.fn()
}));

const mockGet = apiGet as jest.MockedFunction<typeof apiGet>;
const mockPost = apiPost as jest.MockedFunction<typeof apiPost>;
const mockPut = apiPut as jest.MockedFunction<typeof apiPut>;
const mockDelete = apiDelete as jest.MockedFunction<typeof apiDelete>;

const ok = (body: unknown, status = 200) => ({ ok: true, status, json: async () => body }) as unknown as Response;
const fail = (status: number, body?: unknown) =>
  ({ ok: false, status, json: async () => { if (body === undefined) throw new Error('no body'); return body; } }) as unknown as Response;

const settings = { width: 540, height: 960 };

describe('emulator API client', () => {
  beforeEach(() => jest.resetAllMocks());

  it('reads the list and fills the missing parts', async () => {
    mockGet.mockResolvedValue(ok({ anyTypeAvailable: true, items: [{ name: 'Monday' }], recommendedCount: 1, notRecommendedCount: 2 }));
    await expect(listEmulators()).resolves.toEqual({ anyTypeAvailable: true, items: [{ name: 'Monday' }], recommendedCount: 1, notRecommendedCount: 2 });
    expect(mockGet).toHaveBeenCalledWith('/api/emulators');

    mockGet.mockResolvedValue(ok({}));
    await expect(listEmulators()).resolves.toEqual({ anyTypeAvailable: false, items: [], recommendedCount: 0, notRecommendedCount: 0 });
  });

  it('reads the types and gives zeros for a null answer', async () => {
    mockGet.mockResolvedValue(ok({ items: [{ typeId: 'ldplayer' }], hostCpuCores: 8, hostMemoryMb: 16384 }));
    await expect(listEmulatorTypes()).resolves.toEqual({ items: [{ typeId: 'ldplayer' }], hostCpuCores: 8, hostMemoryMb: 16384 });
    expect(mockGet).toHaveBeenCalledWith('/api/emulators/types');

    mockGet.mockResolvedValue(ok(null));
    await expect(listEmulatorTypes()).resolves.toEqual({ items: [], hostCpuCores: 0, hostMemoryMb: 0 });
  });

  it('sends the settings change with the encoded key', async () => {
    mockPut.mockResolvedValue(ok({ name: 'Monday' }));
    await expect(changeEmulatorSettings('ldplayer:1', settings, true)).resolves.toEqual({ name: 'Monday' });
    expect(mockPut).toHaveBeenCalledWith('/api/emulators/ldplayer%3A1/settings', { settings, confirmRestart: true });
  });

  it('starts and stops an emulator', async () => {
    mockPost.mockResolvedValue(ok({}, 202));
    await startEmulator('ldplayer:1');
    await stopEmulator('ldplayer:1', false);
    await stopEmulator('ldplayer:1', true);
    expect(mockPost).toHaveBeenNthCalledWith(1, '/api/emulators/ldplayer%3A1/start', undefined);
    expect(mockPost).toHaveBeenNthCalledWith(2, '/api/emulators/ldplayer%3A1/stop', undefined);
    expect(mockPost).toHaveBeenNthCalledWith(3, '/api/emulators/ldplayer%3A1/stop?confirm=true', undefined);
  });

  it('creates, deletes and applies the recommended settings', async () => {
    mockPost.mockResolvedValue(ok({ id: 'j1' }, 202));
    await expect(createEmulator({ name: 'Farm-3', applyRecommended: true })).resolves.toEqual({ id: 'j1' });
    expect(mockPost).toHaveBeenCalledWith('/api/emulators', { name: 'Farm-3', applyRecommended: true });

    await expect(applyRecommended(['ldplayer:1'], false)).resolves.toEqual({ id: 'j1' });
    expect(mockPost).toHaveBeenCalledWith('/api/emulators/apply-recommended', { keys: ['ldplayer:1'], confirmRestart: false });

    mockDelete.mockResolvedValue(ok({ id: 'j2' }, 202));
    await deleteEmulator('ldplayer:1', false);
    await deleteEmulator('ldplayer:1', true);
    expect(mockDelete).toHaveBeenNthCalledWith(1, '/api/emulators/ldplayer%3A1?confirm=true');
    expect(mockDelete).toHaveBeenNthCalledWith(2, '/api/emulators/ldplayer%3A1?confirm=true&skipBackup=true');
  });

  it('reads and saves the recommended settings', async () => {
    mockGet.mockResolvedValue(ok({ typeId: 'ldplayer', settings, defaults: settings, isDefault: true }));
    await expect(getRecommended()).resolves.toEqual({ typeId: 'ldplayer', settings, defaults: settings, isDefault: true });
    expect(mockGet).toHaveBeenCalledWith('/api/emulators/recommended');

    mockGet.mockResolvedValue(ok({ settings }));
    await expect(getRecommended('ld player')).resolves.toEqual({ typeId: '', settings, defaults: settings, isDefault: false });
    expect(mockGet).toHaveBeenCalledWith('/api/emulators/recommended?typeId=ld%20player');

    mockPut.mockResolvedValue(ok({ typeId: 'ldplayer', settings }));
    await expect(saveRecommended('ldplayer', settings)).resolves.toMatchObject({ typeId: 'ldplayer' });
    expect(mockPut).toHaveBeenCalledWith('/api/emulators/recommended', { typeId: 'ldplayer', settings });
  });

  it('fails when the recommended settings have no settings', async () => {
    mockGet.mockResolvedValue(ok(null));
    await expect(getRecommended()).rejects.toThrow('The recommended settings are not known.');
    mockGet.mockResolvedValue(ok({ settings: null }));
    await expect(getRecommended()).rejects.toBeInstanceOf(EmulatorApiError);
  });

  it('lists, retries and dismisses the jobs', async () => {
    mockGet.mockResolvedValue(ok({ items: [{ id: 'j1' }] }));
    await expect(listEmulatorJobs()).resolves.toEqual([{ id: 'j1' }]);
    expect(mockGet).toHaveBeenCalledWith('/api/emulators/jobs');
    mockGet.mockResolvedValue(ok({}));
    await expect(listEmulatorJobs('b 1')).resolves.toEqual([]);
    expect(mockGet).toHaveBeenCalledWith('/api/emulators/jobs?batchId=b%201');

    mockPost.mockResolvedValue(ok({ id: 'j3' }, 202));
    await expect(retryEmulatorJob('j1')).resolves.toEqual({ id: 'j3' });
    expect(mockPost).toHaveBeenCalledWith('/api/emulators/jobs/j1/retry', undefined);
    mockPost.mockResolvedValue(ok(undefined, 204));
    await dismissEmulatorJob('j1');
    expect(mockPost).toHaveBeenCalledWith('/api/emulators/jobs/j1/dismiss', undefined);
  });

  it('turns a problem answer into an EmulatorApiError with fields, steps and queues', async () => {
    mockPut.mockResolvedValue(fail(409, {
      title: 'emulator_busy',
      detail: 'Queue A uses this emulator.',
      fixSteps: ['Stop the queue.', 7],
      fields: { memoryMb: 'Use an allowed value.' },
      queues: [{ id: 'q1', name: 'A', running: true }]
    }));
    const error = await changeEmulatorSettings('ldplayer:1', settings, false).catch((e: unknown) => e);
    expect(error).toBeInstanceOf(EmulatorApiError);
    expect(error).toMatchObject({
      name: 'EmulatorApiError', status: 409, code: 'emulator_busy', message: 'Queue A uses this emulator.',
      fixSteps: ['Stop the queue.'], fields: { memoryMb: 'Use an allowed value.' }, queues: [{ id: 'q1', name: 'A', running: true }]
    });
  });

  it('gives a general error for an answer with no body', async () => {
    const error = await toEmulatorError(fail(500));
    expect(error).toMatchObject({ status: 500, code: 'error', message: 'The request failed (500).', fixSteps: [], fields: {}, queues: [] });

    mockPost.mockResolvedValue(fail(404, { title: 'emulator_job_not_found', detail: '' }));
    await expect(dismissEmulatorJob('x')).rejects.toMatchObject({ code: 'emulator_job_not_found', message: 'The request failed (404).' });
  });

  it('knows the active job states', () => {
    expect(isJobActive({ state: 'waiting' })).toBe(true);
    expect(isJobActive({ state: 'running' })).toBe(true);
    expect(isJobActive({ state: 'done' })).toBe(false);
  });
});
