import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { QueueSchedulingAreas } from '../QueueSchedulingAreas';
import { QueueTemplateControls } from '../QueueTemplateControls';
import { QueueGameControls } from '../QueueGameControls';
import { RunningQueueEditor } from '../RunningQueueEditor';
import { EntrySchedule } from '../QueueEntryList';
import { QueueEntryDto } from '../../../services/queues';
import { SequenceDto } from '../../../services/sequences';
import { getQueueTemplate, listQueueTemplates } from '../../../services/queueTemplates';
import { listGames } from '../../../services/games';

jest.mock('../../../services/queues');
jest.mock('../../../services/queueTemplates');
jest.mock('../../../services/games');
jest.mock('../TemplateUpgradeNotice', () => ({ TemplateUpgradeNotice: () => null }));

const sequences = [{ id: 'seq-a', name: 'Alpha', steps: [] }] as unknown as SequenceDto[];

const entry = (entryId: string): QueueEntryDto => ({ entryId, sequenceId: `seq-${entryId}`, sequenceName: entryId.toUpperCase(), stale: false });

const baseProps = () => ({
  sequences,
  onAdd: jest.fn(),
  onRemove: jest.fn(),
  onReorderAndReassign: jest.fn(),
  onParameterValuesChange: jest.fn(),
  onTimerTimeChange: jest.fn(),
  onTimerModeChange: jest.fn(),
});

/** Gives the buttons of the container that show visible text. An icon button has an svg and no text. */
const buttonsWithText = (container: HTMLElement): string[] =>
  Array.from(container.querySelectorAll('button'))
    .filter((button) => (button.textContent ?? '').trim() !== '')
    .map((button) => (button.textContent ?? '').trim());

describe('Buttons of an entry row (feature 184, US3; feature 210)', () => {
  const renderRow = (schedule: EntrySchedule = { scheduleType: 'OncePerRun', timerTimeOfDay: '' }) => {
    const props = baseProps();
    render(<QueueSchedulingAreas entries={[entry('a')]} entrySchedule={{ a: schedule }} {...props} />);
    return { props, row: screen.getByTestId('queue-entry') };
  };

  it('are icon buttons with the names "Edit <label>" and "More actions for <label>" and a tooltip', () => {
    const { row } = renderRow();

    const edit = within(row).getByRole('button', { name: 'Edit A' });
    const more = within(row).getByRole('button', { name: 'More actions for A' });
    expect(edit).toHaveAttribute('title', 'Edit');
    expect(more).toHaveAttribute('title', 'More actions for A');
    expect(edit.querySelector('svg')).not.toBeNull();
    expect(more.querySelector('svg')).not.toBeNull();
  });

  it('shows no visible button text in the row', () => {
    const { row } = renderRow();

    expect(buttonsWithText(row)).toEqual([]);
  });

  it('gives Remove the danger tone and puts it last in the menu', () => {
    const { row } = renderRow();

    fireEvent.click(within(row).getByRole('button', { name: 'More actions for A' }));
    const items = screen.getAllByRole('menuitem');

    expect(items[items.length - 1]).toHaveTextContent('Remove');
    expect(items[items.length - 1]).toHaveClass('ui-menu__item--danger');
  });

  it('keeps aria-expanded on Edit and opens the side panel on a press', () => {
    const { row } = renderRow();
    const edit = within(row).getByRole('button', { name: 'Edit A' });
    expect(edit).toHaveAttribute('aria-expanded', 'false');

    fireEvent.click(edit);

    expect(screen.getByRole('dialog', { name: 'Edit A' })).toBeInTheDocument();
    expect(within(screen.getByTestId('queue-entry')).getByRole('button', { name: 'Edit A' })).toHaveAttribute('aria-expanded', 'true');
  });

  it('calls onRemove with the entry ID after the confirmation of Remove', () => {
    const { props, row } = renderRow();

    fireEvent.click(within(row).getByRole('button', { name: 'More actions for A' }));
    fireEvent.click(screen.getByRole('menuitem', { name: 'Remove' }));
    expect(props.onRemove).not.toHaveBeenCalled();
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Remove' }));

    expect(props.onRemove).toHaveBeenCalledWith('a');
  });

  it('keeps the form fields and the enable switch (no function is lost)', () => {
    const { row } = renderRow({ scheduleType: 'Timer', timerTimeOfDay: '15:30', timerMode: 'timeOfDay', enabled: true });
    fireEvent.click(within(row).getByRole('button', { name: 'Edit A' }));

    expect(within(row).getByRole('switch', { name: 'Disable A' })).toBeInTheDocument();
    const panel = within(screen.getByRole('dialog', { name: 'Edit A' }));
    expect(panel.getByLabelText('Schedule type for A')).toBeInTheDocument();
    expect(panel.getByLabelText('Timer time for A')).toBeInTheDocument();
  });
});

