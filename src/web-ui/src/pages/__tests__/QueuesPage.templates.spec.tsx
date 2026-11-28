import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { QueuesPage } from '../QueuesPage';
import { listQueues, getQueue, updateQueue, replaceQueueEntries, addQueueEntry } from '../../services/queues';
import { listSequences } from '../../services/sequences';
import { saveQueueTemplate, getQueueTemplate, listQueueTemplates, deleteQueueTemplate } from '../../services/queueTemplates';
import { ApiError } from '../../lib/api';
import { openDetail, openEntryPanel } from '../../testUtils/queuesPage';

jest.mock('../../services/queues');
jest.mock('../../services/sequences');
jest.mock('../../services/queueTemplates');
jest.mock('../../services/useAdbDevices', () => ({
  useAdbDevices: () => ({ devices: [{ serial: 'emu-1' }], loading: false, error: undefined, refresh: () => {} }),
}));

const listQueuesMock = listQueues as jest.MockedFunction<typeof listQueues>;
const getQueueMock = getQueue as jest.MockedFunction<typeof getQueue>;
const updateQueueMock = updateQueue as jest.MockedFunction<typeof updateQueue>;
const replaceEntriesMock = replaceQueueEntries as jest.MockedFunction<typeof replaceQueueEntries>;
const listSequencesMock = listSequences as jest.MockedFunction<typeof listSequences>;
const saveTemplateMock = saveQueueTemplate as jest.MockedFunction<typeof saveQueueTemplate>;
const getTemplateMock = getQueueTemplate as jest.MockedFunction<typeof getQueueTemplate>;
const listTemplatesMock = listQueueTemplates as jest.MockedFunction<typeof listQueueTemplates>;
const deleteTemplateMock = deleteQueueTemplate as jest.MockedFunction<typeof deleteQueueTemplate>;

const queue = (over: Partial<any> = {}) => ({
  id: 'q1', name: 'Daily', emulatorSerial: 'emu-1', cycleExecution: false, status: 'Stopped', entryCount: 2, ...over,
});

const detailWithEntries = () => ({
  ...queue(),
  entries: [
    { entryId: 'e1', sequenceId: 'seq-a', sequenceName: 'A', stale: false },
    { entryId: 'e2', sequenceId: 'seq-b', sequenceName: 'B', stale: false },
  ],
});

const templateDetail = () => ({
  id: 't1', name: 'Daily Farm', entryCount: 1, createdAt: null, updatedAt: null,
  entries: [{ sequenceId: 'seq-x', sequenceName: 'X', stale: false, scheduleType: 'OncePerRun', timerTimeOfDay: null }],
});

beforeEach(() => {
  jest.resetAllMocks();
  listQueuesMock.mockResolvedValue([queue()] as any);
  listSequencesMock.mockResolvedValue([] as any);
  getQueueMock.mockResolvedValue(detailWithEntries() as any);
  listTemplatesMock.mockResolvedValue([{ id: 't1', name: 'Daily Farm', entryCount: 1, createdAt: null, updatedAt: null }] as any);
  getTemplateMock.mockResolvedValue(templateDetail() as any);
  replaceEntriesMock.mockResolvedValue({} as any);
  updateQueueMock.mockResolvedValue({} as any);
});

const openEditQueue = async () => {
  render(<QueuesPage />);
  await openDetail();
};

/** Opens the name form of the Template card. */
const openSaveForm = () => {
  fireEvent.click(screen.getByRole('button', { name: 'Save to template' }));
  return screen.getByRole('form', { name: 'Save to template' });
};

/** With the detail page open, types the template name in the name form and saves. */
const saveTemplateAs = async (name: string) => {
  const form = openSaveForm();
  fireEvent.change(within(form).getByLabelText('Template name'), { target: { value: name } });
  fireEvent.click(within(form).getByRole('button', { name: 'Save' }));
};

/** Opens the detail page, then saves the template under a typed name. */
const openEditAndSaveAs = async (name: string) => {
  await openEditQueue();
  await saveTemplateAs(name);
};

