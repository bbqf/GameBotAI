import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { QueuesPage } from '../QueuesPage';
import { listQueues, getQueue, replaceQueueEntries } from '../../services/queues';
import { listSequences } from '../../services/sequences';
import { saveQueueTemplate, getQueueTemplate, listQueueTemplates } from '../../services/queueTemplates';

jest.mock('../../services/queues');
jest.mock('../../services/sequences');
jest.mock('../../services/queueTemplates');
jest.mock('../../services/useAdbDevices', () => ({
  useAdbDevices: () => ({ devices: [{ serial: 'emu-1' }], loading: false, error: undefined, refresh: () => {} }),
}));

const listQueuesMock = listQueues as jest.MockedFunction<typeof listQueues>;
const getQueueMock = getQueue as jest.MockedFunction<typeof getQueue>;
const replaceEntriesMock = replaceQueueEntries as jest.MockedFunction<typeof replaceQueueEntries>;
const listSequencesMock = listSequences as jest.MockedFunction<typeof listSequences>;
const saveTemplateMock = saveQueueTemplate as jest.MockedFunction<typeof saveQueueTemplate>;
const getTemplateMock = getQueueTemplate as jest.MockedFunction<typeof getQueueTemplate>;
const listTemplatesMock = listQueueTemplates as jest.MockedFunction<typeof listQueueTemplates>;

const queue = (over: Partial<any> = {}) => ({
  id: 'q1', name: 'Daily', emulatorSerial: 'emu-1', cycleExecution: false, status: 'Stopped', entryCount: 2, ...over,
});

const detailWithEntries = (over: Partial<any> = {}) => ({
  ...queue(over),
  entries: [
    { entryId: 'e1', sequenceId: 'seq-a', sequenceName: 'A', stale: false },
    { entryId: 'e2', sequenceId: 'seq-b', sequenceName: 'B', stale: false },
  ],
  ...over,
});

beforeEach(() => {
  jest.resetAllMocks();
  listQueuesMock.mockResolvedValue([queue()] as any);
  listSequencesMock.mockResolvedValue([] as any);
  getQueueMock.mockResolvedValue(detailWithEntries() as any);
  listTemplatesMock.mockResolvedValue([{ id: 't1', name: 'Daily Farm', entryCount: 1, createdAt: null, updatedAt: null }] as any);
  saveTemplateMock.mockResolvedValue({} as any);
  replaceEntriesMock.mockResolvedValue({} as any);
});

/** Saves a template so the queue becomes "associated" with the name "Daily Farm". */
const openEditAndAssociate = async () => {
  render(<QueuesPage />);
  await screen.findByText('Daily');
  fireEvent.click(screen.getByText('Daily'));
  await screen.findByRole('heading', { name: 'Daily', level: 2 });
  fireEvent.click(screen.getByRole('button', { name: 'Save to template' }));
  const area = screen.getByRole('form', { name: 'Save to template' });
  fireEvent.change(within(area).getByLabelText('Template name'), { target: { value: 'Daily Farm' } });
  // After the save the server gives the link of the template.
  getQueueMock.mockResolvedValue({ ...((await getQueueMock('q1')) as any), linkedTemplateId: 't1', linkedTemplateName: 'Daily Farm' });
  fireEvent.click(within(area).getByRole('button', { name: 'Save' }));
  // Wait for the save to complete (association set) — the inline success confirmation appears.
  await screen.findByText('Template "Daily Farm" saved successfully.');
  // Order-aware save (feature 061) persists the entry order via replaceQueueEntries; the reload
  // assertions below only care about what the *reload* action does, so reset the call history.
  replaceEntriesMock.mockClear();
};

/** Opens the menu of the header and chooses "Reload from template". */
const reloadFromMenu = () => {
  fireEvent.click(screen.getByRole('button', { name: 'More actions for Daily' }));
  fireEvent.click(screen.getByRole('menuitem', { name: 'Reload from template' }));
};

describe('QueuesPage reload template', () => {
  it('has no menu item "Reload from template" when no template is associated', async () => {
    render(<QueuesPage />);
    await screen.findByText('Daily');
    fireEvent.click(screen.getByText('Daily'));
    await screen.findByRole('heading', { name: 'Daily', level: 2 });
    fireEvent.click(screen.getByRole('button', { name: 'More actions for Daily' }));
    expect(screen.queryByRole('menuitem', { name: 'Reload from template' })).not.toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'Duplicate' })).toBeInTheDocument();
  });

  it('prompts before replacing divergent non-empty entries, then applies on confirm', async () => {
    getTemplateMock.mockResolvedValue({
      id: 't1', name: 'Daily Farm', entryCount: 1, createdAt: null, updatedAt: null,
      entries: [{ sequenceId: 'seq-x', sequenceName: 'X', stale: false }],
    } as any);
    await openEditAndAssociate();

    reloadFromMenu();
    const confirm = await screen.findByRole('dialog', { name: 'Reload template' });
    fireEvent.click(within(confirm).getByRole('button', { name: 'Reload' }));

    await waitFor(() => expect(replaceEntriesMock).toHaveBeenCalledWith('q1', ['seq-x']));
  });

  it('leaves entries unchanged when the reload confirmation is canceled', async () => {
    getTemplateMock.mockResolvedValue({
      id: 't1', name: 'Daily Farm', entryCount: 1, createdAt: null, updatedAt: null,
      entries: [{ sequenceId: 'seq-x', sequenceName: 'X', stale: false }],
    } as any);
    await openEditAndAssociate();

    reloadFromMenu();
    const confirm = await screen.findByRole('dialog', { name: 'Reload template' });
    fireEvent.click(within(confirm).getByRole('button', { name: 'Cancel' }));

    expect(replaceEntriesMock).not.toHaveBeenCalled();
  });

  it('applies without a prompt when current entries already match the template', async () => {
    getTemplateMock.mockResolvedValue({
      id: 't1', name: 'Daily Farm', entryCount: 2, createdAt: null, updatedAt: null,
      entries: [
        { sequenceId: 'seq-a', sequenceName: 'A', stale: false },
        { sequenceId: 'seq-b', sequenceName: 'B', stale: false },
      ],
    } as any);
    await openEditAndAssociate();

    reloadFromMenu();
    await waitFor(() => expect(getTemplateMock).toHaveBeenCalled());
    expect(screen.queryByRole('dialog', { name: 'Reload template' })).not.toBeInTheDocument();
    expect(replaceEntriesMock).not.toHaveBeenCalled();
  });

  it('applies without a prompt when the queue is empty', async () => {
    getQueueMock.mockResolvedValue(detailWithEntries({ entryCount: 0, entries: [] }) as any);
    getTemplateMock.mockResolvedValue({
      id: 't1', name: 'Daily Farm', entryCount: 1, createdAt: null, updatedAt: null,
      entries: [{ sequenceId: 'seq-x', sequenceName: 'X', stale: false }],
    } as any);
    await openEditAndAssociate();

    reloadFromMenu();
    await waitFor(() => expect(replaceEntriesMock).toHaveBeenCalledWith('q1', ['seq-x']));
    expect(screen.queryByRole('dialog', { name: 'Reload template' })).not.toBeInTheDocument();
  });

  it('reports when the associated template is no longer available', async () => {
    await openEditAndAssociate();
    listTemplatesMock.mockResolvedValue([] as any);

    reloadFromMenu();
    expect(await screen.findByText('Template "Daily Farm" is no longer available.')).toBeInTheDocument();
    expect(replaceEntriesMock).not.toHaveBeenCalled();
  });
});