describe('Buttons of the cards of the queue detail page (feature 210)', () => {
  it('the scheduling areas show the Add button with its text and an icon', () => {
    render(<QueueSchedulingAreas entries={[entry('a')]} entrySchedule={{}} {...baseProps()} />);

    const add = screen.getByRole('button', { name: 'Add' });
    expect(add.querySelector('svg')).not.toBeNull();
  });

  it('the template card shows Save to template and Load… as text buttons', () => {
    const { container } = render(
      <QueueTemplateControls
        associatedTemplateName="Daily"
        status="Stopped"
        onSaveTemplate={jest.fn().mockResolvedValue(undefined)}
        onLoadTemplate={jest.fn()}
      />
    );

    expect(screen.getByRole('button', { name: 'Save to template' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Load…' })).toBeInTheDocument();
    expect(buttonsWithText(container)).toEqual(['Save to template', 'Load…']);
  });

  it('the game field of the settings form is a select that links the chosen game', async () => {
    (listGames as jest.Mock).mockResolvedValue([{ id: 'g1', name: 'Game' }, { id: 'g2', name: 'Other' }]);
    const onLink = jest.fn();
    render(<QueueGameControls linkedGameId="g1" linkedGameName="Game" onLink={onLink} />);

    const select = await screen.findByLabelText('Game');
    await waitFor(() => expect(within(select).getByRole('option', { name: 'Other' })).toBeInTheDocument());
    expect(select).toHaveValue('g1');
    fireEvent.change(select, { target: { value: 'g2' } });
    expect(onLink).toHaveBeenCalledWith('g2');
  });
});

describe('Audit of the running queue editor (feature 184, FR-011, SC-005; feature 210)', () => {
  const getTemplateMock = getQueueTemplate as jest.MockedFunction<typeof getQueueTemplate>;
  const listTemplatesMock = listQueueTemplates as jest.MockedFunction<typeof listQueueTemplates>;

  beforeEach(() => {
    jest.resetAllMocks();
    getTemplateMock.mockResolvedValue({
      id: 't1', name: 'Daily Farm', entryCount: 1, createdAt: null, updatedAt: null,
      entries: [{ entryId: 'te1', sequenceId: 'seq-a', sequenceName: 'Alpha', stale: false, scheduleType: 'OncePerRun', timerTimeOfDay: null, timerRelativeOffset: null, enabled: true }],
    } as any);
    listTemplatesMock.mockResolvedValue([]);
  });

  it('has no text button in the entry rows, and each icon button has an accessible name and a tooltip', async () => {
    const queue = {
      id: 'q1', linkedTemplateId: 't1', linkedTemplateName: 'Daily Farm',
      entries: [{ entryId: 'r1', sequenceId: 'seq-a', sequenceName: 'Alpha', stale: false }],
    };
    render(<RunningQueueEditor queue={queue as any} sequences={sequences} />);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Edit Alpha' })).toBeInTheDocument());

    const row = screen.getByTestId('queue-entry');
    expect(buttonsWithText(row)).toEqual([]);
    const buttons = Array.from(row.querySelectorAll('button')).filter((button) => button.getAttribute('role') !== 'switch');
    expect(buttons.length).toBeGreaterThan(0);
    buttons.forEach((button) => {
      expect(button.getAttribute('aria-label') ?? '').not.toBe('');
      expect(button.getAttribute('title') ?? '').not.toBe('');
      expect(button.querySelector('svg')).not.toBeNull();
    });
  });
});