describe('QueuesPage template save wiring', () => {
  it('builds sequenceIds from the current entries and saves (via the name form)', async () => {
    saveTemplateMock.mockResolvedValue({} as any);
    await openEditAndSaveAs('Daily Farm');

    await waitFor(() =>
      expect(saveTemplateMock).toHaveBeenCalledWith({
        name: 'Daily Farm',
        entries: [
          { sequenceId: 'seq-a', scheduleType: 'OncePerRun' },
          { sequenceId: 'seq-b', scheduleType: 'OncePerRun' },
        ],
        overwrite: false,
      })
    );
    // The confirmation appears in the Template card, not via the page-top status banner.
    const controls = screen.getByRole('region', { name: 'Queue templates' });
    expect(await within(controls).findByText('Template "Daily Farm" saved successfully.')).toBeInTheDocument();
  });

  it('saves under a brand-new name in one action (no overwrite prompt)', async () => {
    saveTemplateMock.mockResolvedValue({} as any);
    await openEditAndSaveAs('Fresh Name');

    await waitFor(() =>
      expect(saveTemplateMock).toHaveBeenCalledWith({
        name: 'Fresh Name',
        entries: [
          { sequenceId: 'seq-a', scheduleType: 'OncePerRun' },
          { sequenceId: 'seq-b', scheduleType: 'OncePerRun' },
        ],
        overwrite: false,
      })
    );
    expect(screen.queryByRole('dialog', { name: 'Overwrite template?' })).not.toBeInTheDocument();
  });

  it('Save to template re-saves the associated template in one step under the old name', async () => {
    // The queue is already linked to "Daily Farm". The name form starts with that name, and Save overwrites it.
    getQueueMock.mockResolvedValue({
      ...detailWithEntries(),
      linkedTemplateId: 't1',
      linkedTemplateName: 'Daily Farm',
    } as any);
    saveTemplateMock.mockResolvedValue({} as any);
    await openEditQueue();
    expect(screen.getByText('Daily Farm')).toBeInTheDocument();

    const form = openSaveForm();
    expect(within(form).getByLabelText('Template name')).toHaveValue('Daily Farm');
    fireEvent.click(within(form).getByRole('button', { name: 'Save' }));

    await waitFor(() =>
      expect(saveTemplateMock).toHaveBeenCalledWith({
        name: 'Daily Farm',
        entries: [
          { sequenceId: 'seq-a', scheduleType: 'OncePerRun' },
          { sequenceId: 'seq-b', scheduleType: 'OncePerRun' },
        ],
        overwrite: true,
      })
    );
    expect(screen.queryByRole('dialog', { name: 'Overwrite template?' })).not.toBeInTheDocument();
  });

  it('saves a typed new name as a new template (overwrite = false) for a queue that has a template', async () => {
    getQueueMock.mockResolvedValue({
      ...detailWithEntries(),
      linkedTemplateId: 't1',
      linkedTemplateName: 'Daily Farm',
    } as any);
    saveTemplateMock.mockResolvedValue({} as any);
    await openEditQueue();

    await saveTemplateAs('Renamed Farm');

    await waitFor(() =>
      expect(saveTemplateMock).toHaveBeenCalledWith({
        name: 'Renamed Farm',
        entries: [
          { sequenceId: 'seq-a', scheduleType: 'OncePerRun' },
          { sequenceId: 'seq-b', scheduleType: 'OncePerRun' },
        ],
        overwrite: false,
      })
    );
  });

  it('starts the name form with an empty name when the queue has no associated template', async () => {
    await openEditQueue();
    const form = openSaveForm();
    expect(within(form).getByLabelText('Template name')).toHaveValue('');
  });

  it('on a differing name that collides (409) prompts to overwrite and re-saves with overwrite=true', async () => {
    saveTemplateMock
      .mockRejectedValueOnce(new ApiError(409, 'template_exists'))
      .mockResolvedValueOnce({} as any);
    // No linked template (associated name undefined): a typed name always takes the differing path.
    await openEditAndSaveAs('Daily Farm');

    const confirm = await screen.findByRole('dialog', { name: 'Overwrite template?' });
    fireEvent.click(within(confirm).getByRole('button', { name: 'Overwrite' }));

    await waitFor(() =>
      expect(saveTemplateMock).toHaveBeenLastCalledWith({
        name: 'Daily Farm',
        entries: [
          { sequenceId: 'seq-a', scheduleType: 'OncePerRun' },
          { sequenceId: 'seq-b', scheduleType: 'OncePerRun' },
        ],
        overwrite: true,
      })
    );
  });
});

