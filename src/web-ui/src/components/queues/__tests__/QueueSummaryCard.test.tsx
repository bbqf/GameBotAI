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
