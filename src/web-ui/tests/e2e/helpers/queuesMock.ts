import type { Page } from '@playwright/test';

/**
 * A mocked API for the Queues tests (features 202 and 210). It holds 5 queues and a list of the calls.
 * A test can change `state.queues` to change the answer of the next list call.
 * Feature 210: the detail of a queue has entries in 3 groups, a linked template, a game, a monitor snapshot, entry states,
 * and the pause, stop, update, and create calls.
 */
export const json = { 'content-type': 'application/json' };

export const LONG_NAME = 'Very long queue name '.repeat(10).trim().slice(0, 200);

export type MockQueue = {
  id: string;
  name: string;
  status: 'Stopped' | 'Running';
  operatorPause?: 'none' | 'pausing' | 'paused';
  deviceLiveness?: 'live' | 'not_live';
  /** Feature 239: the failure policy holds the queue. */
  failurePolicyPaused?: boolean;
  /** Feature 239: the queue only waits for a later time. */
  idle?: boolean;
};

export type QueuesMockState = {
  queues: MockQueue[];
  calls: string[];
  /** Milliseconds to wait before the answer of the list call. */
  listDelayMs: number;
  /** The bodies of the update and create calls, in order. */
  updates: unknown[];
  creates: unknown[];
};

export const defaultQueues = (): MockQueue[] => [
  { id: 'q1', name: 'PNS Daily', status: 'Stopped' },
  { id: 'q2', name: 'Running Queue', status: 'Running', operatorPause: 'none' },
  { id: 'q3', name: 'Paused Queue', status: 'Running', operatorPause: 'paused' },
  { id: 'q4', name: LONG_NAME, status: 'Stopped' },
  { id: 'q5', name: 'Offline Queue', status: 'Running', operatorPause: 'none', deviceLiveness: 'not_live' },
];

/** The entries of the detail: 3 groups (Once per run, Scheduled, After every step). One has parameter values, one is off, one is a timer. */
export const detailEntries = () => [
  { entryId: 'e1', sequenceId: 's1', sequenceName: 'Collect rewards', stale: false },
  { entryId: 'e2', sequenceId: 's2', sequenceName: 'Daily chest', stale: false },
  { entryId: 'e3', sequenceId: 's3', sequenceName: 'Help all', stale: false },
  { entryId: 'e4', sequenceId: 's4', sequenceName: 'Check inbox', stale: false },
];

/** The linked template: the schedule and the parameter values of the entries. */
export const templateEntries = () => [
  { entryId: 'e1', sequenceId: 's1', sequenceName: 'Collect rewards', stale: false, scheduleType: 'OncePerRun', timerTimeOfDay: null, timerRelativeOffset: null, enabled: true, parameterValues: [{ name: 'count', value: '5' }] },
  { entryId: 'e2', sequenceId: 's2', sequenceName: 'Daily chest', stale: false, scheduleType: 'OncePerRun', timerTimeOfDay: null, timerRelativeOffset: null, enabled: false },
  { entryId: 'e3', sequenceId: 's3', sequenceName: 'Help all', stale: false, scheduleType: 'Timer', timerTimeOfDay: '14:30:00', timerRelativeOffset: null, enabled: true },
  { entryId: 'e4', sequenceId: 's4', sequenceName: 'Check inbox', stale: false, scheduleType: 'EveryStep', timerTimeOfDay: null, timerRelativeOffset: null, enabled: true },
];

const toDto = (q: MockQueue) => ({
  id: q.id,
  name: q.name,
  emulatorSerial: 'emulator-5558',
  cycleExecution: false,
  pauseWhenIdle: true,
  idleThresholdSeconds: 30,
  notificationLevel: 'failure',
  status: q.status,
  entryCount: 4,
  linkedTemplateId: 't1',
  linkedGameId: 'g1',
  linkedGameName: 'Pocket Quest',
  smartScheduling: true,
  smartSchedulingWindowMinutes: 15,
  resumeOnServiceStart: false,
  ...(q.status === 'Running' ? { operatorPause: q.operatorPause ?? 'none' } : {}),
  ...(q.deviceLiveness ? { deviceLiveness: q.deviceLiveness } : {}),
  ...(q.status === 'Running' ? { failurePolicyPaused: q.failurePolicyPaused ?? false } : {}),
});

