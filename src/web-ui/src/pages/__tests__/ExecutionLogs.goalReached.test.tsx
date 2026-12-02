import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { ExecutionLogsPage } from '../ExecutionLogs';
import { listExecutionLogs } from '../../services/executionLogsApi';
import { logStatusChip, sessionStatusChip } from '../settingsText';

jest.mock('../../services/executionLogsApi');

const listExecutionLogsMock = listExecutionLogs as jest.MockedFunction<typeof listExecutionLogs>;

const goalItem = {
  id: 'seq-exec-goal',
  timestampUtc: new Date('2026-12-02T10:00:00.000Z').toISOString(),
  executionType: 'sequence' as const,
  finalStatus: 'goalReached' as const,
  childCount: 0,
  objectRef: { objectType: 'sequence', objectId: 'seq-1', displayNameSnapshot: 'Goal Sequence' },
  summary: "Sequence 'Goal Sequence' reached its goal with 1 step executed."
};

describe('ExecutionLogs goal reached', () => {
  beforeEach(() => {
    jest.resetAllMocks();
    listExecutionLogsMock.mockResolvedValue({ items: [goalItem], nextPageToken: undefined });
  });

  it('shows the blue chip Goal reached for an entry with the final status goalReached', async () => {
    render(<ExecutionLogsPage />);
    const row = (await screen.findByText('Goal Sequence')).closest('tr') as HTMLElement;
    const chip = within(row).getByText('Goal reached').closest('.ui-chip') as HTMLElement;
    expect(chip).toHaveClass('ui-chip--goal');
  });

  it('has the option Goal reached in the status filter and sends goalReached', async () => {
    render(<ExecutionLogsPage />);
    await screen.findByText('Goal Sequence');
    fireEvent.change(screen.getByLabelText('Status'), { target: { value: 'goalReached' } });
    await waitFor(() =>
      expect(listExecutionLogsMock).toHaveBeenCalledWith(expect.objectContaining({ filterStatus: 'goalReached' })));
  });

  it('maps the step outcome and the run result to the same chip', () => {
    expect(logStatusChip('goal_reached')).toEqual({ state: 'goal', text: 'Goal reached' });
    expect(logStatusChip('goalReached')).toEqual({ state: 'goal', text: 'Goal reached' });
    expect(sessionStatusChip('GoalReached')).toEqual({ state: 'goal', text: 'Goal reached' });
  });
});
