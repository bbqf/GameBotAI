import React from 'react';
import { fireEvent, render, screen, within } from '@testing-library/react';
import { QueueSchedulingAreas } from '../QueueSchedulingAreas';
import { EntrySchedule } from '../QueueEntryList';
import { QueueEntryDto } from '../../../services/queues';
import { SequenceDto } from '../../../services/sequences';

const sequences = [
  { id: 's1', name: 'Alpha', steps: [] },
  { id: 's2', name: 'Beta', steps: [] },
] as unknown as SequenceDto[];

const entries: QueueEntryDto[] = [
  { entryId: 'e1', sequenceId: 's1', sequenceName: 'Alpha', stale: false },
  { entryId: 'e2', sequenceId: 's2', sequenceName: 'Beta', stale: false },
];

type Props = React.ComponentProps<typeof QueueSchedulingAreas>;

/** An owner like the page: it keeps the schedule map and the entry list, and it applies the callbacks. */
const Harness: React.FC<{ spy?: jest.Mock }> = ({ spy }) => {
  const [list, setList] = React.useState(entries);
  const [schedule, setSchedule] = React.useState<Record<string, EntrySchedule>>({
    e1: { scheduleType: 'OncePerRun', timerTimeOfDay: '' },
    e2: { scheduleType: 'OncePerRun', timerTimeOfDay: '' },
  });
  const props: Props = {
    entries: list,
    sequences,
    entrySchedule: schedule,
    onAdd: jest.fn(),
    onRemove: (id) => {
      setList((cur) => cur.filter((e) => e.entryId !== id));
      spy?.(id);
    },
    onReorderAndReassign: (next) => {
      setSchedule(next.schedule);
      setList((cur) => next.orderedEntryIds.map((id) => cur.find((e) => e.entryId === id) as QueueEntryDto));
    },
    onParameterValuesChange: (id, values) => setSchedule((prev) => ({ ...prev, [id]: { ...prev[id], parameterValues: values } })),
    onTimerModeChange: (id, mode) => setSchedule((prev) => ({ ...prev, [id]: { ...prev[id], timerMode: mode } })),
    onTimerTimeChange: (id, time) => setSchedule((prev) => ({ ...prev, [id]: { ...prev[id], timerTimeOfDay: time } })),
    onTimerRelativeOffsetChange: (id, offset) =>
      setSchedule((prev) => ({ ...prev, [id]: { ...prev[id], timerMode: 'relative', timerRelativeOffset: offset } })),
  };
  return <QueueSchedulingAreas {...props} />;
};

const panel = () => screen.getByRole('dialog', { name: 'Edit Alpha' });