describe('QueuesPage save confirmations (US2, feature 210)', () => {
  const openSettingsForm = async () => {
    render(<QueuesPage />);
    await openDetail();
    fireEvent.click(screen.getByRole('button', { name: 'Settings' }));
    await screen.findByRole('heading', { name: 'Settings · Daily', level: 2 });
  };

  it('shows the queue-save success message on the detail page after the save, once', async () => {
    updateQueueMock.mockResolvedValue({} as any);
    await openSettingsForm();
    fireEvent.change(screen.getByLabelText('Name *'), { target: { value: 'Daily Renamed' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(updateQueueMock).toHaveBeenCalled());
    expect(await screen.findByText('Queue updated.')).toBeInTheDocument();
    expect(screen.getAllByText('Queue updated.')).toHaveLength(1);
    expect(screen.queryByRole('heading', { name: /^Settings ·/ })).not.toBeInTheDocument();
  });

  it('shows a queue-save error on the settings page when the save fails', async () => {
    updateQueueMock.mockRejectedValue(new Error('Update failed'));
    await openSettingsForm();
    fireEvent.change(screen.getByLabelText('Name *'), { target: { value: 'Daily Renamed' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));

    expect(await screen.findByText('Update failed')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Settings · Daily', level: 2 })).toBeInTheDocument();
  });

  it('shows a template-save success confirmation in the Template card', async () => {
    saveTemplateMock.mockResolvedValue({} as any);
    await openEditAndSaveAs('Fresh One');

    const controls = screen.getByRole('region', { name: 'Queue templates' });
    expect(await within(controls).findByText('Template "Fresh One" saved successfully.')).toBeInTheDocument();
    // Not surfaced via the page-top banner.
    expect(screen.getAllByText('Template "Fresh One" saved successfully.')).toHaveLength(1);
  });
});

const openLoadSection = async () => {
  render(<QueuesPage />);
  await openDetail();
  fireEvent.click(screen.getByRole('button', { name: 'Load…' }));
  return screen.findByRole('region', { name: 'Load template' });
};

describe('QueuesPage template load wiring', () => {
  it('replaces entries after confirming the replacement for a non-empty queue', async () => {
    const picker = await openLoadSection();
    fireEvent.click(await within(picker).findByRole('button', { name: 'Load' }));

    const confirm = await screen.findByRole('dialog', { name: 'Replace queue entries' });
    fireEvent.click(within(confirm).getByRole('button', { name: 'Replace' }));

    await waitFor(() => expect(replaceEntriesMock).toHaveBeenCalledWith('q1', ['seq-x']));
  });

  it('does not replace entries when the replacement is canceled', async () => {
    const picker = await openLoadSection();
    fireEvent.click(await within(picker).findByRole('button', { name: 'Load' }));

    const confirm = await screen.findByRole('dialog', { name: 'Replace queue entries' });
    fireEvent.click(within(confirm).getByRole('button', { name: 'Cancel' }));

    expect(replaceEntriesMock).not.toHaveBeenCalled();
  });

  it('pre-fills the editable name with the loaded template name', async () => {
    getQueueMock.mockResolvedValue({ ...queue({ entryCount: 0 }), entries: [] } as any);
    const picker = await openLoadSection();
    fireEvent.click(await within(picker).findByRole('button', { name: 'Load' }));
    await waitFor(() => expect(replaceEntriesMock).toHaveBeenCalledWith('q1', ['seq-x']));

    // The card shows the loaded template; the name form shows it pre-filled.
    const controls = screen.getByRole('region', { name: 'Queue templates' });
    await waitFor(() => expect(within(controls).getAllByText('Daily Farm').length).toBeGreaterThan(0));
    const form = openSaveForm();
    expect(within(form).getByLabelText('Template name')).toHaveValue('Daily Farm');
  });

  it('shows the Now running card and no template load control while the queue is running', async () => {
    // Feature 173: a running queue opens the detail page with the live monitor. The editor changes the template only,
    // so the template Load control is not reachable (a queue with no template shows read-only entries).
    getQueueMock.mockResolvedValue({ ...detailWithEntries(), status: 'Running' } as any);
    render(<QueuesPage />);
    await screen.findByText('Daily');
    fireEvent.click(screen.getByText('Daily'));
    await screen.findByTestId('queue-monitor');
    expect(screen.queryByText('Edit Queue')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Load…' })).not.toBeInTheDocument();
    expect(screen.getByText('Link a template to edit this queue while it runs.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Reload Template' })).not.toBeInTheDocument();
  });

  it('loads the same template independently into two different queues (FR-016)', async () => {
    listQueuesMock.mockResolvedValue([queue({ id: 'q1', name: 'Daily' }), queue({ id: 'q2', name: 'Arena' })] as any);
    getQueueMock.mockImplementation((id: string) => Promise.resolve({ ...queue({ id, name: id === 'q2' ? 'Arena' : 'Daily', entryCount: 0 }), entries: [] } as any));

    render(<QueuesPage />);
    await openDetail('Daily');
    fireEvent.click(screen.getByRole('button', { name: 'Load…' }));
    fireEvent.click(within(await screen.findByRole('region', { name: 'Load template' })).getByRole('button', { name: 'Load' }));
    await waitFor(() => expect(replaceEntriesMock).toHaveBeenCalledWith('q1', ['seq-x']));

    // The detail page replaces the overview list; return to it before selecting the second queue.
    fireEvent.click(screen.getByRole('button', { name: 'Back' }));
    fireEvent.click(await screen.findByText('Arena'));
    await waitFor(() => expect(getQueueMock).toHaveBeenLastCalledWith('q2'));
    await screen.findByRole('heading', { name: 'Arena', level: 2 });
    fireEvent.click(screen.getByRole('button', { name: 'Load…' }));
    fireEvent.click(within(await screen.findByRole('region', { name: 'Load template' })).getByRole('button', { name: 'Load' }));
    await waitFor(() => expect(replaceEntriesMock).toHaveBeenCalledWith('q2', ['seq-x']));
  });
});

describe('QueuesPage AtQueueStart round-trip (feature 060, T013)', () => {
  it('saves an AtQueueStart entry and reflects it after reload', async () => {
    saveTemplateMock.mockResolvedValue({ id: 't1' } as any);
    // Reload returns the saved template with the entry typed AtQueueStart.
    getTemplateMock.mockResolvedValue({
      id: 't1', name: 'At Start Farm', entryCount: 1, createdAt: null, updatedAt: null,
      entries: [
        { sequenceId: 'seq-a', sequenceName: 'A', stale: false, scheduleType: 'AtQueueStart', timerTimeOfDay: null },
        { sequenceId: 'seq-b', sequenceName: 'B', stale: false, scheduleType: 'OncePerRun', timerTimeOfDay: null },
      ],
    } as any);

    render(<QueuesPage />);
    await openDetail();

    // Mark the first entry as "At Queue Start" via the schedule dropdown of the side panel, and apply it.
    openEntryPanel('A');
    fireEvent.change(screen.getByLabelText('Schedule type for A'), { target: { value: 'AtQueueStart' } });
    fireEvent.click(screen.getByRole('button', { name: 'Apply' }));

    // Save the template and confirm the schedule type is carried on the wire (SC-004).
    await saveTemplateAs('At Start Farm');

    await waitFor(() =>
      expect(saveTemplateMock).toHaveBeenCalledWith({
        name: 'At Start Farm',
        entries: [
          { sequenceId: 'seq-a', scheduleType: 'AtQueueStart' },
          { sequenceId: 'seq-b', scheduleType: 'OncePerRun' },
        ],
        overwrite: false,
      })
    );

    // The row still shows the at-queue-start type for the first entry, in its group.
    const start = screen.getByRole('region', { name: 'Start of execution' });
    expect(within(start).getByText('A')).toBeInTheDocument();
    expect(within(start).getByTestId('schedule-summary')).toHaveTextContent('At queue start');
  });
});

describe('QueuesPage scheduling areas round-trip (feature 061)', () => {
  // getQueue returns whatever order the last replaceQueueEntries set, with fresh entryIds —
  // mirroring the runtime API so the order-aware save path can be exercised end-to-end.
  const wireDynamicEntries = (initial: Array<{ sequenceId: string; sequenceName: string }>) => {
    let current = initial.map((e, i) => ({ entryId: `e${i + 1}`, sequenceId: e.sequenceId, sequenceName: e.sequenceName, stale: false }));
    getQueueMock.mockImplementation(() => Promise.resolve({ ...queue({ entryCount: current.length }), entries: current } as any));
    replaceEntriesMock.mockImplementation((_id: string, seqIds: string[]) => {
      current = seqIds.map((sid, i) => ({ entryId: `r${i + 1}`, sequenceId: sid, sequenceName: initial.find((x) => x.sequenceId === sid)?.sequenceName ?? sid, stale: false }));
      return Promise.resolve({} as any);
    });
  };

  const openEditor = async () => {
    render(<QueuesPage />);
    await openDetail();
  };

  it('I1: reassigning a card then saving persists the destination type in canonical order', async () => {
    wireDynamicEntries([{ sequenceId: 'seq-a', sequenceName: 'A' }, { sequenceId: 'seq-b', sequenceName: 'B' }]);
    saveTemplateMock.mockResolvedValue({ id: 't1' } as any);
    await openEditor();

    // Move A to "After every step" with the schedule selector of the side panel (non-drag path).
    openEntryPanel('A');
    fireEvent.change(screen.getByLabelText('Schedule type for A'), { target: { value: 'EveryStep' } });
    fireEvent.click(screen.getByRole('button', { name: 'Apply' }));

    // Canonical order now puts OncePerRun (B) before EveryStep (A).
    const after = screen.getByRole('region', { name: 'After every step' });
    expect(within(after).getByText('A')).toBeInTheDocument();
    expect(within(after).getByTestId('schedule-summary')).toHaveTextContent('Every step');

    await saveTemplateAs('Farm');

    await waitFor(() => expect(replaceEntriesMock).toHaveBeenCalledWith('q1', ['seq-b', 'seq-a']));
    await waitFor(() =>
      expect(saveTemplateMock).toHaveBeenCalledWith({
        name: 'Farm',
        entries: [
          { sequenceId: 'seq-b', scheduleType: 'OncePerRun' },
          { sequenceId: 'seq-a', scheduleType: 'EveryStep' },
        ],
        overwrite: false,
      })
    );
  });

  it('I2: saving is order-aware — persists the current linear order and builds the template in that order', async () => {
    wireDynamicEntries([{ sequenceId: 'seq-a', sequenceName: 'A' }, { sequenceId: 'seq-b', sequenceName: 'B' }]);
    saveTemplateMock.mockResolvedValue({ id: 't1' } as any);
    await openEditor();

    await saveTemplateAs('Ordered');

    // The runtime queue order is rewritten to the editor's linear order before the template is built.
    await waitFor(() => expect(replaceEntriesMock).toHaveBeenCalledWith('q1', ['seq-a', 'seq-b']));
    await waitFor(() =>
      expect(saveTemplateMock).toHaveBeenCalledWith({
        name: 'Ordered',
        entries: [
          { sequenceId: 'seq-a', scheduleType: 'OncePerRun' },
          { sequenceId: 'seq-b', scheduleType: 'OncePerRun' },
        ],
        overwrite: false,
      })
    );
  });

  it('I3: adding a sequence places it in "Once per run" and saves it as OncePerRun', async () => {
    wireDynamicEntries([{ sequenceId: 'seq-a', sequenceName: 'A' }]);
    listSequencesMock.mockResolvedValue([{ id: 'seq-c', name: 'Charlie', steps: [] }] as any);
    (addQueueEntry as jest.MockedFunction<typeof addQueueEntry>).mockImplementation((_id: string, sequenceId: string) => {
      return Promise.resolve({ entryId: 'e2', sequenceId, sequenceName: 'Charlie', stale: false } as any);
    });
    // After add, getQueue should reflect both entries.
    getQueueMock.mockResolvedValue({
      ...queue({ entryCount: 2 }),
      entries: [
        { entryId: 'e1', sequenceId: 'seq-a', sequenceName: 'A', stale: false },
        { entryId: 'e2', sequenceId: 'seq-c', sequenceName: 'Charlie', stale: false },
      ],
    } as any);
    replaceEntriesMock.mockResolvedValue({} as any);
    saveTemplateMock.mockResolvedValue({ id: 't1' } as any);
    await openEditor();

    fireEvent.change(screen.getByLabelText('Add sequence'), { target: { value: 'seq-c' } });
    fireEvent.click(screen.getByRole('button', { name: 'Add' }));

    const oncePerRun = await screen.findByRole('region', { name: 'Once per run' });
    await waitFor(() => expect(within(oncePerRun).getByTitle('Charlie')).toBeInTheDocument());

    await saveTemplateAs('Added');

    await waitFor(() =>
      expect(saveTemplateMock).toHaveBeenCalledWith({
        name: 'Added',
        entries: [
          { sequenceId: 'seq-a', scheduleType: 'OncePerRun' },
          { sequenceId: 'seq-c', scheduleType: 'OncePerRun' },
        ],
        overwrite: false,
      })
    );
  });

  it('I5: toggling a sequence off emits enabled:false in the save payload; the other stays clean (077)', async () => {
    wireDynamicEntries([{ sequenceId: 'seq-a', sequenceName: 'A' }, { sequenceId: 'seq-b', sequenceName: 'B' }]);
    saveTemplateMock.mockResolvedValue({ id: 't1' } as any);
    await openEditor();

    // Turn entry A off via its switch, then save.
    fireEvent.click(screen.getByRole('switch', { name: 'Disable A' }));
    await saveTemplateAs('Toggled');

    await waitFor(() =>
      expect(saveTemplateMock).toHaveBeenCalledWith({
        name: 'Toggled',
        entries: [
          { sequenceId: 'seq-a', scheduleType: 'OncePerRun', enabled: false },
          { sequenceId: 'seq-b', scheduleType: 'OncePerRun' },
        ],
        overwrite: false,
      })
    );
  });

  it('I6: a template loaded with a disabled entry renders it off (round-trip load, 077)', async () => {
    getQueueMock.mockResolvedValue({
      ...queue({ entryCount: 2 }),
      linkedTemplateId: 't1',
      linkedTemplateName: 'HasDisabled',
      entries: [
        { entryId: 'e1', sequenceId: 'seq-a', sequenceName: 'A', stale: false },
        { entryId: 'e2', sequenceId: 'seq-b', sequenceName: 'B', stale: false },
      ],
    } as any);
    getTemplateMock.mockResolvedValue({
      id: 't1', name: 'HasDisabled', entryCount: 2, createdAt: null, updatedAt: null,
      entries: [
        { sequenceId: 'seq-a', sequenceName: 'A', stale: false, scheduleType: 'OncePerRun', timerTimeOfDay: null, timerRelativeOffset: null, enabled: false },
        { sequenceId: 'seq-b', sequenceName: 'B', stale: false, scheduleType: 'OncePerRun', timerTimeOfDay: null, timerRelativeOffset: null, enabled: true },
      ],
    } as any);
    await openEditor();

    // A loads disabled: its switch offers "Enable A" (off); B offers "Disable B" (on).
    expect(await screen.findByRole('switch', { name: 'Enable A' })).toHaveAttribute('aria-checked', 'false');
    expect(screen.getByRole('switch', { name: 'Disable B' })).toHaveAttribute('aria-checked', 'true');
  });

  it('I4: a card moved out of "Scheduled" before save is emitted with the destination type and no timer fields', async () => {
    // Open a queue linked to a template whose first entry is a Timer with a time-of-day.
    getQueueMock.mockResolvedValue({
      ...queue({ entryCount: 2 }),
      linkedTemplateId: 't1',
      linkedTemplateName: 'Timed',
      entries: [
        { entryId: 'e1', sequenceId: 'seq-a', sequenceName: 'A', stale: false },
        { entryId: 'e2', sequenceId: 'seq-b', sequenceName: 'B', stale: false },
      ],
    } as any);
    getTemplateMock.mockResolvedValue({
      id: 't1', name: 'Timed', entryCount: 2, createdAt: null, updatedAt: null,
      entries: [
        { sequenceId: 'seq-a', sequenceName: 'A', stale: false, scheduleType: 'Timer', timerTimeOfDay: '15:30', timerRelativeOffset: null },
        { sequenceId: 'seq-b', sequenceName: 'B', stale: false, scheduleType: 'OncePerRun', timerTimeOfDay: null, timerRelativeOffset: null },
      ],
    } as any);
    replaceEntriesMock.mockResolvedValue({} as any);
    saveTemplateMock.mockResolvedValue({ id: 't1' } as any);
    await openEditor();

    // The Timer card renders in "Scheduled" with its time-of-day restored. The detail line shows it on the row.
    await waitFor(() => expect(within(screen.getByRole('region', { name: 'Scheduled' })).getByTestId('schedule-summary')).toHaveTextContent('Daily at 15:30'));
    openEntryPanel('A');
    expect(await screen.findByLabelText('Timer time for A')).toHaveValue('15:30');

    // Move it out to "Once per run"; its timer detail is retained in state but must not be emitted.
    fireEvent.change(screen.getByLabelText('Schedule type for A'), { target: { value: 'OncePerRun' } });
    fireEvent.click(screen.getByRole('button', { name: 'Apply' }));

    await saveTemplateAs('Moved');

    await waitFor(() =>
      expect(saveTemplateMock).toHaveBeenCalledWith({
        name: 'Moved',
        entries: [
          { sequenceId: 'seq-a', scheduleType: 'OncePerRun' },
          { sequenceId: 'seq-b', scheduleType: 'OncePerRun' },
        ],
        overwrite: false,
      })
    );
  });
});

describe('QueuesPage template delete wiring', () => {
  it('deletes a template from the picker without touching the queue entries', async () => {
    deleteTemplateMock.mockResolvedValue(undefined as any);
    const picker = await openLoadSection();
    expect(screen.getAllByTestId('queue-entry')).toHaveLength(2);

    fireEvent.click(await within(picker).findByRole('button', { name: 'Delete' }));
    const confirm = await screen.findByRole('dialog', { name: 'Confirm Delete' });
    listTemplatesMock.mockResolvedValue([] as any);
    fireEvent.click(within(confirm).getByRole('button', { name: 'Delete' }));

    await waitFor(() => expect(deleteTemplateMock).toHaveBeenCalledWith('t1'));
    expect(replaceEntriesMock).not.toHaveBeenCalled();
    expect(screen.getAllByTestId('queue-entry')).toHaveLength(2);
  });
});
