import React from 'react';
import { fireEvent, render, screen, within } from '@testing-library/react';
import { SessionList } from '../SessionList';
import { makeSession } from '../../../testUtils/monitoring';
import type { QueueDto, QueueMonitorDto } from '../../../services/queues';

describe('SessionList desktop', () => {
  it('shows the columns Name, State, and Activity, with the queue name one time (feature 239)', () => {
    render(
      <SessionList
        mode="desktop"
        onSelect={() => {}}
        sessions={[
          makeSession('1', { name: 'Device A', ownerQueueId: 'q1', ownerQueueName: 'Farm gold', currentSequenceName: 'Daily' }),
          makeSession('2', { name: 'Idle one', ownerQueueId: 'q2', ownerQueueName: 'Idle one' }),
          makeSession('3', { name: 'Device C' })
        ]}
        overview={{
          queues: [{ id: 'q2', status: 'Running' } as unknown as QueueDto],
          monitors: { q2: { running: true, current: null, upcoming: [], nothingScheduled: true } as unknown as QueueMonitorDto }
        }}
      />
    );
    expect(screen.getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Name', 'State', 'Activity']);
    const first = screen.getByTestId('session-row-1');
    expect(within(first).getAllByText('Farm gold')).toHaveLength(1);
    expect(within(first).getByTestId('session-activity')).toHaveTextContent('Daily');
    const second = screen.getByTestId('session-row-2');
    expect(within(second).getAllByText('Idle one')).toHaveLength(1);
    expect(within(second).getByTestId('session-activity')).toHaveTextContent('Nothing scheduled');
    expect(within(screen.getByTestId('session-row-3')).getByTestId('session-activity')).toHaveTextContent('No queue');
  });

  it('shows the chip text and class for each state', () => {
    render(
      <SessionList
        mode="desktop"
        onSelect={() => {}}
        sessions={[
          makeSession('1', { state: 'live' }),
          makeSession('2', { state: 'no_answer' }),
          makeSession('3', { state: 'restarting' }),
          makeSession('4', { state: 'stopping' })
        ]}
      />
    );
    const chip = (id: string) => within(screen.getByTestId(`session-row-${id}`)).getByTestId('session-state');
    expect(chip('1')).toHaveTextContent('Live');
    expect(chip('1')).toHaveClass('ui-chip--done');
    expect(chip('2')).toHaveTextContent('No answer');
    expect(chip('2')).toHaveClass('ui-chip--failed');
    expect(chip('3')).toHaveTextContent('Restarting');
    expect(chip('3')).toHaveClass('ui-chip--paused');
    expect(chip('4')).toHaveTextContent('Stopping');
    expect(chip('4')).toHaveClass('ui-chip--stopped');
  });

  it('shows the mark "Queue check failed" for each state when the device check failed (feature 239)', () => {
    render(
      <SessionList
        mode="desktop"
        onSelect={() => {}}
        sessions={[
          makeSession('1', { state: 'live', ownerQueueDeviceLiveness: 'not_live' }),
          makeSession('2', { state: 'no_answer', ownerQueueDeviceLiveness: 'not_live' }),
          makeSession('3', { ownerQueueDeviceLiveness: 'live' }),
          makeSession('4')
        ]}
      />
    );
    for (const id of ['1', '2']) {
      const mark = within(screen.getByTestId(`session-row-${id}`)).getByTestId('queue-check-chip');
      expect(mark).toHaveTextContent('Queue check failed');
      expect(mark).toHaveClass('ui-chip--failed');
    }
    for (const id of ['3', '4']) {
      expect(within(screen.getByTestId(`session-row-${id}`)).queryByTestId('queue-check-chip')).toBeNull();
    }
  });

  it('calls onSelect for a row click and for the open button', () => {
    const onSelect = jest.fn();
    render(<SessionList mode="desktop" onSelect={onSelect} sessions={[makeSession('1', { name: 'Device A' })]} />);
    fireEvent.click(screen.getByTestId('session-row-1'));
    expect(onSelect).toHaveBeenLastCalledWith('1');
    fireEvent.click(screen.getByRole('button', { name: 'Open Device A' }));
    expect(onSelect).toHaveBeenCalledTimes(2);
    expect(onSelect).toHaveBeenLastCalledWith('1');
  });
});

describe('SessionList phone', () => {
  it('shows the name, the chip, the queue name one time, the activity, and the mark', () => {
    const onSelect = jest.fn();
    render(
      <SessionList
        mode="phone"
        onSelect={onSelect}
        sessions={[
          makeSession('1', { name: 'Device A', ownerQueueName: 'Farm gold', ownerQueueDeviceLiveness: 'not_live' }),
          makeSession('2', { name: 'Device B' })
        ]}
      />
    );
    const first = screen.getByTestId('session-row-1');
    expect(within(first).getByText('Device A')).toBeInTheDocument();
    expect(within(first).getByTestId('session-state')).toHaveTextContent('Live');
    expect(within(first).getAllByText('Farm gold')).toHaveLength(1);
    expect(within(first).getByText('Queue check failed')).toBeInTheDocument();
    const second = screen.getByTestId('session-row-2');
    expect(within(second).getByText(/No queue/)).toBeInTheDocument();
    expect(within(second).queryByText('Queue check failed')).toBeNull();
    fireEvent.click(within(first).getByRole('button', { name: 'Open Device A' }));
    expect(onSelect).toHaveBeenCalledWith('1');
  });
});

describe('SessionList states', () => {
  it.each(['desktop', 'phone'] as const)('shows the loading, empty, and error states (%s)', (mode) => {
    const onRetry = jest.fn();
    const view = render(<SessionList mode={mode} sessions={[]} state={{ kind: 'loading' }} onSelect={() => {}} />);
    expect(screen.getByText('Loading…')).toBeInTheDocument();
    view.rerender(<SessionList mode={mode} sessions={[]} state={{ kind: 'empty', text: 'No running sessions.' }} onSelect={() => {}} />);
    expect(screen.getByText('No running sessions.')).toBeInTheDocument();
    view.rerender(<SessionList mode={mode} sessions={[]} state={{ kind: 'error', text: 'Boom', onRetry }} onSelect={() => {}} />);
    expect(screen.getByRole('alert')).toHaveTextContent('Boom');
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(onRetry).toHaveBeenCalledTimes(1);
  });
});
