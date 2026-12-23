import React, { useState } from 'react';
import { act, fireEvent, render, screen } from '@testing-library/react';
import { App } from '../App';
import { mockViewport, ViewportMock } from '../testUtils/viewport';
import * as monitoringApi from '../services/monitoringApi';
import * as queuesApi from '../services/queues';
import { useLeaveGuard } from '../hooks/useLeaveGuard';

jest.mock('../services/monitoringApi');
jest.mock('../services/queues');
jest.mock('../services/sequences');
jest.mock('../components/monitoring/ScreenshotView', () => ({ ScreenshotView: () => <div /> }));

/** True while the fake Queues page has edits that did not save. */
let unsaved = false;

jest.mock('../pages/QueuesPage', () => ({
  QueuesPage: ({ openQueueId, onOpenMonitor }: { openQueueId?: string | null; onOpenMonitor: (s: string, q: string) => void }) => {
    const [asked, setAsked] = useState(false);
    useLeaveGuard(unsaved, () => setAsked(true));
    return (
      <div>
        <p>{openQueueId ? `Queue ${openQueueId}` : 'Queue list'}</p>
        {asked && <p>Asked first</p>}
        <button type="button" onClick={() => onOpenMonitor('s1', 'q1')}>Device</button>
      </div>
    );
  }
}));

const session = {
  id: 's1', name: 'Farm one', state: 'live', reason: null, startedAtUtc: '2026-12-01T10:00:00Z',
  ownerQueueId: null, ownerQueueName: null, ownerQueueDeviceLiveness: null, currentSequenceName: null,
  restartAvailable: true, restartUnavailableReason: null
} as unknown as monitoringApi.MonitoredSessionDto;

describe('Device link and back arrow (feature 239)', () => {
  const originalFetch = global.fetch;
  let mock: ViewportMock | undefined;

  beforeEach(() => {
    jest.resetAllMocks();
    unsaved = false;
    window.history.replaceState(null, '', '/?area=queues');
    (monitoringApi.listMonitoredSessions as jest.Mock).mockResolvedValue([session]);
    (queuesApi.listQueues as jest.Mock).mockResolvedValue([]);
    global.fetch = jest.fn().mockResolvedValue({ ok: true, status: 200 }) as unknown as typeof fetch;
  });

  afterEach(() => {
    mock?.restore();
    mock = undefined;
    global.fetch = originalFetch;
    window.history.replaceState(null, '', '/');
  });

  const followLink = async () => {
    render(<App />);
    fireEvent.click(await screen.findByRole('button', { name: 'Device' }));
  };

  it('opens the session in the Monitor tab, and the back arrow opens the queue', async () => {
    await followLink();

    expect(await screen.findByTestId('monitoring-detail')).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: 'Monitor' })).toHaveAttribute('aria-selected', 'true');
    expect(window.location.search).toContain('session=s1');
    expect(window.location.search).toContain('fromQueue=q1');

    fireEvent.click(screen.getByRole('button', { name: 'Back' }));
    expect(screen.getByText('Queue q1')).toBeInTheDocument();
    expect(window.location.search).not.toContain('fromQueue');
  });

  it('shows the list with no fromQueue after the Monitor tab', async () => {
    await followLink();
    await screen.findByTestId('monitoring-detail');

    fireEvent.click(screen.getByRole('tab', { name: 'Monitor' }));

    expect(await screen.findByRole('button', { name: 'Open Farm one' })).toBeInTheDocument();
    expect(window.location.search).not.toContain('fromQueue');
  });

  it('keeps the way back after a reload with fromQueue', async () => {
    window.history.replaceState(null, '', '/?area=monitoring&session=s1&fromQueue=q9');
    render(<App />);

    fireEvent.click(await screen.findByRole('button', { name: 'Back' }));

    expect(screen.getByText('Queue q9')).toBeInTheDocument();
  });

  it('asks the leave guard first', async () => {
    unsaved = true;
    await followLink();

    expect(screen.getByText('Asked first')).toBeInTheDocument();
    expect(screen.queryByTestId('monitoring-detail')).not.toBeInTheDocument();
  });

  it('shows "Session ended" and the list for a session that is not in the list', async () => {
    (monitoringApi.listMonitoredSessions as jest.Mock).mockResolvedValue([]);
    await followLink();

    expect(await screen.findByTestId('session-ended')).toBeInTheDocument();
  });

  it('is a step back in the history on a phone', async () => {
    mock = mockViewport(360, 640);
    const back = jest.spyOn(window.history, 'back');
    window.history.replaceState(null, '', '/?area=monitoring&session=s1&fromQueue=q1');
    window.history.pushState({ idx: 1 }, '', '/?area=monitoring&session=s1&fromQueue=q1');
    render(<App />);

    const arrow = await screen.findByRole('button', { name: 'Back' });
    await act(async () => { fireEvent.click(arrow); });

    expect(back).toHaveBeenCalled();
    back.mockRestore();
  });
});