export const mockQueuesApi = async (page: Page, queues: MockQueue[] = defaultQueues()): Promise<QueuesMockState> => {
  const state: QueuesMockState = { queues, calls: [], listDelayMs: 0, updates: [], creates: [] };

  await page.route(/fonts\.(googleapis|gstatic)\.com/, (route) =>
    route.fulfill({ status: 200, headers: { 'content-type': 'text/css' }, body: '' }));
  await page.route('**/health', (route) =>
    route.fulfill({ status: 200, headers: json, body: JSON.stringify({ status: 'ok' }) }));
  await page.route('**/api/**', async (route) => {
    const request = route.request();
    const path = new URL(request.url()).pathname.toLowerCase();
    const method = request.method();
    state.calls.push(`${method} ${path}`);
    const ok = (body: unknown) => route.fulfill({ status: 200, headers: json, body: JSON.stringify(body) });
    const find = (id: string) => state.queues.find((q) => q.id === id);

    if (path === '/api/queues' && method === 'GET') {
      if (state.listDelayMs > 0) await new Promise((resolve) => setTimeout(resolve, state.listDelayMs));
      return ok(state.queues.map(toDto));
    }
    if (path === '/api/queues' && method === 'POST') {
      const body = request.postDataJSON();
      state.creates.push(body);
      const created: MockQueue = { id: `q${state.queues.length + 10}`, name: String(body.name), status: 'Stopped' };
      state.queues = [...state.queues, created];
      return ok(toDto(created));
    }
    const match = /^\/api\/queues\/([^/]+)(?:\/([\w-]+))?$/.exec(path);
    if (match) {
      const queue = find(match[1]);
      const action = match[2];
      if (!queue) return route.fulfill({ status: 404, headers: json, body: JSON.stringify({ message: 'Not found' }) });
      if (method === 'DELETE') {
        state.queues = state.queues.filter((q) => q.id !== queue.id);
        return route.fulfill({ status: 204 });
      }
      if (!action && method === 'GET') {
        const health = queue.status === 'Running'
          ? {
              paused: queue.operatorPause === 'paused' || Boolean(queue.failurePolicyPaused),
              pauseKind: queue.failurePolicyPaused ? 'failurePolicy' : null,
              operatorPause: queue.operatorPause ?? 'none',
              deviceLiveness: { state: queue.deviceLiveness ?? 'live' },
            }
          : null;
        return ok({ ...toDto(queue), linkedTemplateName: 'Daily', entries: detailEntries(), health });
      }
      if (!action && method === 'PUT') {
        const body = request.postDataJSON();
        state.updates.push(body);
        queue.name = String(body.name ?? queue.name);
        return ok(toDto(queue));
      }
      if (action === 'start') { queue.status = 'Running'; queue.operatorPause = 'none'; return ok(toDto(queue)); }
      if (action === 'stop') { queue.status = 'Stopped'; return ok(toDto(queue)); }
      if (action === 'pause') { queue.operatorPause = 'paused'; return ok({ operatorPause: 'paused' }); }
      if (action === 'resume') {
        if (queue.failurePolicyPaused) queue.failurePolicyPaused = false;
        else queue.operatorPause = 'none';
        return ok({ resumed: true });
      }
      if (action === 'template-diff') return ok({ queueId: queue.id, templateId: 't1', needsUpgrade: false, baseToken: 'tok', differences: [] });
      if (action === 'monitor') {
        const running = queue.status === 'Running';
        return ok({
          queueId: queue.id,
          name: queue.name,
          running,
          cycleExecution: false,
          runStartedAt: running ? '2026-01-01T12:00:00+00:00' : null,
          deviceSerial: running ? 'emulator-5558' : null,
          sessionId: running ? `session-${queue.id}` : null,
          hasDueWork: running && !queue.idle,
          current: running && !queue.idle
            ? { sequenceId: 's1', sequenceName: 'Collect rewards', stale: false, scheduleKind: 'OncePerRun', reason: 'Once per run', expectedAt: null, relativeLabel: 'now', repeats: false, order: 0 }
            : null,
          upcoming: running
            ? [{ sequenceId: 's3', sequenceName: 'Help all', stale: false, scheduleKind: 'TimerTimeOfDay', reason: 'At 14:30', expectedAt: '2026-01-01T14:30:00+00:00', relativeLabel: null, repeats: true, order: 1 }]
            : [],
          nothingScheduled: false,
          lastOutcome: null,
          entryStates: running ? { e1: 'running', e2: 'idle', e3: 'scheduled', e4: 'idle' } : {},
        });
      }
    }
    if (path === '/api/queue-templates/t1') {
      return ok({ id: 't1', name: 'Daily', entryCount: 4, createdAt: null, updatedAt: null, entries: templateEntries() });
    }
    const sequenceMatch = /^\/api\/sequences\/(s\d)$/.exec(path);
    if (sequenceMatch) return ok({ id: sequenceMatch[1], name: sequenceMatch[1], steps: [], parameters: sequenceMatch[1] === 's1' ? [{ name: 'count', type: 'number', default: '3', required: false }] : [] });
    if (path === '/api/games') return ok([{ id: 'g1', name: 'Pocket Quest' }, { id: 'g2', name: 'Other Game' }]);
    if (path === '/api/adb/devices') return ok([{ serial: 'emulator-5558', state: 'device' }]);
    if (path === '/api/sequences') {
      return ok([
        { id: 's1', name: 'Collect rewards', steps: [], parameters: [{ name: 'count', type: 'number', default: '3', required: false }] },
        { id: 's2', name: 'Daily chest', steps: [] },
        { id: 's3', name: 'Help all', steps: [] },
        { id: 's4', name: 'Check inbox', steps: [] },
      ]);
    }
    if (path === '/api/commands' || path === '/api/queue-templates') return ok([]);
    return ok({});
  });

  return state;
};
