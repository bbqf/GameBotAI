import React from 'react';
import { act, fireEvent, render, screen } from '@testing-library/react';
import { App } from '../App';
import { mockViewport, ViewportMock } from '../testUtils/viewport';
import * as monitoringApi from '../services/monitoringApi';
import * as queuesApi from '../services/queues';

jest.mock('../services/monitoringApi');
jest.mock('../services/queues');
jest.mock('../components/monitoring/ScreenshotView', () => ({ ScreenshotView: () => <div /> }));
jest.mock('../pages/EmulatorsPage', () => ({ EMULATORS_AREA_PATH: '/emulators', EmulatorsPage: () => <p>Emulators page</p> }));

const session = {
  id: 's1', name: 'Farm one', state: 'live', reason: null, startedAtUtc: '2026-12-01T10:00:00Z',
  ownerQueueId: null, ownerQueueName: null, ownerQueueDeviceLiveness: null, currentSequenceName: null,
  restartAvailable: true, restartUnavailableReason: null
} as unknown as monitoringApi.MonitoredSessionDto;

const goBack = async () => {
  await act(async () => {
    window.history.back();
    await new Promise((resolve) => setTimeout(resolve, 30));
  });
};

describe('Phone tabs open their main view (feature 239)', () => {
  const originalFetch = global.fetch;
  let mock: ViewportMock;

  beforeEach(() => {
    jest.resetAllMocks();
    window.history.replaceState(null, '', '/?area=monitoring');
    mock = mockViewport(360, 640);
    (monitoringApi.listMonitoredSessions as jest.Mock).mockResolvedValue([session]);
    (queuesApi.listQueues as jest.Mock).mockResolvedValue([]);
    global.fetch = jest.fn().mockResolvedValue({ ok: true, status: 200 }) as unknown as typeof fetch;
  });

  afterEach(() => {
    mock.restore();
    global.fetch = originalFetch;
    window.history.replaceState(null, '', '/');
  });

  const openDetail = async () => {
    render(<App />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open Farm one' }));
    await screen.findByTestId('monitoring-detail');
  };

  it('shows the detail again on back after the Queues tab', async () => {
    await openDetail();

    fireEvent.click(screen.getByRole('button', { name: 'Queues' }));
    await screen.findByTestId('phone-queues');
    await goBack();

    expect(await screen.findByTestId('monitoring-detail')).toBeInTheDocument();
    expect(window.location.search).toContain('session=s1');
  });

  it('shows the list on the Monitor tab, and back shows the detail', async () => {
    await openDetail();

    fireEvent.click(screen.getByRole('button', { name: 'Monitor' }));

    expect(await screen.findByRole('button', { name: 'Open Farm one' })).toBeInTheDocument();
    expect(window.location.search).not.toContain('session=');
    await goBack();
    expect(await screen.findByTestId('monitoring-detail')).toBeInTheDocument();
  });

  it('opens the Emulators page again on back (N-09)', async () => {
    window.history.replaceState(null, '', '/?area=emulators');
    render(<App />);
    expect(screen.getByText('Emulators page')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Monitor' }));
    await goBack();

    expect(await screen.findByText('Emulators page')).toBeInTheDocument();
  });
});
