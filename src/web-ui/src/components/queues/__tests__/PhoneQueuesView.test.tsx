import React, { useState } from 'react';
import { readFileSync } from 'fs';
import { join } from 'path';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { PhoneQueuesView, PhoneQueuesViewProps } from '../PhoneQueuesView';
import { ApiError } from '../../../lib/api';
import * as queuesApi from '../../../services/queues';
import * as templatesApi from '../../../services/queueTemplates';

jest.mock('../../../services/queues');
jest.mock('../../../services/queueTemplates');

const queuesMock = queuesApi as jest.Mocked<typeof queuesApi>;
const templatesMock = templatesApi as jest.Mocked<typeof templatesApi>;

/** Holds the open queue id like App.tsx does, so the view gets it as a prop. */
const View: React.FC<PhoneQueuesViewProps & { initialQueueId?: string | null }> = ({ initialQueueId = null, ...props }) => {
  const [queueId, setQueueId] = useState<string | null>(initialQueueId);
  return <PhoneQueuesView {...props} queueId={queueId} onOpenQueue={setQueueId} />;
};

const monitorDto = (over: Partial<queuesApi.QueueMonitorDto> = {}): queuesApi.QueueMonitorDto => ({
  queueId: 'q1', name: 'Daily', running: false, cycleExecution: false, runStartedAt: null,
  current: null, upcoming: [], nothingScheduled: false, lastOutcome: null, ...over
});

const LONG_NAME = 'Very long queue name '.repeat(10).trim();

const queue = (over: Partial<queuesApi.QueueDto> = {}): queuesApi.QueueDto => ({
  id: 'q1', name: 'Daily', emulatorSerial: 'emulator-5558', cycleExecution: false, pauseWhenIdle: false,
  idleThresholdSeconds: 30, status: 'Stopped', entryCount: 2, linkedTemplateId: 't1', linkedGameId: null, linkedGameName: null,
  ...over
});

const detail = (over: Partial<queuesApi.QueueDetailDto> = {}): queuesApi.QueueDetailDto => ({
  ...queue(),
  linkedTemplateName: 'Daily tpl',
  entries: [
    { entryId: 'e1', sequenceId: 's1', sequenceName: 'Help All', stale: false },
    { entryId: 'e2', sequenceId: 's2', sequenceName: 'Gift', stale: false }
  ],
  ...over
});

const template = (): templatesApi.QueueTemplateDetail => ({
  id: 't1', name: 'Daily tpl', entryCount: 2, createdAt: null, updatedAt: null,
  entries: [
    { sequenceId: 's1', sequenceName: 'Help All', stale: false, scheduleType: 'OncePerRun', timerTimeOfDay: null, timerRelativeOffset: null, enabled: true },
    { sequenceId: 's2', sequenceName: 'Gift', stale: false, scheduleType: 'Timer', timerTimeOfDay: '04:00:00', timerRelativeOffset: null, enabled: false }
  ]
});

beforeEach(() => {
  jest.resetAllMocks();
  queuesMock.listQueues.mockResolvedValue([queue(), queue({ id: 'q2', name: LONG_NAME, status: 'Running' })]);
  queuesMock.getQueue.mockResolvedValue(detail());
  queuesMock.getQueueMonitor.mockResolvedValue(monitorDto());
  templatesMock.getQueueTemplate.mockResolvedValue(template());
});

describe('PhoneQueuesView list', () => {
  it('shows name, status chip, and one Start or Stop button for each queue', async () => {
    render(<View />);
    const card = await screen.findByTestId('queue-card-q1');
    expect(within(card).getByText('Daily')).toBeInTheDocument();
    expect(within(card).getByText('Stopped', { selector: '[data-testid="queue-status"] span' })).toBeInTheDocument();
    expect(within(card).getByRole('button', { name: 'Start Daily' })).toBeInTheDocument();
    const running = screen.getByTestId('queue-card-q2');
    expect(within(running).getByRole('button', { name: `Stop ${LONG_NAME}` })).toBeInTheDocument();
  });

  it('ends a long name with an ellipsis and keeps the full name in the detail', async () => {
    queuesMock.getQueue.mockResolvedValue(detail({ id: 'q2', name: LONG_NAME }));
    const onTitle = jest.fn();
    render(<View onTitleChange={onTitle} />);
    const title = (await screen.findAllByText(LONG_NAME))[0];
    expect(title).toHaveClass('ui-list__phone-title');
    expect(title).toHaveAttribute('title', LONG_NAME);
    fireEvent.click(screen.getByRole('button', { name: `Open ${LONG_NAME}` }));
    expect(await screen.findByTestId('phone-queue-detail')).toBeInTheDocument();
    await waitFor(() => expect(onTitle).toHaveBeenLastCalledWith(LONG_NAME));
  });

  it('starts a queue', async () => {
    queuesMock.startQueue.mockResolvedValue(queue({ status: 'Running' }));
    render(<View />);
    fireEvent.click(await screen.findByRole('button', { name: 'Start Daily' }));
    await waitFor(() => expect(queuesMock.startQueue).toHaveBeenCalledWith('q1'));
    await waitFor(() => expect(within(screen.getByTestId('queue-card-q1')).getByRole('button', { name: 'Stop Daily' })).toBeInTheDocument());
  });

  it('stops a queue', async () => {
    queuesMock.stopQueue.mockResolvedValue(queue({ id: 'q2', name: LONG_NAME, status: 'Stopped' }));
    render(<View />);
    const card = await screen.findByTestId('queue-card-q2');
    fireEvent.click(within(card).getByRole('button', { name: `Stop ${LONG_NAME}` }));
    await waitFor(() => expect(queuesMock.stopQueue).toHaveBeenCalledWith('q2'));
  });

  it('disables Start and Stop when the connection is lost', async () => {
    render(<View connectionState="lost" />);
    const card = await screen.findByTestId('queue-card-q1');
    expect(within(card).getByRole('button', { name: 'Start Daily' })).toBeDisabled();
    expect(within(screen.getByTestId('queue-card-q2')).getByRole('button', { name: `Stop ${LONG_NAME}` })).toBeDisabled();
  });

  it('shows no create, edit, duplicate, delete, schedule, or reorder control', async () => {
    render(<View />);
    await screen.findByTestId('queue-card-q1');
    expect(screen.queryByRole('button', { name: /create|new queue|edit|duplicate|delete|schedule|reorder|move/i })).toBeNull();
  });

  it('reloads the list when the reload signal changes', async () => {
    const { rerender } = render(<View reloadSignal={0} />);
    await screen.findByTestId('queue-card-q1');
    const calls = queuesMock.listQueues.mock.calls.length;
    rerender(<View reloadSignal={1} />);
    await waitFor(() => expect(queuesMock.listQueues.mock.calls.length).toBe(calls + 1));
  });
});

