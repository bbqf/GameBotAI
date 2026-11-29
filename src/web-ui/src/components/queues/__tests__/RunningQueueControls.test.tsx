import React from 'react';
import { render, screen } from '@testing-library/react';
import { RunningQueueControls } from '../RunningQueueControls';

jest.mock('../../../services/queues');

describe('RunningQueueControls device state (feature 199)', () => {
  beforeEach(() => {
    jest.resetAllMocks();
  });

  it('shows "Device: not live" for a running queue with a not-live device', async () => {
    render(
      <RunningQueueControls
        queueId="q1"
        hasTemplate={false}
        recoveryOn={true}
        health={{
          paused: false,
          operatorPause: 'none',
          deviceLiveness: { state: 'not_live', reason: 'capture_stalled', alertSent: false, recoveryState: 'idle', recoveryAttempts: 0 },
        }}
      />
    );

    expect(await screen.findByText(/Device: not live \(capture_stalled\)/)).toBeInTheDocument();
    expect(screen.getByText('Recovery: idle, attempts 0')).toBeInTheDocument();
  });

  it('shows no device line when the run has no report', async () => {
    render(<RunningQueueControls queueId="q1" hasTemplate={false} health={{ paused: false, operatorPause: 'none' }} />);

    expect(screen.queryByText(/^Device:/)).not.toBeInTheDocument();
  });
});
