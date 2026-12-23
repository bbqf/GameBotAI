import { loadQueueOverview } from '../queueOverview';
import * as queuesApi from '../queues';

jest.mock('../queues');

const api = queuesApi as jest.Mocked<typeof queuesApi>;
const queue = (id: string, status: 'Running' | 'Stopped') => ({ id, status }) as unknown as queuesApi.QueueDto;

describe('loadQueueOverview (feature 239)', () => {
  beforeEach(() => jest.resetAllMocks());

  it('reads the monitor of each started queue only, and a failed read gives no entry', async () => {
    api.listQueues.mockResolvedValue([queue('a', 'Running'), queue('b', 'Running'), queue('c', 'Stopped')]);
    api.getQueueMonitor.mockImplementation(async (id) => {
      if (id === 'b') throw new Error('no');
      return { queueId: id } as queuesApi.QueueMonitorDto;
    });

    const overview = await loadQueueOverview();

    expect(overview.queues).toHaveLength(3);
    expect(Object.keys(overview.monitors)).toEqual(['a']);
    expect(api.getQueueMonitor).toHaveBeenCalledTimes(2);
  });

  it('fails when the list of queues is not a list', async () => {
    api.listQueues.mockResolvedValue(undefined as unknown as queuesApi.QueueDto[]);

    await expect(loadQueueOverview()).rejects.toThrow('did not load');
  });
});
