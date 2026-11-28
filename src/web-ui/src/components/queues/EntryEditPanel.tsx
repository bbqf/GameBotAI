import React, { useState } from 'react';
import { ScheduleType } from '../../services/queueTemplates';
import { EntrySchedule, TimerMode } from './QueueEntryList';
import { areaForScheduleType, SchedulingCard } from './schedulingAreas';
import { EntrySettingsPanel, timerModeOf } from './EntrySettingsPanel';
import { StepEditorPanel } from '../steps/StepEditorPanel';
import type { ParameterBinding, ParameterDeclaration } from '../parameters/types';

export type EntryEditPanelProps = {
  /** The entry to edit. The panel copies its schedule into a draft when it opens. */
  card: SchedulingCard;
  sequenceParameters?: ParameterDeclaration[];
  disabled?: boolean;
  /** Cancel, the close icon, and Escape call this. The draft is dropped. */
  onClose: () => void;
  /** The callbacks of the owner. Apply calls them with the values of the draft, so the effect equals an inline edit. */
  onReassign: (entryId: string, scheduleType: ScheduleType) => void;
  onTimerTimeChange?: (entryId: string, timerTimeOfDay: string) => void;
  onTimerModeChange?: (entryId: string, mode: TimerMode) => void;
  onTimerRelativeOffsetChange?: (entryId: string, offset: string) => void;
  onParameterValuesChange?: (entryId: string, values: ParameterBinding[]) => void;
};

const sameValues = (a: ParameterBinding[] | undefined, b: ParameterBinding[] | undefined): boolean =>
  JSON.stringify(a ?? []) === JSON.stringify(b ?? []);

/**
 * The side panel "Edit <name>" of one entry (feature 210). The fields change a draft. Apply writes the draft through the
 * callbacks of the owner. Cancel, close, and Escape keep the entry as it was.
 */
export const EntryEditPanel: React.FC<EntryEditPanelProps> = ({
  card,
  sequenceParameters,
  disabled,
  onClose,
  onReassign,
  onTimerTimeChange,
  onTimerModeChange,
  onTimerRelativeOffsetChange,
  onParameterValuesChange,
}) => {
  const original = card.schedule;
  const [draft, setDraft] = useState<EntrySchedule>(original);
  const entryId = card.entryId;

  const patch = (change: Partial<EntrySchedule>) => setDraft((current) => ({ ...current, ...change }));

  const draftChanged =
    draft.scheduleType !== original.scheduleType ||
    timerModeOf(draft) !== timerModeOf(original) ||
    draft.timerTimeOfDay !== original.timerTimeOfDay ||
    (draft.timerRelativeOffset ?? '') !== (original.timerRelativeOffset ?? '') ||
    !sameValues(draft.parameterValues, original.parameterValues);

  const apply = () => {
    if (draft.scheduleType !== original.scheduleType) onReassign(entryId, draft.scheduleType);
    if (draft.scheduleType === 'Timer') {
      const mode = timerModeOf(draft);
      if (mode !== timerModeOf(original)) onTimerModeChange?.(entryId, mode);
      if (mode === 'relative') {
        if ((draft.timerRelativeOffset ?? '') !== (original.timerRelativeOffset ?? '') || mode !== timerModeOf(original)) {
          onTimerRelativeOffsetChange?.(entryId, draft.timerRelativeOffset ?? '');
        }
      } else if (draft.timerTimeOfDay !== original.timerTimeOfDay) {
        onTimerTimeChange?.(entryId, draft.timerTimeOfDay);
      }
    }
    if (!sameValues(draft.parameterValues, original.parameterValues)) {
      onParameterValuesChange?.(entryId, draft.parameterValues ?? []);
    }
    onClose();
  };

  return (
    <StepEditorPanel open title={`Edit ${card.label}`} draftChanged={draftChanged} disabled={disabled} onApply={apply} onCancel={onClose}>
      <EntrySettingsPanel
        entryId={entryId}
        label={card.label}
        areaId={areaForScheduleType(draft.scheduleType)}
        schedule={draft}
        disabled={disabled}
        onReassign={(_id, scheduleType) => patch({ scheduleType })}
        onTimerTimeChange={onTimerTimeChange ? (_id, timerTimeOfDay) => patch({ timerTimeOfDay }) : undefined}
        onTimerModeChange={onTimerModeChange ? (_id, timerMode) => patch({ timerMode }) : undefined}
        onTimerRelativeOffsetChange={
          onTimerRelativeOffsetChange ? (_id, timerRelativeOffset) => patch({ timerMode: 'relative', timerRelativeOffset }) : undefined
        }
        sequenceParameters={sequenceParameters}
        onParameterValuesChange={
          onParameterValuesChange ? (_id, parameterValues) => patch({ parameterValues }) : undefined
        }
      />
    </StepEditorPanel>
  );
};