describe('QueueSchedulingAreas entry side panel (feature 210)', () => {
  it('shows the five groups in order, with the drop zone text in an empty group', () => {
    render(<Harness />);

    const titles = screen.getAllByRole('heading', { level: 4 }).map((h) => h.textContent);
    expect(titles).toEqual(['Start of execution', 'Before each run', 'Once per run', 'Scheduled', 'After every step']);
    expect(screen.getAllByText('Drop a sequence here.')).toHaveLength(4);
  });

  it('starts with no panel', () => {
    render(<Harness />);

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('opens the panel "Edit <name>" with Cancel and Apply, and selects the row', () => {
    render(<Harness />);

    fireEvent.click(screen.getByRole('button', { name: 'Edit Alpha' }));

    const dialog = panel();
    expect(within(dialog).getByLabelText('Schedule type for Alpha')).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Cancel' })).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Apply' })).toBeInTheDocument();
    expect(screen.getAllByTestId('queue-entry')[0]).toHaveClass('queue-entry-row--selected');
  });

  it('moves the entry to Scheduled when Apply writes a timer, and closes the panel', () => {
    render(<Harness />);
    fireEvent.click(screen.getByRole('button', { name: 'Edit Alpha' }));

    fireEvent.change(within(panel()).getByLabelText('Schedule type for Alpha'), { target: { value: 'Timer' } });
    fireEvent.change(within(panel()).getByLabelText('Timer time for Alpha'), { target: { value: '14:00' } });
    // Nothing changes before Apply.
    expect(within(screen.getByLabelText('Once per run')).getByTitle('Alpha')).toBeInTheDocument();

    fireEvent.click(within(panel()).getByRole('button', { name: 'Apply' }));

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    const scheduled = screen.getByLabelText('Scheduled');
    expect(within(scheduled).getByTitle('Alpha')).toBeInTheDocument();
    expect(within(scheduled).getByTestId('schedule-summary')).toHaveTextContent('Daily at 14:00');
  });

  it('keeps the entry when Cancel, the close button, or Escape drops the draft', () => {
    render(<Harness />);

    fireEvent.click(screen.getByRole('button', { name: 'Edit Alpha' }));
    fireEvent.change(within(panel()).getByLabelText('Schedule type for Alpha'), { target: { value: 'Timer' } });
    fireEvent.click(within(panel()).getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(within(screen.getByLabelText('Once per run')).getByTitle('Alpha')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Edit Alpha' }));
    fireEvent.change(within(panel()).getByLabelText('Schedule type for Alpha'), { target: { value: 'Timer' } });
    fireEvent.click(within(panel()).getByRole('button', { name: 'Close' }));
    expect(within(screen.getByLabelText('Once per run')).getByTitle('Alpha')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Edit Alpha' }));
    fireEvent.change(within(panel()).getByLabelText('Schedule type for Alpha'), { target: { value: 'Timer' } });
    fireEvent.keyDown(panel(), { key: 'Escape' });
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(within(screen.getByLabelText('Once per run')).getByTitle('Alpha')).toBeInTheDocument();
  });

  it('shows the timer fields from the draft before Apply, and the relative fields in the relative mode', () => {
    render(<Harness />);
    fireEvent.click(screen.getByRole('button', { name: 'Edit Alpha' }));

    fireEvent.change(within(panel()).getByLabelText('Schedule type for Alpha'), { target: { value: 'Timer' } });
    expect(within(panel()).getByLabelText('Timer mode for Alpha')).toBeInTheDocument();
    fireEvent.change(within(panel()).getByLabelText('Timer mode for Alpha'), { target: { value: 'relative' } });
    expect(within(panel()).getByLabelText('Offset minutes for Alpha')).toBeInTheDocument();
  });

  it('asks before it removes an entry, and removes it on confirm', () => {
    const spy = jest.fn();
    render(<Harness spy={spy} />);

    fireEvent.click(screen.getAllByRole('button', { name: 'More actions for Alpha' })[0]);
    fireEvent.click(screen.getByRole('menuitem', { name: 'Remove' }));

    const dialog = screen.getByRole('dialog', { name: 'Remove Alpha from this queue?' });
    expect(spy).not.toHaveBeenCalled();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Remove' }));

    expect(spy).toHaveBeenCalledWith('e1');
    expect(screen.queryByTitle('Alpha')).not.toBeInTheDocument();
  });

  it('keeps the entry when the removal is cancelled', () => {
    const spy = jest.fn();
    render(<Harness spy={spy} />);

    fireEvent.click(screen.getAllByRole('button', { name: 'More actions for Alpha' })[0]);
    fireEvent.click(screen.getByRole('menuitem', { name: 'Remove' }));
    fireEvent.click(within(screen.getByRole('dialog', { name: 'Remove Alpha from this queue?' })).getByRole('button', { name: 'Cancel' }));

    expect(spy).not.toHaveBeenCalled();
    expect(screen.getByTitle('Alpha')).toBeInTheDocument();
  });

  it('moves an entry with the menu item "Move to <group>"', () => {
    render(<Harness />);

    fireEvent.click(screen.getAllByRole('button', { name: 'More actions for Alpha' })[0]);
    fireEvent.click(screen.getByRole('menuitem', { name: 'Move to After every step' }));

    expect(within(screen.getByLabelText('After every step')).getByTitle('Alpha')).toBeInTheDocument();
  });

  it('closes the panel of an entry that is removed', () => {
    render(<Harness />);
    fireEvent.click(screen.getByRole('button', { name: 'Edit Alpha' }));
    expect(screen.getByRole('dialog', { name: 'Edit Alpha' })).toBeInTheDocument();

    // Remove the entry with the menu while the panel is open.
    fireEvent.click(screen.getAllByRole('button', { name: 'More actions for Alpha' })[0]);
    fireEvent.click(screen.getByRole('menuitem', { name: 'Remove' }));
    fireEvent.click(within(screen.getByRole('dialog', { name: 'Remove Alpha from this queue?' })).getByRole('button', { name: 'Remove' }));

    expect(screen.queryByRole('dialog', { name: 'Edit Alpha' })).not.toBeInTheDocument();
  });
});
