import React from 'react';
import { fireEvent, render, screen, within } from '@testing-library/react';
import { QueueSchedulingAreas } from '../QueueSchedulingAreas';
import { EntrySchedule } from '../QueueEntryList';
import { QueueEntryDto } from '../../../services/queues';
import { SequenceDto } from '../../../services/sequences';

/**
 * Feature 078: the per-entry parameter binding form.
 *
 * The form and its card existed and were unit-tested in isolation, but SchedulingArea never accepted
 * or forwarded the two props that reveal them, so the panel was unreachable in the running app — the
 * declarations never travelled from the sequence list down to the card. These tests exercise the
 * whole chain from QueueSchedulingAreas down, which is where the break was.
 */
const sequences = [
  {
    id: 'seq-pit',
    name: 'PNS Pit Ensure Mining',
    steps: [],
    parameters: [
      { name: 'sectionRowY', type: 'number', default: '569', required: false, description: 'Y of the Enter Field row.' },
    ],
  },
  { id: 'seq-plain', name: 'Plain', steps: [] },
] as unknown as SequenceDto[];

const entries: QueueEntryDto[] = [
  { entryId: 'e1', sequenceId: 'seq-pit', sequenceName: 'PNS Pit Ensure Mining', stale: false },
  { entryId: 'e2', sequenceId: 'seq-plain', sequenceName: 'Plain', stale: false },
];

const entrySchedule: Record<string, EntrySchedule> = {
  e1: { scheduleType: 'OncePerRun', timerTimeOfDay: '' },
  e2: { scheduleType: 'OncePerRun', timerTimeOfDay: '' },
};

const baseProps = () => ({
  sequences,
  onAdd: jest.fn(),
  onRemove: jest.fn(),
  onReorderAndReassign: jest.fn(),
});

const renderAreas = (over: Record<string, unknown> = {}) =>
  render(
    <QueueSchedulingAreas
      entries={entries}
      entrySchedule={entrySchedule}
      {...baseProps()}
      onParameterValuesChange={jest.fn()}
      {...over}
    />,
  );

describe('QueueSchedulingAreas per-entry parameters', () => {
  it('offers the side panel on each entry, with the Parameters part, once a change handler is supplied', () => {
    renderAreas();
    fireEvent.click(screen.getByRole('button', { name: 'Edit PNS Pit Ensure Mining' }));
    expect(screen.getByLabelText('Parameter values')).toBeInTheDocument();
  });

  it('omits the Parameters part entirely when no handler is supplied', () => {
    // Guards the opposite direction: a caller that does not persist values must not offer the UI.
    renderAreas({ onParameterValuesChange: undefined });
    fireEvent.click(screen.getByRole('button', { name: 'Edit PNS Pit Ensure Mining' }));
    expect(screen.queryByLabelText('Parameter values')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Add a value' })).not.toBeInTheDocument();
  });

  it("shows the referenced sequence's declarations, which is what used to never arrive", () => {
    renderAreas();
    fireEvent.click(screen.getByRole('button', { name: 'Edit PNS Pit Ensure Mining' }));
    expect(screen.getByText('sectionRowY')).toBeInTheDocument();
  });

  it('reports a supplied value for the entry it was entered on', () => {
    const onParameterValuesChange = jest.fn();
    renderAreas({ onParameterValuesChange });

    fireEvent.click(screen.getByRole('button', { name: 'Edit PNS Pit Ensure Mining' }));
    const scope = within(screen.getByRole('dialog', { name: 'Edit PNS Pit Ensure Mining' }));

    // Every row starts on "inherit" with its value disabled, so the common case is zero clicks;
    // supplying a value means opting out of inheritance first.
    expect(scope.getByLabelText('Value for sectionRowY')).toBeDisabled();
    fireEvent.click(scope.getByLabelText('Use default sectionRowY'));
    fireEvent.change(scope.getByLabelText('Value for sectionRowY'), { target: { value: '631' } });

    // The side panel writes a draft. Apply sends the values to the owner (feature 210).
    expect(onParameterValuesChange).not.toHaveBeenCalled();
    fireEvent.click(scope.getByRole('button', { name: 'Apply' }));

    expect(onParameterValuesChange).toHaveBeenCalledWith(
      'e1',
      expect.arrayContaining([expect.objectContaining({ name: 'sectionRowY', value: '631' })]),
    );
  });

  it('still offers ad-hoc values for a sequence that declares nothing, through Add a value', () => {
    // FR-012a: an ad-hoc name on an entry reaches a command at any depth, so an undeclared
    // sequence must not lose this function (feature 185, rule D-05).
    renderAreas();
    fireEvent.click(screen.getByRole('button', { name: 'Edit Plain' }));
    expect(screen.queryByLabelText('Parameter values')).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Add a value' }));
    expect(screen.getByLabelText('New parameter value name')).toBeInTheDocument();
  });
});
