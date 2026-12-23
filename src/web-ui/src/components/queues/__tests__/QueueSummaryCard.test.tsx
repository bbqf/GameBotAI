import React from 'react';
import { render, screen } from '@testing-library/react';
import { QueueSummaryCard } from '../QueueSummaryCard';

const detail: any = {
  emulatorSerial: 'emulator-5554',
  linkedGameName: 'Pocket',
  cycleExecution: true,
  pauseWhenIdle: false,
  idleThresholdSeconds: 30,
  smartScheduling: false,
  resumeOnServiceStart: false,
  deviceRecovery: null,
};

describe('QueueSummaryCard', () => {
  it('shows the rows of a stopped queue', () => {
    render(<QueueSummaryCard detail={detail} running={false} />);
    expect(screen.getByRole('heading', { name: 'Queue' })).toBeInTheDocument();
    expect(screen.getByText('emulator-5554')).toBeInTheDocument();
    expect(screen.getByText('Pocket')).toBeInTheDocument();
    expect(screen.queryByText('Running since')).not.toBeInTheDocument();
  });

  it('shows the Not live mark for a running queue', () => {
    render(<QueueSummaryCard detail={{ ...detail, deviceLiveness: 'not_live' }} running />);
    expect(screen.getByText('Not live')).toBeInTheDocument();
    expect(screen.getByText('Running since')).toBeInTheDocument();
  });
});

describe('QueueSummaryCard Device link (feature 239)', () => {
  const running = { ...detail, id: 'q1', deviceLiveness: 'not_live' };

  it('is a link with a session, with the mark inside it', () => {
    render(<QueueSummaryCard detail={running} running sessionId="s1" onOpenMonitor={jest.fn()} />);

    const link = screen.getByRole('link', { name: 'Not live, open the monitor of this emulator' });
    expect(link).toContainElement(screen.getByTestId('not-live-chip'));
  });

  it('is plain text without a session', () => {
    render(<QueueSummaryCard detail={running} running onOpenMonitor={jest.fn()} />);

    expect(screen.queryByRole('link')).not.toBeInTheDocument();
  });
});
