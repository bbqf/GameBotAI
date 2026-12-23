import React from 'react';
import { render, screen } from '@testing-library/react';
import { QueueDetail, type QueueDetailProps } from '../QueueDetail';
import { getQueueHealth, getQueueMonitor } from '../../../services/queues';

jest.mock('../../../services/queues');
jest.mock('../TemplateChangesNotice', () => ({ TemplateChangesNotice: () => null }));

const healthMock = getQueueHealth as jest.MockedFunction<typeof getQueueHealth>;
const monitorMock = getQueueMonitor as jest.MockedFunction<typeof getQueueMonitor>;

const detail = {
  id: 'q1', name: 'Daily', emulatorSerial: 'emu-1', cycleExecution: false, pauseWhenIdle: false,
  idleThresholdSeconds: 30, status: 'Running', entryCount: 0, linkedTemplateId: null, linkedTemplateName: null,
  linkedGameId: null, linkedGameName: null, entries: []
} as unknown as QueueDetailProps['detail'];

const noop = () => undefined;

const renderDetail = () => render(
  <QueueDetail
    detail={detail}
    sequences={<div />}
    template={<div />}
    onBack={noop}
    onSettings={noop}
    onStart={noop}
    onStop={noop}
    onDuplicate={noop}
    onReloadFromTemplate={noop}
    onUnlinkGame={noop}
    onDelete={noop}
    onChanged={noop}
    onReturnToEditor={noop}
  />
);

describe('QueueDetail header status (feature 239)', () => {
  beforeEach(() => {
    jest.resetAllMocks();
    monitorMock.mockResolvedValue({
      queueId: 'q1', name: 'Daily', running: true, cycleExecution: false, runStartedAt: null,
      current: null, upcoming: [], nothingScheduled: true, lastOutcome: null, hasDueWork: false
    });
  });

  it('shows Idle for a queue that only waits', async () => {
    healthMock.mockResolvedValue({ paused: false, operatorPause: 'none' });

    renderDetail();

    expect(await screen.findByRole('status', { name: 'Status: Idle' })).toBeInTheDocument();
  });

  it('shows Paused and "Paused after failures" for a failure-policy pause', async () => {
    healthMock.mockResolvedValue({ paused: true, pauseKind: 'failurePolicy', operatorPause: 'none' });

    renderDetail();

    expect(await screen.findByRole('status', { name: 'Status: Paused' })).toBeInTheDocument();
    expect(await screen.findByTestId('monitor-now')).toHaveTextContent('Paused after failures');
    expect(screen.getByRole('button', { name: 'Resume' })).toBeInTheDocument();
  });
});
