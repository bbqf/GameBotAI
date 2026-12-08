import { getJson, putJson } from '../../lib/api';
import {
  getExecutionLogDetail,
  getExecutionLogSettings,
  listExecutionLogs,
  listStandardLogs,
  setExecutionLogSettings
} from '../executionLogsApi';

jest.mock('../../lib/api', () => ({
  getJson: jest.fn(),
  putJson: jest.fn(),
}));

describe('executionLogsApi', () => {
  const getJsonMock = getJson as jest.MockedFunction<typeof getJson>;
  const putJsonMock = putJson as jest.MockedFunction<typeof putJson>;

  beforeEach(() => {
    jest.clearAllMocks();
  });

  it('maps list response and nextPageToken fallback from nextCursor', async () => {
    getJsonMock.mockResolvedValueOnce({
      items: [{ id: 'id-1', timestampUtc: '2026-03-02T11:57:00.000Z', executionType: 'command', finalStatus: 'success', objectRef: { objectType: 'command', objectId: 'cmd-1', displayNameSnapshot: 'Cmd 1' }, summary: 'ok' }],
      nextCursor: 'cursor-1'
    } as any);

    const result = await listExecutionLogs({ sortBy: 'timestamp', sortDirection: 'desc', pageSize: 10 });

    expect(getJsonMock).toHaveBeenCalledWith('/api/execution-logs?sortBy=timestamp&sortDirection=desc&pageSize=10');
    expect(result.items).toHaveLength(1);
    expect(result.nextPageToken).toBe('cursor-1');
  });

  it('returns wait-for-image detail attributes from detail payload', async () => {
    getJsonMock.mockResolvedValueOnce({
      executionId: 'exe-1',
      summary: 'Wait step logged',
      relatedObjects: [],
      snapshot: { isAvailable: false },
      stepOutcomes: [
        {
          stepName: 'waitForImage',
          stepType: 'waitForImage',
          status: 'completed_timeout',
          message: 'timeout_elapsed',
          detailAttributes: {
            timeoutMs: 1500,
            effectiveTimeoutMs: 1500,
            referenceImageId: 'mail_icon',
            confidence: 0.92,
            exitCondition: 'timeout_elapsed',
            imageLoadStatus: 'loaded',
            matchedImageId: 'mail_icon_b'
          }
        }
      ]
    } as any);

    const result = await getExecutionLogDetail('exe-1');

    expect(getJsonMock).toHaveBeenCalledWith('/api/execution-logs/exe-1');
    expect(result.stepOutcomes[0]?.detailAttributes?.timeoutMs).toBe(1500);
    expect(result.stepOutcomes[0]?.detailAttributes?.referenceImageId).toBe('mail_icon');
    expect(result.stepOutcomes[0]?.detailAttributes?.exitCondition).toBe('timeout_elapsed');
    expect(result.stepOutcomes[0]?.detailAttributes?.matchedImageId).toBe('mail_icon_b');
  });
  it('lists the standard log with the filter and cursor parameters', async () => {
    getJsonMock.mockResolvedValueOnce({
      items: [{ id: 's-1', startedAtUtc: '2026-12-08T10:00:00Z', result: 'success', goalReached: false, hasVerboseEntry: false }],
      nextCursor: '50'
    } as any);

    const result = await listStandardLogs({ filterObjectName: 'farm', filterStatus: 'failure', origin: 'step-through', pageSize: 50, cursor: '50' });

    expect(getJsonMock).toHaveBeenCalledWith('/api/execution-logs/standard?filterObjectName=farm&filterStatus=failure&pageSize=50&cursor=50&origin=step-through');
    expect(result.items).toHaveLength(1);
    expect(result.nextCursor).toBe('50');
  });

  it('lists the standard log with no query string when no parameter is set', async () => {
    getJsonMock.mockResolvedValueOnce({ items: [], nextCursor: null } as any);

    const result = await listStandardLogs();

    expect(getJsonMock).toHaveBeenCalledWith('/api/execution-logs/standard');
    expect(result.items).toEqual([]);
    expect(result.nextCursor).toBeNull();
  });

  it('reads and sets the verbose log setting', async () => {
    getJsonMock.mockResolvedValueOnce({ verboseEnabled: false, updatedAtUtc: null } as any);
    putJsonMock.mockResolvedValueOnce({ verboseEnabled: true, updatedAtUtc: '2026-12-08T10:00:00Z' } as any);

    const read = await getExecutionLogSettings();
    const written = await setExecutionLogSettings(true);

    expect(getJsonMock).toHaveBeenCalledWith('/api/execution-logs/settings');
    expect(putJsonMock).toHaveBeenCalledWith('/api/execution-logs/settings', { verboseEnabled: true });
    expect(read.verboseEnabled).toBe(false);
    expect(written.verboseEnabled).toBe(true);
  });
});
