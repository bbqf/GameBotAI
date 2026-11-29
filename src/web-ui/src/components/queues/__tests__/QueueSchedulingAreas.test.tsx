import React from 'react';
import { fireEvent, render, screen, within } from '@testing-library/react';
import { QueueSchedulingAreas } from '../QueueSchedulingAreas';
import { EntrySchedule } from '../QueueEntryList';
import { QueueEntryDto } from '../../../services/queues';
import { SequenceDto } from '../../../services/sequences';

const sequences = [
  { id: 'seq-a', name: 'Alpha', steps: [] },
  { id: 'seq-b', name: 'Bravo', steps: [] },
] as unknown as SequenceDto[];

const entry = (entryId: string, over: Partial<QueueEntryDto> = {}): QueueEntryDto => ({
  entryId,
  sequenceId: `seq-${entryId}`,
  sequenceName: entryId.toUpperCase(),
  stale: false,
  ...over,
});

const baseProps = () => ({
  sequences,
  onAdd: jest.fn(),
  onRemove: jest.fn(),
  onReorderAndReassign: jest.fn(),
  onTimerTimeChange: jest.fn(),
  onTimerModeChange: jest.fn(),
  onTimerRelativeOffsetChange: jest.fn(),
});

const AREA_LABELS = ['Start of execution', 'Before each run', 'Once per run', 'Scheduled', 'After every step'];