describe('PhoneQueuesView detail', () => {
  const openFirst = async () => {
    render(<View />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open Daily' }));
    await screen.findByTestId('phone-queue-detail');
  };

  it('opens the detail with entry switches and the hints', async () => {
    await openFirst();
    expect(await screen.findByRole('switch', { name: 'Help All' })).toBeChecked();
    expect(screen.getByRole('switch', { name: 'Gift' })).not.toBeChecked();
    expect(screen.getByText('Changes apply when the queue starts again.')).toBeInTheDocument();
    expect(screen.getByText('Use a larger screen to edit schedules.')).toBeInTheDocument();
  });

  it('saves the linked template when a switch changes', async () => {
    const saved = template();
    saved.entries[0].enabled = false;
    templatesMock.saveQueueTemplate.mockResolvedValue(saved);
    await openFirst();
    fireEvent.click(await screen.findByRole('switch', { name: 'Help All' }));
    await waitFor(() => expect(templatesMock.saveQueueTemplate).toHaveBeenCalledTimes(1));
    const request = templatesMock.saveQueueTemplate.mock.calls[0][0];
    expect(request.name).toBe('Daily tpl');
    expect(request.overwrite).toBe(true);
    expect(request.entries.map((e) => e.enabled)).toEqual([false, false]);
    expect(request.entries[1]).toMatchObject({ scheduleType: 'Timer', timerTimeOfDay: '04:00:00' });
    await waitFor(() => expect(screen.getByRole('switch', { name: 'Help All' })).not.toBeChecked());
  });

  it('shows read-only switches when no template is linked', async () => {
    queuesMock.getQueue.mockResolvedValue(detail({ linkedTemplateId: null, linkedTemplateName: null }));
    await openFirst();
    const sw = await screen.findByRole('switch', { name: 'Help All' });
    expect(sw).toBeDisabled();
    expect(screen.getByText(/No template is linked/)).toBeInTheDocument();
    expect(screen.queryByText('Changes apply when the queue starts again.')).toBeNull();
  });

  it('disables the switches and Start when the connection is lost', async () => {
    const view = render(<View connectionState="lost" />);
    fireEvent.click(await view.findByRole('button', { name: 'Open Daily' }));
    expect(await view.findByRole('switch', { name: 'Help All' })).toBeDisabled();
    expect(view.getAllByRole('button', { name: 'Start' })[0]).toBeDisabled();
  });

  it('reports the queue name as the app bar title, and null for the list (feature 210)', async () => {
    const onTitleChange = jest.fn();
    render(<View onTitleChange={onTitleChange} />);
    await screen.findByTestId('queue-card-q1');
    expect(onTitleChange).toHaveBeenLastCalledWith(null);
    fireEvent.click(await screen.findByRole('button', { name: 'Open Daily' }));
    await screen.findByTestId('phone-queue-detail');
    await waitFor(() => expect(onTitleChange).toHaveBeenLastCalledWith('Daily'));
  });

  it('has no on-screen back button and no arrow glyph (the app bar has the back arrow)', async () => {
    await openFirst();
    await screen.findByRole('switch', { name: 'Help All' });
    expect(screen.queryByRole('button', { name: /Back/ })).toBeNull();
    expect(screen.getByTestId('phone-queue-detail')).not.toHaveTextContent('›');
  });
});

describe('PhoneQueuesView activity', () => {
  const at = (h: number, m: number) => new Date(2026, 9, 13, h, m, 0).toISOString();
  const openFirst = async () => {
    render(<View />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open Daily' }));
    await screen.findByTestId('phone-queue-detail');
  };
  const runningMonitor = () => monitorDto({
    running: true,
    current: {
      sequenceId: 's1', sequenceName: 'Help All', stale: false, scheduleKind: 'OncePerRun', reason: '',
      expectedAt: null, relativeLabel: 'now', repeats: false, order: 0
    },
    upcoming: [{
      sequenceId: 's2', sequenceName: 'Gift', stale: false, scheduleKind: 'TimerTimeOfDay', reason: '',
      expectedAt: at(23, 30), relativeLabel: null, repeats: true, order: 1
    }],
    lastOutcome: { status: 'Succeeded', summary: 'All steps done' }
  });

  it('shows the state, the Now text, the last outcome, and the schedule rows in order', async () => {
    queuesMock.getQueue.mockResolvedValue(detail({ status: 'Running' }));
    queuesMock.getQueueMonitor.mockResolvedValue(runningMonitor());
    const tpl = template();
    tpl.entries[1].enabled = true;
    templatesMock.getQueueTemplate.mockResolvedValue(tpl);
    render(<View initialQueueId="q1" />);
    await waitFor(() => expect(screen.getByTestId('queue-now')).toHaveTextContent('Running: Help All'));
    expect(screen.getByTestId('queue-status')).toHaveTextContent('Running');
    expect(screen.getByTestId('queue-last-outcome')).toHaveTextContent('Succeeded - All steps done');
    const list = screen.getByRole('list', { name: 'Queue schedule' });
    // The rows are in the order of the groups (feature 210): Once per run, then Scheduled.
    const names = Array.from(list.querySelectorAll('.phone-card__title')).map((el) => el.textContent);
    expect(names).toEqual(['Help All', 'Gift']);
    expect(within(list).getAllByRole('switch')).toHaveLength(2);
    expect(within(list).getByText('Scheduled')).toBeInTheDocument();
    expect(within(list).getByText(/23:30/)).toBeInTheDocument();
  });

  it('shows "postponed from" on the row of a postponed firing (feature 189)', async () => {
    queuesMock.getQueue.mockResolvedValue(detail({ status: 'Running' }));
    const m = runningMonitor();
    m.upcoming = [{
      sequenceId: 's2', sequenceName: 'Gift', stale: false, scheduleKind: 'SelfReschedule', reason: '',
      expectedAt: at(23, 30), requestedAt: at(23, 20), relativeLabel: null, repeats: false, order: 1
    }];
    queuesMock.getQueueMonitor.mockResolvedValue(m);
    const tpl = template();
    tpl.entries[1].enabled = true;
    templatesMock.getQueueTemplate.mockResolvedValue(tpl);
    render(<View initialQueueId="q1" />);
    const list = await screen.findByRole('list', { name: 'Queue schedule' });
    await waitFor(() => expect(within(list).getByText(/postponed from 23:20/)).toBeInTheDocument());
  });

  it('marks disabled rows and shows no false running data for a stopped queue', async () => {
    render(<View initialQueueId="q1" />);
    await waitFor(() => expect(screen.getByTestId('queue-now')).toHaveTextContent('Stopped'));
    const list = screen.getByRole('list', { name: 'Queue schedule' });
    expect(within(list).getByText('disabled')).toBeInTheDocument();
    expect(within(list).queryByText(/in \d+ min/)).toBeNull();
  });

  it('shows a one-line summary on the card', async () => {
    queuesMock.getQueueMonitor.mockResolvedValue(runningMonitor());
    render(<View />);
    const running = await screen.findByTestId('queue-card-q2');
    await waitFor(() => expect(running).toHaveTextContent('Running: Help All'));
    expect(screen.getByTestId('queue-card-q1')).toHaveTextContent('Stopped');
  });

  it('shows an empty-state text when the queue has no entries', async () => {
    queuesMock.getQueue.mockResolvedValue(detail({ entries: [], linkedTemplateId: null }));
    render(<View initialQueueId="q1" />);
    expect(await screen.findByText('This queue has no entries.')).toBeInTheDocument();
  });

  it('gives a long entry name a title attribute', async () => {
    const tpl = template();
    tpl.entries[0].sequenceName = LONG_NAME;
    templatesMock.getQueueTemplate.mockResolvedValue(tpl);
    render(<View initialQueueId="q1" />);
    const title = (await screen.findAllByText(LONG_NAME)).find((el) => el.classList.contains('phone-card__title'));
    expect(title).toHaveAttribute('title', LONG_NAME);
  });

  it('shows no control for schedule creation, reorder, or edit', async () => {
    await openFirst();
    await screen.findByRole('switch', { name: 'Help All' });
    expect(screen.queryByRole('button', { name: /add|edit|delete|reorder|move|timer|schedule/i })).toBeNull();
    const names = screen.getAllByRole('button').map((b) => (b.textContent ?? '').trim());
    expect(names.filter((name) => name !== '')).toEqual(['Start']);
  });

  it('shows an old-data mark when a refresh fails and clears it on the next good refresh', async () => {
    jest.useFakeTimers();
    try {
      render(<View initialQueueId="q1" />);
      await act(async () => { await Promise.resolve(); });
      expect(await screen.findByTestId('queue-status')).toBeInTheDocument();
      expect(screen.queryByTestId('stale-mark')).toBeNull();
      queuesMock.getQueueMonitor.mockRejectedValue(new Error('down'));
      await act(async () => { jest.advanceTimersByTime(5000); });
      expect(screen.getByTestId('stale-mark')).toBeInTheDocument();
      expect(screen.getByTestId('queue-status')).toBeInTheDocument();
      queuesMock.getQueueMonitor.mockResolvedValue(monitorDto());
      await act(async () => { jest.advanceTimersByTime(5000); });
      expect(screen.queryByTestId('stale-mark')).toBeNull();
    } finally {
      jest.useRealTimers();
    }
  });

  it('keeps the card data and marks it old when the list refresh fails', async () => {
    jest.useFakeTimers();
    try {
      render(<View />);
      await act(async () => { await Promise.resolve(); });
      expect(await screen.findByTestId('queue-card-q1')).toBeInTheDocument();
      queuesMock.listQueues.mockRejectedValue(new Error('down'));
      await act(async () => { jest.advanceTimersByTime(5000); });
      expect(screen.getByTestId('queue-card-q1')).toBeInTheDocument();
      expect(screen.getByTestId('stale-mark')).toBeInTheDocument();
      queuesMock.listQueues.mockResolvedValue([queue()]);
      await act(async () => { jest.advanceTimersByTime(5000); });
      expect(screen.queryByTestId('stale-mark')).toBeNull();
    } finally {
      jest.useRealTimers();
    }
  });

  it('disables Start, Stop, and the switches while the connection is lost', async () => {
    render(<View connectionState="lost" initialQueueId="q1" />);
    expect(await screen.findByRole('switch', { name: 'Help All' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Start' })).toBeDisabled();
  });
});

describe('PhoneQueuesView pause states on the card (feature 173, US6)', () => {
  it('shows Paused and Pausing from the pause state of the list, as the big screen does', async () => {
    queuesMock.listQueues.mockResolvedValue([
      queue({ id: 'q1', name: 'Daily', status: 'Running', operatorPause: 'paused' }),
      queue({ id: 'q2', name: 'Arena', status: 'Running', operatorPause: 'pausing' }),
      queue({ id: 'q3', name: 'Quiet', status: 'Stopped' }),
    ]);
    queuesMock.getQueueMonitor.mockResolvedValue(monitorDto({ running: true }));

    render(<View />);

    await waitFor(() => expect(screen.getByTestId('queue-card-q1')).toHaveTextContent('Paused'));
    expect(screen.getByTestId('queue-card-q2')).toHaveTextContent('Pausing');
    expect(screen.getByTestId('queue-card-q3')).toHaveTextContent('Stopped');
  });

  it('shows the status only when the monitor call fails', async () => {
    queuesMock.listQueues.mockResolvedValue([queue({ status: 'Running', operatorPause: 'none' })]);
    queuesMock.getQueueMonitor.mockRejectedValue(new Error('down'));

    render(<View />);

    const card = await screen.findByTestId('queue-card-q1');
    await waitFor(() => expect(card.querySelector('.ui-list__phone-meta')?.textContent).toBe('Running'));
  });
});

describe('PhoneQueuesView template changes (feature 173, US6 and US7)', () => {
  const health = (operatorPause: 'none' | 'pausing' | 'paused'): queuesApi.QueueHealthDto => ({
    paused: operatorPause === 'paused', pausedAt: null, pauseKind: operatorPause === 'paused' ? 'operator' : null,
    pauseReason: null, operatorPause,
  });
  const difference: queuesApi.TemplateDifferenceDto = {
    key: 'disabled:te1', type: 'disabled', entryId: 'te1', sequenceName: 'Help All', summary: "Disable the entry 'Help All'.",
    selectedByDefault: true, affectsSchedule: false,
  };
  const diff = (count: number): queuesApi.QueueTemplateDiffDto => ({
    queueId: 'q1', templateId: 't1', needsUpgrade: false, baseToken: 'tok', differences: count > 0 ? [difference] : [],
  });
  const runningDetail = (over: Partial<queuesApi.QueueDetailDto> = {}) =>
    detail({ status: 'Running', operatorPause: 'none', health: health('none'), ...over });

  beforeEach(() => {
    queuesMock.getQueue.mockResolvedValue(runningDetail());
    queuesMock.getQueueMonitor.mockResolvedValue(monitorDto({ running: true }));
    queuesMock.getTemplateDiff.mockResolvedValue(diff(1));
  });

  it('shows the pause controls and the notice with a Review button when changes wait', async () => {
    render(<View initialQueueId="q1" />);

    expect(await screen.findByTestId('queue-pause-controls')).toBeInTheDocument();
    expect(await screen.findByText('1 change waits in the template.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Review changes' })).toBeInTheDocument();
  });

  it('shows the same automatic apply text as the big screen (feature 217, SC-005)', async () => {
    queuesMock.getTemplateDiff.mockResolvedValue({
      ...diff(1),
      autoApply: { pending: true, requestedAt: '2026-12-02T10:00:00+01:00', sequenceRunning: true, lastResult: null },
    });

    render(<View initialQueueId="q1" />);

    expect(await screen.findByText('Changes apply after the current sequence.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Review changes' })).not.toBeInTheDocument();
  });

  it('shows no notice and no Review button when the queue matches its template', async () => {
    queuesMock.getTemplateDiff.mockResolvedValue(diff(0));

    render(<View initialQueueId="q1" />);
    await screen.findByTestId('queue-pause-controls');
    await waitFor(() => expect(queuesMock.getTemplateDiff).toHaveBeenCalled());

    expect(screen.queryByTestId('template-changes-notice')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Review changes' })).not.toBeInTheDocument();
  });

  it('shows no notice and reads no differences for a stopped queue', async () => {
    queuesMock.getQueue.mockResolvedValue(detail({ status: 'Stopped' }));

    render(<View initialQueueId="q1" />);
    await screen.findByRole('switch', { name: 'Help All' });

    expect(queuesMock.getTemplateDiff).not.toHaveBeenCalled();
    expect(screen.queryByTestId('template-changes-notice')).not.toBeInTheDocument();
  });

  it('shows no notice and reads no differences for a running queue with no template', async () => {
    queuesMock.getQueue.mockResolvedValue(runningDetail({ linkedTemplateId: null, linkedTemplateName: null }));

    render(<View initialQueueId="q1" />);
    await screen.findByRole('switch', { name: 'Help All' });

    expect(queuesMock.getTemplateDiff).not.toHaveBeenCalled();
    expect(screen.queryByTestId('template-changes-notice')).not.toBeInTheDocument();
  });

  it('opens the review with the same one-sentence explanation as the big screen', async () => {
    queuesMock.getQueue.mockResolvedValue(runningDetail({ health: health('paused') }));

    render(<View initialQueueId="q1" />);
    fireEvent.click(await screen.findByRole('button', { name: 'Review changes' }));

    expect(await screen.findByTestId('review-explanation')).toHaveTextContent(
      'Changes apply automatically; use this review when they cannot, then pause the queue and apply the changes that you select.'
    );
  });

  it('replaces the note about the next start with the notice for a running queue', async () => {
    render(<View initialQueueId="q1" />);
    await screen.findByText('1 change waits in the template.');

    expect(screen.queryByText('Changes apply when the queue starts again.')).not.toBeInTheDocument();
  });

  it('keeps the note about the next start for a stopped queue', async () => {
    queuesMock.getQueue.mockResolvedValue(detail({ status: 'Stopped' }));

    render(<View initialQueueId="q1" />);

    expect(await screen.findByText('Changes apply when the queue starts again.')).toBeInTheDocument();
  });

  describe('a switch on a running queue (US7)', () => {
    it('changes the template only: no pause, no apply, no resume, no queue entry call', async () => {
      queuesMock.getTemplateDiff.mockResolvedValue(diff(0));
      const saved = template();
      saved.entries[0].enabled = false;
      templatesMock.saveQueueTemplate.mockResolvedValue(saved);

      render(<View initialQueueId="q1" />);
      fireEvent.click(await screen.findByRole('switch', { name: 'Help All' }));

      await waitFor(() => expect(templatesMock.saveQueueTemplate).toHaveBeenCalledTimes(1));
      expect(queuesMock.pauseQueue).not.toHaveBeenCalled();
      expect(queuesMock.resumeQueue).not.toHaveBeenCalled();
      expect(queuesMock.applyTemplate).not.toHaveBeenCalled();
      expect(queuesMock.replaceQueueEntries).not.toHaveBeenCalled();
      expect(queuesMock.addQueueEntry).not.toHaveBeenCalled();
      expect(queuesMock.removeQueueEntry).not.toHaveBeenCalled();
    });

    it('shows the notice after the switch, without waiting for the next refresh', async () => {
      let waiting = 0;
      queuesMock.getTemplateDiff.mockImplementation(async () => diff(waiting));
      const saved = template();
      saved.entries[0].enabled = false;
      templatesMock.saveQueueTemplate.mockImplementation(async () => { waiting = 1; return saved; });

      render(<View initialQueueId="q1" />);
      await waitFor(() => expect(queuesMock.getTemplateDiff).toHaveBeenCalled());
      expect(screen.queryByTestId('template-changes-notice')).not.toBeInTheDocument();

      fireEvent.click(await screen.findByRole('switch', { name: 'Help All' }));

      expect(await screen.findByText('1 change waits in the template.')).toBeInTheDocument();
    });

    it('shows an entry that is turned off as disabled, and an entry that is turned on with its time', async () => {
      queuesMock.getQueue.mockResolvedValue(detail({ status: 'Stopped' }));

      render(<View initialQueueId="q1" />);

      const gift = (await screen.findByRole('switch', { name: 'Gift' })).closest('li') as HTMLElement;
      expect(within(gift).getByText('disabled')).toBeInTheDocument();
      expect(screen.getByRole('switch', { name: 'Help All' }).closest('li')).not.toHaveTextContent('disabled');
    });

    it('shows read-only switches and a message for a running queue with no template', async () => {
      queuesMock.getQueue.mockResolvedValue(runningDetail({ linkedTemplateId: null, linkedTemplateName: null }));

      render(<View initialQueueId="q1" />);

      expect(await screen.findByRole('switch', { name: 'Help All' })).toBeDisabled();
      expect(screen.getByText(/No template is linked/)).toBeInTheDocument();
    });
  });

  describe('big screen and phone agree on entries (FR-026)', () => {
    it('shows an entry that the template turns off as an off switch', async () => {
      const tpl = template();
      tpl.entries[0].enabled = false;
      templatesMock.getQueueTemplate.mockResolvedValue(tpl);

      render(<View initialQueueId="q1" />);

      expect(await screen.findByRole('switch', { name: 'Help All' })).not.toBeChecked();
    });

    it('follows a change of the template at the next refresh', async () => {
      jest.useFakeTimers();
      try {
        render(<View initialQueueId="q1" />);
        await act(async () => { await Promise.resolve(); });
        expect(await screen.findByRole('switch', { name: 'Help All' })).toBeChecked();

        const tpl = template();
        tpl.entries[0].enabled = false;
        templatesMock.getQueueTemplate.mockResolvedValue(tpl);
        await act(async () => { jest.advanceTimersByTime(5000); });

        expect(screen.getByRole('switch', { name: 'Help All' })).not.toBeChecked();
      } finally {
        jest.useRealTimers();
      }
    });
  });
});

describe('TemplateChangesNotice styles on the phone', () => {
  const css = readFileSync(join(__dirname, '..', 'TemplateChangesNotice.css'), 'utf8');

  it('gives the Review button a hit area of at least 44 px and a font of at least 16 px', () => {
    expect(css).toMatch(/min-height:\s*44px/);
    expect(css).toMatch(/min-width:\s*44px/);
    expect(css).toMatch(/font-size:\s*16px/);
  });
});
describe('PhoneQueuesView polling (SC-002)', () => {
  const setVisibility = (state: 'visible' | 'hidden') => {
    Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => state });
    document.dispatchEvent(new Event('visibilitychange'));
  };

  afterEach(() => {
    jest.useRealTimers();
    setVisibility('visible');
  });

  it('shows new data within 5 s and sends no request while hidden', async () => {
    jest.useFakeTimers();
    render(<View initialQueueId="q1" />);
    await act(async () => { await Promise.resolve(); });
    await waitFor(() => expect(screen.getByTestId('queue-now')).toHaveTextContent('Stopped'));

    queuesMock.getQueue.mockResolvedValue(detail({ status: 'Running' }));
    queuesMock.getQueueMonitor.mockResolvedValue(monitorDto({
      running: true,
      current: {
        sequenceId: 's1', sequenceName: 'Fresh', stale: false, scheduleKind: 'OncePerRun', reason: '',
        expectedAt: null, relativeLabel: null, repeats: false, order: 0
      }
    }));
    await act(async () => { jest.advanceTimersByTime(5000); });
    expect(screen.getByTestId('queue-now')).toHaveTextContent('Running: Fresh');

    act(() => setVisibility('hidden'));
    const calls = queuesMock.getQueue.mock.calls.length;
    await act(async () => { jest.advanceTimersByTime(30000); });
    expect(queuesMock.getQueue.mock.calls.length).toBe(calls);
    await act(async () => { setVisibility('visible'); });
    expect(queuesMock.getQueue.mock.calls.length).toBe(calls + 1);
  });

  it('sends no request after the connection is lost', async () => {
    jest.useFakeTimers();
    const { rerender } = render(<View initialQueueId="q1" connectionState="online" />);
    await act(async () => { await Promise.resolve(); });
    rerender(<View initialQueueId="q1" connectionState="lost" />);
    const calls = queuesMock.getQueue.mock.calls.length;
    await act(async () => { jest.advanceTimersByTime(30000); });
    expect(queuesMock.getQueue.mock.calls.length).toBe(calls);
  });
});

describe('PhoneQueuesView queue id', () => {
  it('shows "Queue not found" with a button to the list for an unknown id', async () => {
    queuesMock.getQueue.mockRejectedValue(new ApiError(404, 'Not found'));
    render(<View initialQueueId="nope" />);
    expect(await screen.findByText('Queue not found')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Go to the queue list' }));
    expect(await screen.findByTestId('phone-queues')).toBeInTheDocument();
  });

  it('takes the open queue from the prop, not from local state', async () => {
    const onOpenQueue = jest.fn();
    render(<PhoneQueuesView queueId={null} onOpenQueue={onOpenQueue} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open Daily' }));
    expect(onOpenQueue).toHaveBeenCalledWith('q1');
    expect(screen.queryByTestId('phone-queue-detail')).toBeNull();
  });
});

describe('PhoneQueuesView Run next (feature 184)', () => {
  const runningTemplate = (): templatesApi.QueueTemplateDetail => ({
    id: 't1', name: 'Daily tpl', entryCount: 3, createdAt: null, updatedAt: null,
    entries: [
      { entryId: 'e1', sequenceId: 's1', sequenceName: 'Help All', stale: false, scheduleType: 'OncePerRun', timerTimeOfDay: null, timerRelativeOffset: null, enabled: true },
      { entryId: 'e2', sequenceId: 's2', sequenceName: 'Gift', stale: false, scheduleType: 'OncePerRun', timerTimeOfDay: null, timerRelativeOffset: null, enabled: true },
      { entryId: 'e3', sequenceId: 's3', sequenceName: 'Chest', stale: false, scheduleType: 'OncePerRun', timerTimeOfDay: null, timerRelativeOffset: null, enabled: false }
    ]
  });

  const openRunning = async (states: Record<string, queuesApi.EntryState>, props: Partial<PhoneQueuesViewProps> = {}) => {
    queuesMock.getQueue.mockResolvedValue(detail({ status: 'Running' }));
    templatesMock.getQueueTemplate.mockResolvedValue(runningTemplate());
    queuesMock.getQueueMonitor.mockResolvedValue(monitorDto({ running: true, entryStates: states }));
    render(<View initialQueueId="q1" {...props} />);
    await screen.findByTestId('phone-queue-detail');
    return screen.findByRole('switch', { name: 'Help All' });
  };

  it('shows the Run next button on an idle row of a running queue, as a touch size button', async () => {
    await openRunning({ e1: 'idle', e2: 'scheduled' });

    const button = await screen.findByRole('button', { name: 'Run next Help All' });
    expect(button).toBeEnabled();
    expect(button).toHaveClass('ui-icon-button--touch');
    expect(button).toHaveAttribute('title', 'Run next');
  });

  it('keeps the button off when the state is not idle, and gives the state as text on the row', async () => {
    await openRunning({ e1: 'queued', e2: 'scheduled' });

    expect(await screen.findByRole('button', { name: 'Run next Help All' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Run next Gift' })).toBeDisabled();
    expect(screen.getByText('Queued to run next')).toBeInTheDocument();
    expect(screen.getByText(/^Scheduled/)).toBeInTheDocument();
  });

  it('shows no button for a disabled row, and no button when the queue does not run', async () => {
    await openRunning({ e1: 'idle' });
    await screen.findByRole('button', { name: 'Run next Help All' });
    expect(screen.queryByRole('button', { name: 'Run next Chest' })).toBeNull();
  });

  it('shows no Run next button for a stopped queue', async () => {
    queuesMock.getQueue.mockResolvedValue(detail({ status: 'Stopped' }));
    templatesMock.getQueueTemplate.mockResolvedValue(runningTemplate());
    render(<View initialQueueId="q1" />);
    await screen.findByRole('switch', { name: 'Help All' });

    expect(screen.queryByRole('button', { name: /Run next/ })).toBeNull();
  });

  it('calls runNextEntry one time with the queue ID and the entry ID, then reads the detail again', async () => {
    queuesMock.runNextEntry.mockResolvedValue({ entryId: 'e1', sequenceId: 's1', alreadyQueued: false, state: 'queued' });
    await openRunning({ e1: 'idle' });
    const button = await screen.findByRole('button', { name: 'Run next Help All' });
    const reads = queuesMock.getQueue.mock.calls.length;

    fireEvent.click(button);

    await waitFor(() => expect(queuesMock.runNextEntry).toHaveBeenCalledWith('q1', 'e1'));
    expect(queuesMock.runNextEntry).toHaveBeenCalledTimes(1);
    await waitFor(() => expect(queuesMock.getQueue.mock.calls.length).toBeGreaterThan(reads));
  });

  it('shows the text of a refused call and sends no second call', async () => {
    queuesMock.runNextEntry.mockRejectedValue(new Error('The entry has a pending run.'));
    await openRunning({ e1: 'idle' });

    fireEvent.click(await screen.findByRole('button', { name: 'Run next Help All' }));

    expect(await screen.findByText('The entry has a pending run.')).toBeInTheDocument();
    expect(queuesMock.runNextEntry).toHaveBeenCalledTimes(1);
  });

  it('turns the button off and sends no call when the connection is lost', async () => {
    await openRunning({ e1: 'idle' }, { connectionState: 'lost' });

    const button = await screen.findByRole('button', { name: 'Run next Help All' });
    expect(button).toBeDisabled();
    fireEvent.click(button);
    expect(queuesMock.runNextEntry).not.toHaveBeenCalled();
  });

  it('has the touch size rule and the phone row rule in the CSS (mobile principles 3 and 6)', () => {
    const iconCss = readFileSync(join(__dirname, '..', '..', 'ui', 'ui.css'), 'utf8');
    const phoneCss = readFileSync(join(__dirname, '..', '..', 'phone', 'phone.css'), 'utf8');

    expect(iconCss).toMatch(/\.ui-icon-button--touch\s*\{[^}]*width:\s*var\(--gb-size-icon-button-touch\)/s);
    expect(phoneCss).toMatch(/\.phone-schedule-row\s*\{[^}]*min-height:\s*var\(--gb-size-row-phone\)/s);
    expect(phoneCss).toMatch(/\.phone-card__title\s*\{[^}]*text-overflow:\s*ellipsis/s);
  });
});

describe('PhoneQueuesView "Not live" mark (feature 199)', () => {
  it('shows the mark on the card of a running queue with a not-live device only', async () => {
    queuesMock.listQueues.mockResolvedValue([
      queue({ id: 'q1', name: 'Daily', status: 'Running', deviceLiveness: 'not_live' }),
      queue({ id: 'q2', name: 'Farm', status: 'Running', deviceLiveness: 'live' }),
      queue({ id: 'q3', name: 'Idle', status: 'Stopped' })
    ]);
    render(<View />);

    const card = await screen.findByTestId('queue-card-q1');
    expect(within(card).getByText('Not live')).toBeInTheDocument();
    expect(within(screen.getByTestId('queue-card-q2')).queryByText('Not live')).toBeNull();
    expect(within(screen.getByTestId('queue-card-q3')).queryByText('Not live')).toBeNull();
  });

  it('shows the mark in the detail when the health block says not live', async () => {
    queuesMock.listQueues.mockResolvedValue([queue({ id: 'q1', name: 'Daily', status: 'Running' })]);
    queuesMock.getQueue.mockResolvedValue(detail({
      status: 'Running',
      health: { paused: false, deviceLiveness: { state: 'not_live', reason: 'capture_stalled' } }
    }));
    render(<View />);

    fireEvent.click(await screen.findByRole('button', { name: 'Open Daily' }));

    const section = await screen.findByTestId('phone-queue-detail');
    expect((await within(section).findAllByText('Not live')).length).toBeGreaterThan(0);
  });

  it('shows no mark in the detail when the device is live', async () => {
    queuesMock.listQueues.mockResolvedValue([queue({ id: 'q1', name: 'Daily', status: 'Running' })]);
    queuesMock.getQueue.mockResolvedValue(detail({
      status: 'Running',
      health: { paused: false, deviceLiveness: { state: 'live' } }
    }));
    render(<View />);

    fireEvent.click(await screen.findByRole('button', { name: 'Open Daily' }));

    const section = await screen.findByTestId('phone-queue-detail');
    await within(section).findByTestId('queue-status');
    expect(within(section).queryByText('Not live')).toBeNull();
  });
});

describe('PhoneQueuesView cards and footer bar (feature 210)', () => {
  const runningTemplate = (): templatesApi.QueueTemplateDetail => ({
    id: 't1', name: 'Daily tpl', entryCount: 2, createdAt: null, updatedAt: null,
    entries: [
      { entryId: 'e1', sequenceId: 's1', sequenceName: 'Help All', stale: false, scheduleType: 'OncePerRun', timerTimeOfDay: null, timerRelativeOffset: null, enabled: true },
      { entryId: 'e2', sequenceId: 's2', sequenceName: 'Gift', stale: false, scheduleType: 'Timer', timerTimeOfDay: '23:30', timerRelativeOffset: null, enabled: true }
    ]
  });

  it('shows the chip line, the Sequences card with group titles, the Queue card, and the Start button in the footer for a stopped queue', async () => {
    templatesMock.getQueueTemplate.mockResolvedValue(runningTemplate());
    render(<View initialQueueId="q1" />);
    await screen.findByRole('switch', { name: 'Help All' });

    expect(screen.getByTestId('queue-status')).toHaveTextContent('Stopped');
    const sequences = screen.getByRole('region', { name: 'Sequences' });
    expect(within(sequences).getByText('Once per run')).toBeInTheDocument();
    expect(within(sequences).getByText('Scheduled')).toBeInTheDocument();
    const card = screen.getByRole('region', { name: 'Queue' });
    expect(within(card).getByText('Emulator')).toBeInTheDocument();
    expect(within(card).queryByText('Cycle')).not.toBeInTheDocument();
    const start = screen.getByRole('button', { name: 'Start' });
    expect(start).toHaveClass('ui-button--primary');
    expect(start.closest('.ui-footer-bar')).not.toBeNull();
    expect(screen.queryByRole('region', { name: 'Now running' })).not.toBeInTheDocument();
  });

  it('shows the Now running card, and Pause and Stop in the footer for a running queue', async () => {
    queuesMock.getQueue.mockResolvedValue(detail({ status: 'Running', health: { paused: false, operatorPause: 'none' } }));
    templatesMock.getQueueTemplate.mockResolvedValue(runningTemplate());
    queuesMock.getQueueMonitor.mockResolvedValue(monitorDto({ running: true, deviceSerial: 'emulator-5558' }));
    render(<View initialQueueId="q1" />);

    expect(await screen.findByRole('region', { name: 'Now running' })).toBeInTheDocument();
    const footer = document.querySelector('.ui-footer-bar') as HTMLElement;
    expect(within(footer).getByRole('button', { name: 'Pause' })).toBeInTheDocument();
    expect(within(footer).getByRole('button', { name: 'Stop' })).toBeInTheDocument();
    expect(screen.getByRole('status', { name: 'Status: Running' })).toBeInTheDocument();
  });

  it('shows the Pausing chip and no text back button or arrow glyph', async () => {
    queuesMock.getQueue.mockResolvedValue(detail({ status: 'Running', health: { paused: false, operatorPause: 'pausing' } }));
    templatesMock.getQueueTemplate.mockResolvedValue(runningTemplate());
    queuesMock.getQueueMonitor.mockResolvedValue(monitorDto({ running: true }));
    render(<View initialQueueId="q1" />);

    expect(await screen.findByRole('status', { name: 'Status: Pausing' })).toBeInTheDocument();
    expect(screen.queryByText(/← Back/)).not.toBeInTheDocument();
  });
});

describe('PhoneQueuesView status (feature 239)', () => {
  it('shows the chip Idle, the mark Not live, and "Waiting for the device" on the cards', async () => {
    queuesMock.listQueues.mockResolvedValue([
      queue({ id: 'idle', name: 'Sleeping', status: 'Running' }),
      queue({ id: 'dead', name: 'Gated', status: 'Running', deviceLiveness: 'not_live' })
    ]);
    queuesMock.getQueueMonitor.mockImplementation(async (id) => ({ ...monitorDto(), queueId: id, running: true, current: null, upcoming: [], hasDueWork: id === 'dead' }));

    render(<PhoneQueuesView />);

    const sleeping = await screen.findByTestId('queue-card-idle');
    expect(await within(sleeping).findByText('Idle')).toBeInTheDocument();
    const gated = screen.getByTestId('queue-card-dead');
    expect(gated).toHaveTextContent('Waiting for the device');
    expect(within(gated).getByTestId('not-live-chip')).toBeInTheDocument();
  });
});
