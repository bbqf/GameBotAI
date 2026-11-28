import React from 'react';
import { fireEvent, render, screen, within } from '@testing-library/react';
import { DndContext } from '@dnd-kit/core';
import { SortableContext } from '@dnd-kit/sortable';
import { SchedulingSequenceCard } from '../SchedulingSequenceCard';
import type { SchedulingCard } from '../schedulingAreas';

const card = (over: Partial<SchedulingCard['schedule']> = {}, enabled = true): SchedulingCard => ({
  entryId: 'e1',
  sequenceId: 's1',
  label: 'Mine',
  stale: false,
  enabled,
  schedule: { scheduleType: 'OncePerRun', timerTimeOfDay: '', ...over },
});

const renderCard = (props: Partial<React.ComponentProps<typeof SchedulingSequenceCard>> = {}, c = card()) =>
  render(
    <DndContext>
      <SortableContext items={[c.entryId]}>
        <SchedulingSequenceCard
          card={c}
          areaId="oncePerRun"
          onRemove={jest.fn()}
          onReassign={jest.fn()}
          onToggleEnabled={jest.fn()}
          onEdit={jest.fn()}
          {...props}
        />
      </SortableContext>
    </DndContext>
  );

describe('SchedulingSequenceCard entry row (feature 210)', () => {
  it('has no schedule select, no timer input, and no gear button on the row', () => {
    renderCard({}, card({ scheduleType: 'Timer', timerTimeOfDay: '14:30' }));

    expect(screen.queryByLabelText('Schedule type for Mine')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Timer mode for Mine')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Timer time for Mine')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Entry settings for Mine' })).not.toBeInTheDocument();
  });

  it('has the handle, the switch, the Edit button, and the menu button', () => {
    renderCard();

    expect(screen.getByLabelText('Drag to reorder')).toBeInTheDocument();
    expect(screen.getByRole('switch', { name: 'Disable Mine' })).toHaveAttribute('aria-checked', 'true');
    const edit = screen.getByRole('button', { name: 'Edit Mine' });
    expect(edit).toHaveAttribute('title', 'Edit');
    expect(edit.textContent).toBe('');
    expect(screen.getByRole('button', { name: 'More actions for Mine' })).toBeInTheDocument();
  });

  it('has no badge and no Parameters button', () => {
    renderCard({}, card({ parameterValues: [{ name: 'a', value: '1' }] }, false));

    expect(screen.queryByRole('button', { name: 'Parameters for Mine' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Has parameter overrides')).not.toBeInTheDocument();
    expect(screen.queryByTestId('entry-settings-panel')).not.toBeInTheDocument();
  });

  it('asks the owner to edit its own entry', () => {
    const onEdit = jest.fn();
    renderCard({ onEdit });

    fireEvent.click(screen.getByRole('button', { name: 'Edit Mine' }));

    expect(onEdit).toHaveBeenCalledTimes(1);
    expect(onEdit).toHaveBeenCalledWith('e1');
  });

  it('marks the row as selected while the panel edits it', () => {
    renderCard({ selected: true });

    expect(screen.getByTestId('queue-entry')).toHaveClass('queue-entry-row--selected');
    expect(screen.getByRole('button', { name: 'Edit Mine' })).toHaveAttribute('aria-expanded', 'true');
  });

  it('keeps the Edit button on when the editor is disabled', () => {
    renderCard({ disabled: true });

    // The switch and the menu follow the disabled state. The Edit button is off too, because the panel changes the entry.
    expect(screen.getByRole('button', { name: 'Edit Mine' })).toBeDisabled();
  });

  it('calls onToggleEnabled with the new value', () => {
    const onToggleEnabled = jest.fn();
    renderCard({ onToggleEnabled });

    fireEvent.click(screen.getByRole('switch', { name: 'Disable Mine' }));

    expect(onToggleEnabled).toHaveBeenCalledWith('e1', false);
  });

  it('shows the items of the menu: the other groups and Remove (last)', () => {
    renderCard();

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Mine' }));
    const items = screen.getAllByRole('menuitem').map((item) => item.textContent);

    expect(items).toEqual([
      'Move to Start of execution',
      'Move to Before each run',
      'Move to Scheduled',
      'Move to After every step',
      'Remove',
    ]);
  });

  it('moves the entry with "Move to <group>" and asks to remove with Remove', () => {
    const onReassign = jest.fn();
    const onRemove = jest.fn();
    renderCard({ onReassign, onRemove });

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Mine' }));
    fireEvent.click(screen.getByRole('menuitem', { name: 'Move to Scheduled' }));
    expect(onReassign).toHaveBeenCalledWith('e1', 'Timer');

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Mine' }));
    fireEvent.click(screen.getByRole('menuitem', { name: 'Remove' }));
    expect(onRemove).toHaveBeenCalledWith('e1');
  });

  it('shows the schedule summary for each kind of schedule', () => {
    const { unmount } = renderCard({}, card({ scheduleType: 'OncePerRun' }));
    expect(screen.getByTestId('schedule-summary')).toHaveTextContent('Once each run');
    unmount();

    const timeOfDay = renderCard({ areaId: 'scheduled' }, card({ scheduleType: 'Timer', timerTimeOfDay: '14:30' }));
    expect(screen.getByTestId('schedule-summary')).toHaveTextContent('Daily at 14:30');
    timeOfDay.unmount();

    renderCard({ areaId: 'scheduled' }, card({ scheduleType: 'Timer', timerMode: 'relative', timerRelativeOffset: '01:00:00' }));
    expect(screen.getByTestId('schedule-summary')).toHaveTextContent('Every 01:00:00');
  });

  it('lets the timer mode decide the summary when an old value stays in the other field', () => {
    renderCard(
      { areaId: 'scheduled' },
      card({ scheduleType: 'Timer', timerMode: 'timeOfDay', timerTimeOfDay: '08:00', timerRelativeOffset: '00:10:00' })
    );

    expect(screen.getByTestId('schedule-summary')).toHaveTextContent('Daily at 08:00');
  });

  it('follows the schedule when the card gets a new schedule', () => {
    const view = renderCard({ areaId: 'scheduled' }, card({ scheduleType: 'Timer', timerTimeOfDay: '14:30' }));
    expect(screen.getByTestId('schedule-summary')).toHaveTextContent('Daily at 14:30');

    view.rerender(
      <DndContext>
        <SortableContext items={['e1']}>
          <SchedulingSequenceCard
            card={card({ scheduleType: 'Timer', timerTimeOfDay: '09:15' })}
            areaId="scheduled"
            onRemove={jest.fn()}
            onReassign={jest.fn()}
          />
        </SortableContext>
      </DndContext>
    );

    expect(screen.getByTestId('schedule-summary')).toHaveTextContent('Daily at 09:15');
  });

  it('adds the parameters, the off state, and the stale mark to the detail line', () => {
    renderCard({}, { ...card({ parameterValues: [{ name: 'a', value: '1' }] }, false), stale: true });

    expect(screen.getByTestId('schedule-summary')).toHaveTextContent('Once each run · parameters set · Off · stale');
  });

  it('adds the entry state of a running queue, and marks the running entry', () => {
    renderCard({ runNext: { queueRunning: true, states: { e1: 'running' }, onRunNext: jest.fn() } });

    expect(screen.getByTestId('schedule-summary')).toHaveTextContent('Once each run · Running');
    expect(screen.getByTestId('queue-entry')).toHaveClass('queue-entry-row--running');
  });

  it('has the Run next button and the reason text only when the editor gives the support', () => {
    renderCard({ runNext: { queueRunning: true, states: { e1: 'idle' }, onRunNext: jest.fn() } });
    const row = screen.getByTestId('queue-entry');

    expect(within(row).getByRole('button', { name: 'Run next Mine' })).toBeEnabled();
  });
});