describe('QueueSchedulingAreas', () => {
  it('C1: renders exactly five labeled areas', () => {
    render(<QueueSchedulingAreas entries={[]} entrySchedule={{}} {...baseProps()} />);
    for (const label of AREA_LABELS) {
      expect(screen.getByRole('region', { name: label })).toBeInTheDocument();
    }
  });

  it('C2: places each entry in the area matching its scheduleType (default OncePerRun)', () => {
    const entries = [entry('a'), entry('b'), entry('c'), entry('d'), entry('e')];
    const entrySchedule: Record<string, EntrySchedule> = {
      a: { scheduleType: 'AtQueueStart', timerTimeOfDay: '' },
      b: { scheduleType: 'OncePerRun', timerTimeOfDay: '' },
      c: { scheduleType: 'Timer', timerTimeOfDay: '15:30' },
      d: { scheduleType: 'EveryStep', timerTimeOfDay: '' },
      // e has no schedule → defaults to OncePerRun
    };
    render(<QueueSchedulingAreas entries={entries} entrySchedule={entrySchedule} {...baseProps()} />);

    expect(within(screen.getByRole('region', { name: 'Start of execution' })).getByText('A')).toBeInTheDocument();
    const oncePerRun = screen.getByRole('region', { name: 'Once per run' });
    expect(within(oncePerRun).getByText('B')).toBeInTheDocument();
    expect(within(oncePerRun).getByText('E')).toBeInTheDocument();
    expect(within(screen.getByRole('region', { name: 'Scheduled' })).getByText('C')).toBeInTheDocument();
    expect(within(screen.getByRole('region', { name: 'After every step' })).getByText('D')).toBeInTheDocument();
  });

  it('C2b: places a BeforeEachRun entry in the Before each run area with its detail text (feature 095)', () => {
    const entries = [entry('a'), entry('b')];
    const entrySchedule: Record<string, EntrySchedule> = {
      a: { scheduleType: 'BeforeEachRun', timerTimeOfDay: '' },
      b: { scheduleType: 'OncePerRun', timerTimeOfDay: '' },
    };
    render(<QueueSchedulingAreas entries={entries} entrySchedule={entrySchedule} {...baseProps()} />);

    const before = screen.getByRole('region', { name: 'Before each run' });
    expect(within(before).getByText('A')).toBeInTheDocument();
    expect(within(before).getByTestId('schedule-summary')).toHaveTextContent('Before each run');
    expect(within(before).queryByText('B')).not.toBeInTheDocument();
  });

  it('C3: lays out the areas as titled sections of one Sequences card, in the canonical order', () => {
    const { container } = render(<QueueSchedulingAreas entries={[]} entrySchedule={{}} {...baseProps()} />);
    expect(screen.getByRole('region', { name: 'Sequences' })).toBeInTheDocument();
    const order = Array.from(container.querySelectorAll('[data-area]')).map((el) => el.getAttribute('data-area'));
    expect(order).toEqual(['startOfExecution', 'beforeEachRun', 'oncePerRun', 'scheduled', 'afterEveryStep']);
  });

  it('C4: an empty area still shows its label and an empty-state hint', () => {
    render(<QueueSchedulingAreas entries={[]} entrySchedule={{}} {...baseProps()} />);
    const scheduled = screen.getByRole('region', { name: 'Scheduled' });
    expect(within(scheduled).getByText('Drop a sequence here.')).toBeInTheDocument();
  });

  it('C5: shows the detail line consistent with the group; the stale mark stays', () => {
    const entries = [entry('a', { stale: true }), entry('b'), entry('c'), entry('d')];
    const entrySchedule: Record<string, EntrySchedule> = {
      a: { scheduleType: 'AtQueueStart', timerTimeOfDay: '' },
      b: { scheduleType: 'OncePerRun', timerTimeOfDay: '' },
      c: { scheduleType: 'Timer', timerTimeOfDay: '15:30' },
      d: { scheduleType: 'EveryStep', timerTimeOfDay: '' },
    };
    render(<QueueSchedulingAreas entries={entries} entrySchedule={entrySchedule} {...baseProps()} />);

    const detailOf = (area: string) => within(screen.getByRole('region', { name: area })).getByTestId('schedule-summary');
    expect(detailOf('Start of execution')).toHaveTextContent('At queue start · stale');
    expect(detailOf('Once per run')).toHaveTextContent('Once each run');
    expect(detailOf('Scheduled')).toHaveTextContent('Daily at 15:30');
    expect(detailOf('After every step')).toHaveTextContent('Every step');
    // There is no badge any more.
    expect(screen.queryByLabelText('At Queue Start')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Timer')).not.toBeInTheDocument();
  });

  it('C5b: a disabled entry renders an off switch, the Off text, and the disabled style (077)', () => {
    const entries = [entry('a'), entry('b')];
    const entrySchedule: Record<string, EntrySchedule> = {
      a: { scheduleType: 'OncePerRun', timerTimeOfDay: '', enabled: false },
      b: { scheduleType: 'OncePerRun', timerTimeOfDay: '', enabled: true },
    };
    const { container } = render(
      <QueueSchedulingAreas entries={entries} entrySchedule={entrySchedule} {...baseProps()} onToggleEnabled={jest.fn()} />
    );

    // A is off: switch off (labeled "Enable A"), the Off text present, disabled style applied.
    const enableA = screen.getByRole('switch', { name: 'Enable A' });
    expect(enableA).toHaveAttribute('aria-checked', 'false');
    expect(screen.getAllByTestId('schedule-summary')[0]).toHaveTextContent('Off');
    expect(container.querySelector('.queue-entry-row--off')).toBeInTheDocument();
    // B is on: switch on (labeled "Disable B").
    const disableB = screen.getByRole('switch', { name: 'Disable B' });
    expect(disableB).toHaveAttribute('aria-checked', 'true');
  });

  it('C5c: toggling the switch calls onToggleEnabled with the entry id and the new state (077)', () => {
    const entries = [entry('b')];
    const entrySchedule: Record<string, EntrySchedule> = {
      b: { scheduleType: 'OncePerRun', timerTimeOfDay: '', enabled: true },
    };
    const onToggleEnabled = jest.fn();
    render(
      <QueueSchedulingAreas entries={entries} entrySchedule={entrySchedule} {...baseProps()} onToggleEnabled={onToggleEnabled} />
    );

    fireEvent.click(screen.getByRole('switch', { name: 'Disable B' }));
    expect(onToggleEnabled).toHaveBeenCalledWith('b', false);
  });

  it('C6: only the Scheduled area exposes timer controls', () => {
    const entries = [entry('c'), entry('b')];
    const entrySchedule: Record<string, EntrySchedule> = {
      c: { scheduleType: 'Timer', timerTimeOfDay: '15:30', timerMode: 'timeOfDay' },
      b: { scheduleType: 'OncePerRun', timerTimeOfDay: '' },
    };
    render(<QueueSchedulingAreas entries={entries} entrySchedule={entrySchedule} {...baseProps()} />);
    fireEvent.click(screen.getByRole('button', { name: 'Edit C' }));
    expect(screen.getByLabelText('Timer mode for C')).toBeInTheDocument();
    expect(screen.getByLabelText('Timer time for C')).toBeInTheDocument();
    fireEvent.click(within(screen.getByRole('dialog', { name: 'Edit C' })).getByRole('button', { name: 'Cancel' }));

    // The OncePerRun card has no timer controls.
    fireEvent.click(screen.getByRole('button', { name: 'Edit B' }));
    expect(screen.queryByLabelText('Timer mode for B')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Timer time for B')).not.toBeInTheDocument();
  });

  it('C7: when disabled, grouping renders but controls are disabled', () => {
    const entries = [entry('b')];
    const entrySchedule: Record<string, EntrySchedule> = {
      b: { scheduleType: 'OncePerRun', timerTimeOfDay: '' },
    };
    render(<QueueSchedulingAreas entries={entries} entrySchedule={entrySchedule} disabled {...baseProps()} />);

    expect(within(screen.getByRole('region', { name: 'Once per run' })).getByText('B')).toBeInTheDocument();
    // The controls follow the disabled state.
    expect(screen.getByRole('button', { name: 'Edit B' })).toBeDisabled();
    expect(screen.getByRole('switch', { name: 'Disable B' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'More actions for B' })).toBeInTheDocument();
  });

  it('reassigns via the schedule selector of the side panel (non-drag path)', () => {
    const props = baseProps();
    const entries = [entry('b')];
    const entrySchedule: Record<string, EntrySchedule> = {
      b: { scheduleType: 'OncePerRun', timerTimeOfDay: '' },
    };
    render(<QueueSchedulingAreas entries={entries} entrySchedule={entrySchedule} {...props} />);

    fireEvent.click(screen.getByRole('button', { name: 'Edit B' }));
    fireEvent.change(screen.getByLabelText('Schedule type for B'), { target: { value: 'EveryStep' } });
    // The side panel changes a draft. Apply calls the owner.
    expect(props.onReorderAndReassign).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole('button', { name: 'Apply' }));
    expect(props.onReorderAndReassign).toHaveBeenCalledTimes(1);
    const next = props.onReorderAndReassign.mock.calls[0][0];
    expect(next.schedule.b.scheduleType).toBe('EveryStep');
  });

  it('adds a sequence through the Add control', () => {
    const props = baseProps();
    render(<QueueSchedulingAreas entries={[]} entrySchedule={{}} {...props} />);
    fireEvent.change(screen.getByLabelText('Add sequence'), { target: { value: 'seq-b' } });
    fireEvent.click(screen.getByRole('button', { name: 'Add' }));
    expect(props.onAdd).toHaveBeenCalledWith('seq-b');
  });
});
