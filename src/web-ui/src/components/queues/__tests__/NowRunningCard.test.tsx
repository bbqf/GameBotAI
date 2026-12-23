import React from 'react';
import { render, screen } from '@testing-library/react';
import { NowRunningCard } from '../NowRunningCard';
import type { QueueMonitorDto, QueueMonitorItemDto } from '../../../services/queues';

const item = (over: Partial<QueueMonitorItemDto> = {}): QueueMonitorItemDto => ({
  sequenceId: 's1', sequenceName: 'Help All', stale: false, scheduleKind: 'TimerTimeOfDay', reason: '',
  expectedAt: '2026-12-01T12:00:00Z', relativeLabel: 'waiting', repeats: false, order: 1, ...over
});

const snapshot = (over: Partial<QueueMonitorDto> = {}): QueueMonitorDto => ({
  queueId: 'q1', name: 'Daily', running: true, cycleExecution: false, runStartedAt: null,
  current: null, upcoming: [], nothingScheduled: false, lastOutcome: null, ...over
});

const now = () => screen.getByTestId('monitor-now');

describe('NowRunningCard "Now" row (feature 239, rule S-07)', () => {
  it.each(['Paused after failures', 'Waiting for the device'])('shows "%s" when no sequence runs', (activity) => {
    render(<NowRunningCard snapshot={snapshot()} activity={activity} />);

    expect(now()).toHaveTextContent(activity);
  });

  it('shows the sequence that runs before the activity', () => {
    render(<NowRunningCard snapshot={snapshot({ current: item({ scheduleKind: 'OncePerRun' }) })} activity="Waiting for the device" />);

    expect(now()).toHaveTextContent('Help All');
    expect(now()).not.toHaveTextContent('Waiting for the device');
  });

  it('says Idle when the queue only waits for a later time', () => {
    const { rerender } = render(<NowRunningCard snapshot={snapshot({ hasDueWork: false, upcoming: [item()] })} />);
    expect(now()).toHaveTextContent('Idle — waiting until');

    rerender(<NowRunningCard snapshot={snapshot({ hasDueWork: false, nothingScheduled: true })} />);
    expect(now()).toHaveTextContent('Idle — nothing scheduled');
  });

  it('says Running for an old service with no hasDueWork', () => {
    render(<NowRunningCard snapshot={snapshot({ nothingScheduled: true })} />);

    expect(now()).toHaveTextContent('Running — nothing scheduled');
  });
});

describe('NowRunningCard Device link (feature 239)', () => {
  it('is a link with a session, and plain text without it', () => {
    const { rerender } = render(<NowRunningCard snapshot={snapshot({ deviceSerial: 'emu-1', sessionId: 's1' })} onOpenMonitor={jest.fn()} />);
    expect(screen.getByRole('link', { name: 'emu-1, open the monitor of this emulator' })).toBeInTheDocument();

    rerender(<NowRunningCard snapshot={snapshot({ deviceSerial: 'emu-1', sessionId: null })} onOpenMonitor={jest.fn()} />);
    expect(screen.queryByRole('link')).not.toBeInTheDocument();
    expect(screen.getByTestId('monitor-device')).toHaveTextContent('emu-1');
  });
});
