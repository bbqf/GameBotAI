import React, { useEffect, useMemo, useState } from 'react';
import { ImageSelectorDropdown } from '../images/ImageSelectorDropdown';
import { DndContext, DragEndEvent, DragOverEvent, DragStartEvent, PointerSensor, useSensor, useSensors } from '@dnd-kit/core';
import { arrayMove } from '@dnd-kit/sortable';
import { FormSection } from '../unified/FormLayout';
import { Button, ConfirmDialog, FooterBar, SidePanel } from '../ui';
import type { SearchableOption } from '../SearchableDropdown';
import type { IconName } from '../ui/icons';
import { stepMenu } from '../steps/StepRow';
import type { StepListItem } from '../steps/stepListTypes';
import { SortableSequenceStepList } from '../SortableSequenceStepList';
import { ActionTypeSelector, PrimitiveActionType } from './ActionTypeSelector';
import { TapPanel } from './TapPanel';
import { WaitForImagePanel } from './WaitForImagePanel';
import { EnsureGameRunningPanel } from './EnsureGameRunningPanel';
import { EnsureEmulatorRunningPanel } from './EnsureEmulatorRunningPanel';
import { GoToHomeScreenPanel } from './GoToHomeScreenPanel';
import { KeyInputPanel } from './KeyInputPanel';
import { SwipePanel } from './SwipePanel';
import { TextInputPanel } from './TextInputPanel';
import { VisualStepPicker } from './VisualStepPicker/VisualStepPicker';
import { ParameterDeclarationList } from '../parameters/ParameterDeclarationList';
import { buildEditorScope } from '../parameters/types';
import { dropForeignTemplateKeys, templateParameterName } from '../parameters/fieldTemplatePaths';
import type { ParameterDeclaration } from '../parameters/types';
import './CommandForm.css';

export type StepEntry = {
  id: string;
  type: 'Command' | 'PrimitiveTap' | 'WaitForImage' | 'EnsureGameRunning' | 'GoToHomeScreen' | 'KeyInput' | 'Swipe' | 'EnsureEmulatorRunning' | 'TextInput';
  targetId?: string;
  primitiveTap?: {
    detectionTarget: DetectionTargetForm;
    /** Hold duration in ms. Empty or absent gives a single tap. */
    holdMs?: string;
  };
  waitForImage?: {
    detectionTarget?: DetectionTargetForm;
    timeoutMs?: string;
  };
  keyInput?: { key: string };
  /** The text of a TextInput step (feature 192). */
  textInput?: { text: string };
  swipe?: { startX: string; startY: string; endX: string; endY: string; durationMs?: string };
  ensureEmulatorRunning?: { instanceName?: string; instanceIndex?: string; adbSerial: string };
  /** The option of an EnsureGameRunning step (feature 129). Absent means false. */
  ensureGameRunning?: { forceRestart: boolean };
  /**
   * Placeholders for step fields, keyed by dotted path (features 078, 114, 169). The editor keeps the
   * whole map when a step is saved, also keys that have no control.
   */
  fieldTemplates?: Record<string, string>;
};

export type DetectionTargetForm = {
  referenceImageId: string;
  confidence?: string;
  offsetX?: string;
  offsetY?: string;
};

export type CommandFormValue = {
  name: string;
  steps: StepEntry[];
  detection?: DetectionTargetForm;
  /**
   * Parameters this command accepts (feature 078). Declaring one makes it available in the
   * insert-parameter picker on every field, and as a bindable row on every call site.
   */
  parameters?: ParameterDeclaration[];
};

const makeId = () => (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function' ? crypto.randomUUID() : Math.random().toString(36).slice(2));

export type CommandFormProps = {
  value: CommandFormValue;
  commandOptions: SearchableOption[];
  submitting?: boolean;
  loading?: boolean;
  errors?: Record<string, string>;
  /**
   * Service messages for step fields (feature 169): step order, then field path. The editor opens
   * the first step that has a message, so the person sees the message at the field.
   */
  stepFieldErrors?: Record<number, Record<string, string>>;
  onChange: (next: CommandFormValue) => void;
  onSubmit?: () => void;
  onCancel?: () => void;
  /** Shows Delete on the left of the footer bar. Set it in edit mode only. */
  onDelete?: () => void;
  deleting?: boolean;
};

type CommandStepSummary = { id: string; label: string; description?: string };

const iconForCommandStep = (type: string): IconName =>
  type === 'PrimitiveTap' ? 'tap' : type === 'WaitForImage' ? 'image' : type === 'Command' || !EDITABLE_TYPES.has(type) ? 'play' : 'runNext';

const toStepItems = (steps: StepEntry[], commandOpts: SearchableOption[]): CommandStepSummary[] => {
  const commandMap = new Map(commandOpts.map((o) => [o.value, o] as const));
  return steps.map((step) => {
    if (step.type === 'PrimitiveTap') {
      const imageId = step.primitiveTap?.detectionTarget.referenceImageId ?? '(missing image)';
      const offsetX = step.primitiveTap?.detectionTarget.offsetX ?? '0';
      const offsetY = step.primitiveTap?.detectionTarget.offsetY ?? '0';
      const holdMs = Number(step.primitiveTap?.holdMs?.trim() || '0');
      return {
        id: step.id,
        label: `Tap: ${imageId}`,
        description: holdMs > 0 ? `Offset (${offsetX}, ${offsetY}), hold ${holdMs} ms` : `Offset (${offsetX}, ${offsetY})`,
      };
    }

    if (step.type === 'WaitForImage') {
      const imageId = step.waitForImage?.detectionTarget?.referenceImageId?.trim() || 'any image';
      const timeoutMs = step.waitForImage?.timeoutMs?.trim() || '1000';
      const confidence = step.waitForImage?.detectionTarget?.confidence?.trim();
      return {
        id: step.id,
        label: `Wait for image: ${imageId}`,
        description: confidence ? `Timeout ${timeoutMs} ms, confidence ${confidence}` : `Timeout ${timeoutMs} ms`,
      };
    }

    if (step.type === 'EnsureGameRunning') {
      return {
        id: step.id,
        label: 'Ensure game running',
        description: step.ensureGameRunning?.forceRestart
          ? 'Stops the game and starts it again'
          : 'Checks foreground app; starts game if not running',
      };
    }

    if (step.type === 'GoToHomeScreen') {
      return {
        id: step.id,
        label: 'Go to home screen',
        description: 'Presses HOME; leaves the game running in the background',
      };
    }

    if (step.type === 'EnsureEmulatorRunning') {
      const target = step.ensureEmulatorRunning?.instanceName?.trim()
        || (step.ensureEmulatorRunning?.instanceIndex?.trim() ? `index ${step.ensureEmulatorRunning.instanceIndex}` : '(instance?)');
      return {
        id: step.id,
        label: 'Ensure emulator running',
        description: `${target} · ${step.ensureEmulatorRunning?.adbSerial ?? ''}`.trim(),
      };
    }

    if (step.type === 'KeyInput') {
      return {
        id: step.id,
        label: `Key: ${step.keyInput?.key ?? ''}`,
        description: undefined,
      };
    }

    if (step.type === 'TextInput') {
      const parameter = templateParameterName(step.fieldTemplates?.['textInput.text']);
      return {
        id: step.id,
        label: parameter ? `Text: {{${parameter}}}` : `Text: ${step.textInput?.text ?? ''}`,
        description: undefined,
      };
    }

    if (step.type === 'Swipe') {
      const { startX = '0', startY = '0', endX = '0', endY = '0', durationMs } = step.swipe ?? {};
      const desc = durationMs?.trim()
        ? `(${startX},${startY}) → (${endX},${endY}), ${durationMs}ms`
        : `(${startX},${startY}) → (${endX},${endY})`;
      return { id: step.id, label: 'Swipe', description: desc };
    }

    const targetId = step.targetId ?? '';
    const match = commandMap.get(targetId);
    return {
      id: step.id,
      label: `Command: ${match?.label ?? targetId}`,
      description: match?.description,
    };
  });
};

const EDITABLE_TYPES = new Set<string>(['PrimitiveTap', 'WaitForImage', 'EnsureGameRunning', 'GoToHomeScreen', 'KeyInput', 'Swipe', 'EnsureEmulatorRunning', 'TextInput']);

export const CommandForm: React.FC<CommandFormProps> = ({
  value,
  commandOptions,
  submitting,
  loading,
  errors,
  stepFieldErrors,
  onChange,
  onSubmit,
  onCancel,
  onDelete,
  deleting,
}) => {
  const [pendingActionType, setPendingActionType] = useState<PrimitiveActionType | ''>('');
  const [editingStepId, setEditingStepId] = useState<string | null>(null);
  const [activeStepId, setActiveStepId] = useState<string | null>(null);
  const [overId, setOverId] = useState<string | null>(null);
  const [pickerOpen, setPickerOpen] = useState(false);
  const [deleteTarget, setDeleteTarget] = useState<{ id: string; title: string } | null>(null);

  // Feature 078: the names the insert-parameter picker may offer. Computed from the declarations
  // being edited rather than fetched, so it works on an unsaved draft too; the backend still has the
  // final say on save.
  const parameterScope = useMemo(() => buildEditorScope(value.parameters), [value.parameters]);

  const sensors = useSensors(useSensor(PointerSensor, { activationConstraint: { distance: 5 } }));
  const stepItems = useMemo(() => toStepItems(value.steps, commandOptions), [value.steps, commandOptions]);

  const declaredParameters = value.parameters ?? [];

  const addStep = (step: Omit<StepEntry, 'id'>) => {
    onChange({ ...value, steps: [...value.steps, { ...step, id: makeId() }] });
  };

  const updateStep = (id: string, step: Omit<StepEntry, 'id'>) => {
    const idx = value.steps.findIndex((s) => s.id === id);
    if (idx === -1) return;
    const next = [...value.steps];
    next[idx] = { ...step, id };
    onChange({ ...value, steps: next });
  };

  // Feature 169: the templates of a saved step. A panel with a control gives the whole map. A panel
  // with no control gives none, so the editor keeps the map of the step that is in edit. A key of
  // another step type is dropped (the type change rule).
  const withTemplates = (step: Omit<StepEntry, 'id'>, previous: StepEntry | undefined): Omit<StepEntry, 'id'> => {
    const source = 'fieldTemplates' in step ? step.fieldTemplates : previous?.fieldTemplates;
    const kept = dropForeignTemplateKeys(source, step.type);
    const { fieldTemplates: _ignored, ...rest } = step;
    return kept ? { ...rest, fieldTemplates: kept } : rest;
  };

  const removeStep = (itemId: string) => {
    onChange({ ...value, steps: value.steps.filter((s) => s.id !== itemId) });
  };

  const handleActionTypeChange = (next: PrimitiveActionType | '') => {
    setPendingActionType(next);
    setEditingStepId(null);
  };

  const handleEditStep = (itemId: string) => {
    const step = value.steps.find((s) => s.id === itemId);
    if (!step || !EDITABLE_TYPES.has(step.type)) return;
    setEditingStepId(step.id);
    setPendingActionType(step.type as PrimitiveActionType);
  };

  const handlePanelConfirm = (rawStep: Omit<StepEntry, 'id'>) => {
    const previous = editingStepId ? value.steps.find((s) => s.id === editingStepId) : undefined;
    const step = withTemplates(rawStep, previous);
    if (editingStepId) {
      updateStep(editingStepId, step);
    } else {
      addStep(step);
    }
    setPendingActionType('');
    setEditingStepId(null);
  };

  const handlePanelCancel = () => {
    setPendingActionType('');
    setEditingStepId(null);
  };

  const editingStep = editingStepId ? value.steps.find((s) => s.id === editingStepId) : undefined;
  const editingStepErrors = editingStepId
    ? stepFieldErrors?.[value.steps.findIndex((s) => s.id === editingStepId)]
    : undefined;

  // Feature 169: open the first step that has a service message, so the message shows at its field.
  useEffect(() => {
    if (!stepFieldErrors) return;
    const order = Object.keys(stepFieldErrors).map(Number).sort((a, b) => a - b)[0];
    const step = order === undefined ? undefined : value.steps[order];
    if (!step || !EDITABLE_TYPES.has(step.type)) return;
    setEditingStepId(step.id);
    setPendingActionType(step.type as PrimitiveActionType);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [stepFieldErrors]);

  const duplicateStepById = (itemId: string) => {
    const index = value.steps.findIndex((s) => s.id === itemId);
    if (index === -1) return;
    const copy: StepEntry = { ...JSON.parse(JSON.stringify(value.steps[index])), id: makeId() };
    const next = [...value.steps];
    next.splice(index + 1, 0, copy);
    onChange({ ...value, steps: next });
  };

  const moveStepById = (itemId: string, delta: -1 | 1) => {
    const index = value.steps.findIndex((s) => s.id === itemId);
    const target = index + delta;
    if (index === -1 || target < 0 || target >= value.steps.length) return;
    onChange({ ...value, steps: arrayMove(value.steps, index, target) });
  };

  const listItems: StepListItem[] = stepItems.map((item, index) => {
    const step = value.steps[index];
    return {
      id: item.id,
      number: String(index + 1),
      kind: 'action',
      icon: iconForCommandStep(step.type),
      title: item.label,
      detail: item.description,
      selected: editingStepId === item.id,
      editDisabled: !EDITABLE_TYPES.has(step.type),
      menu: stepMenu({
        canUp: index > 0,
        canDown: index < value.steps.length - 1,
        onUp: () => moveStepById(item.id, -1),
        onDown: () => moveStepById(item.id, 1),
        onDelete: () => setDeleteTarget({ id: item.id, title: item.label }),
      }),
      onEdit: () => handleEditStep(item.id),
      onDuplicate: () => duplicateStepById(item.id),
    };
  });

  const panelOpen = pendingActionType !== '';

  const handleDragStart = (event: DragStartEvent) => {
    setActiveStepId(event.active.id as string);
    setOverId(null);
  };

  const handleDragOver = (event: DragOverEvent) => {
    setOverId(event.over?.id as string ?? null);
  };

  const handleDragEnd = (event: DragEndEvent) => {
    const { active, over } = event;
    setActiveStepId(null);
    setOverId(null);
    if (!over || active.id === over.id) return;
    const oldIndex = value.steps.findIndex((s) => s.id === active.id);
    const newIndex = value.steps.findIndex((s) => s.id === over.id);
    if (oldIndex === -1 || newIndex === -1) return;
    onChange({ ...value, steps: arrayMove(value.steps, oldIndex, newIndex) });
  };

  const handleDragCancel = () => {
    setActiveStepId(null);
    setOverId(null);
  };

  return (
    <form
      className={`command-form${panelOpen ? ' command-form--panel-open' : ''}`}
      aria-label="Command form"
      onSubmit={(e) => {
        e.preventDefault();
        onSubmit?.();
      }}
    >
      <FormSection title="Basics" description="Primary details for the command." id="command-basics">
        <div className="field">
          <label htmlFor="command-name">Name *</label>
          <input
            id="command-name"
            value={value.name}
            onChange={(e) => onChange({ ...value, name: e.target.value })}
            aria-invalid={Boolean(errors?.name)}
            aria-describedby={errors?.name ? 'command-name-error' : undefined}
            disabled={submitting}
          />
          {errors?.name && <div id="command-name-error" className="field-error" role="alert">{errors.name}</div>}
        </div>
      </FormSection>

      {pickerOpen && (
        <VisualStepPicker
          onConfirm={(recordedSteps) => {
            const newEntries: StepEntry[] = recordedSteps.map((rs) => {
              if (rs.type === 'PrimitiveTap') {
                return {
                  id: makeId(),
                  type: 'PrimitiveTap' as const,
                  primitiveTap: {
                    detectionTarget: {
                      referenceImageId: rs.imageId,
                      offsetX: String(rs.offsetX),
                      offsetY: String(rs.offsetY),
                    },
                  },
                };
              }
              if (rs.type === 'KeyInput') {
                return { id: makeId(), type: 'KeyInput' as const, keyInput: { key: rs.key } };
              }
              return {
                id: makeId(),
                type: 'Swipe' as const,
                swipe: {
                  startX: String(rs.startX),
                  startY: String(rs.startY),
                  endX: String(rs.endX),
                  endY: String(rs.endY),
                  durationMs: String(rs.durationMs),
                },
              };
            });
            onChange({ ...value, steps: [...value.steps, ...newEntries] });
            setPickerOpen(false);
          }}
          onCancel={() => setPickerOpen(false)}
        />
      )}

      <FormSection
        title="Parameters"
        description="Values a caller supplies, so one command can serve several emulator instances."
        id="command-parameters"
      >
        <ParameterDeclarationList
          parameters={value.parameters ?? []}
          disabled={submitting || loading}
          ownerLabel="This command"
          onChange={(parameters) => onChange({ ...value, parameters })}
        />
      </FormSection>

      <FormSection title="Steps" description="Select an action type to add or edit steps." id="command-steps">
        <ActionTypeSelector
          value={pendingActionType}
          onChange={handleActionTypeChange}
          disabled={submitting || loading}
        />
        <div className="command-form__record-row">
          <Button
            variant="secondary"
            onClick={() => setPickerOpen(true)}
            disabled={submitting || loading}
          >
            Record steps…
          </Button>
        </div>

        <SidePanel open={panelOpen} title={editingStepId ? 'Edit step' : 'New step'} onClose={handlePanelCancel}>
          <div className="ui-side-panel__form-content">
            {pendingActionType === 'PrimitiveTap' && (
              <TapPanel
                key={editingStepId ?? 'new'}
                parameters={declaredParameters}
                fieldTemplates={editingStep?.fieldTemplates}
                fieldErrors={editingStepErrors}
                initialValue={
                  editingStep?.primitiveTap
                    ? { ...editingStep.primitiveTap.detectionTarget, holdMs: editingStep.primitiveTap.holdMs }
                    : undefined
                }
                onConfirm={({ holdMs, fieldTemplates, ...detectionTarget }) =>
                  handlePanelConfirm({
                    type: 'PrimitiveTap',
                    primitiveTap: { detectionTarget, holdMs },
                    fieldTemplates,
                  })
                }
                onCancel={handlePanelCancel}
                disabled={submitting}
              />
            )}

            {pendingActionType === 'WaitForImage' && (
              <WaitForImagePanel
                key={editingStepId ?? 'new'}
                parameters={declaredParameters}
                fieldTemplates={editingStep?.fieldTemplates}
                fieldErrors={editingStepErrors}
                initialValue={
                  editingStep?.waitForImage
                    ? {
                        timeoutMs: editingStep.waitForImage.timeoutMs,
                        referenceImageId: editingStep.waitForImage.detectionTarget?.referenceImageId,
                        confidence: editingStep.waitForImage.detectionTarget?.confidence,
                      }
                    : undefined
                }
                onConfirm={(wfValue) =>
                  handlePanelConfirm({
                    type: 'WaitForImage',
                    waitForImage: {
                      timeoutMs: wfValue.timeoutMs,
                      detectionTarget: wfValue.referenceImageId?.trim()
                        ? { referenceImageId: wfValue.referenceImageId, confidence: wfValue.confidence }
                        : undefined,
                    },
                    fieldTemplates: wfValue.fieldTemplates,
                  })
                }
                onCancel={handlePanelCancel}
                disabled={submitting}
              />
            )}

            {pendingActionType === 'EnsureGameRunning' && (
              <EnsureGameRunningPanel
                initialForceRestart={editingStep?.ensureGameRunning?.forceRestart ?? false}
                onConfirm={(forceRestart) =>
                  handlePanelConfirm(
                    forceRestart
                      ? { type: 'EnsureGameRunning', ensureGameRunning: { forceRestart: true } }
                      : { type: 'EnsureGameRunning' }
                  )
                }
                onCancel={handlePanelCancel}
                disabled={submitting}
              />
            )}

            {pendingActionType === 'GoToHomeScreen' && (
              <GoToHomeScreenPanel
                onConfirm={() => handlePanelConfirm({ type: 'GoToHomeScreen' })}
                onCancel={handlePanelCancel}
                disabled={submitting}
              />
            )}

            {pendingActionType === 'EnsureEmulatorRunning' && (
              <EnsureEmulatorRunningPanel
                key={editingStepId ?? 'new'}
                initialValue={editingStep?.ensureEmulatorRunning}
                parameterScope={parameterScope}
                parameters={declaredParameters}
                fieldTemplates={editingStep?.fieldTemplates}
                fieldErrors={editingStepErrors}
                onConfirm={(v) =>
                  handlePanelConfirm({
                    type: 'EnsureEmulatorRunning',
                    ensureEmulatorRunning: {
                      instanceName: v.instanceName,
                      instanceIndex: v.instanceIndex,
                      adbSerial: v.adbSerial,
                    },
                    fieldTemplates: v.fieldTemplates,
                  })
                }
                onCancel={handlePanelCancel}
                disabled={submitting}
              />
            )}

            {pendingActionType === 'KeyInput' && (
              <KeyInputPanel
                initialValue={editingStep?.keyInput}
                onConfirm={(v) => handlePanelConfirm({ type: 'KeyInput', keyInput: { key: v.key } })}
                onCancel={handlePanelCancel}
                disabled={submitting}
              />
            )}

            {pendingActionType === 'TextInput' && (
              <TextInputPanel
                key={editingStepId ?? 'new'}
                initialValue={editingStep?.textInput}
                parameters={declaredParameters}
                fieldTemplates={editingStep?.fieldTemplates}
                fieldErrors={editingStepErrors}
                onConfirm={(v) =>
                  handlePanelConfirm({
                    type: 'TextInput',
                    textInput: { text: v.text },
                    fieldTemplates: v.fieldTemplates,
                  })
                }
                onCancel={handlePanelCancel}
                disabled={submitting}
              />
            )}

            {pendingActionType === 'Swipe' && (
              <SwipePanel
                key={editingStepId ?? 'new'}
                initialValue={editingStep?.swipe}
                parameters={declaredParameters}
                fieldTemplates={editingStep?.fieldTemplates}
                fieldErrors={editingStepErrors}
                onConfirm={(v) =>
                  handlePanelConfirm({
                    type: 'Swipe',
                    swipe: { startX: v.startX, startY: v.startY, endX: v.endX, endY: v.endY, durationMs: v.durationMs },
                    fieldTemplates: v.fieldTemplates,
                  })
                }
                onCancel={handlePanelCancel}
                disabled={submitting}
              />
            )}

          </div>
        </SidePanel>

        <DndContext
          sensors={sensors}
          onDragStart={handleDragStart}
          onDragOver={handleDragOver}
          onDragEnd={handleDragEnd}
          onDragCancel={handleDragCancel}
        >
          <SortableSequenceStepList
            items={listItems}
            disabled={submitting || loading}
            emptyMessage="No steps yet. Select an action type above to add steps."
            activeId={activeStepId}
            overId={overId}
          />
        </DndContext>
        <div className="form-hint">Steps run top-to-bottom; reorder to change execution order before saving.</div>
        {errors?.steps && <div className="field-error" role="alert">{errors.steps}</div>}
      </FormSection>

      <FormSection title="Detection" description="Optional detection target used for coordinate resolution." id="command-detection">
        <div className="field">
          <ImageSelectorDropdown
            id="command-detection-reference"
            label="Reference image ID"
            value={value.detection?.referenceImageId ?? ''}
            onChange={(id) => onChange({ ...value, detection: { ...(value.detection ?? {}), referenceImageId: id } })}
            disabled={submitting}
          />
          <div className="form-hint">Use an existing captured image ID; leave blank to skip detection.</div>
        </div>
        <div className="field grid-3">
          <div>
            <label htmlFor="command-detection-confidence">Confidence (0-1)</label>
            <input
              id="command-detection-confidence"
              type="number"
              step="0.01"
              min="0"
              max="1"
              value={value.detection?.confidence ?? ''}
              onChange={(e) => onChange({ ...value, detection: { referenceImageId: '', ...(value.detection ?? {}), confidence: e.target.value } })}
              disabled={submitting}
            />
            <div className="form-hint">Lower values accept looser matches; 0.8 is a typical start.</div>
          </div>
          <div>
            <label htmlFor="command-detection-offset-x">Offset X</label>
            <input
              id="command-detection-offset-x"
              type="number"
              value={value.detection?.offsetX ?? ''}
              onChange={(e) => onChange({ ...value, detection: { referenceImageId: '', ...(value.detection ?? {}), offsetX: e.target.value } })}
              disabled={submitting}
            />
            <div className="form-hint">Pixels to move right from the detected point (negative to move left).</div>
          </div>
          <div>
            <label htmlFor="command-detection-offset-y">Offset Y</label>
            <input
              id="command-detection-offset-y"
              type="number"
              value={value.detection?.offsetY ?? ''}
              onChange={(e) => onChange({ ...value, detection: { referenceImageId: '', ...(value.detection ?? {}), offsetY: e.target.value } })}
              disabled={submitting}
            />
            <div className="form-hint">Pixels to move down from the detected point (negative to move up).</div>
          </div>
        </div>
        {errors?.detection && <div className="field-error" role="alert">{errors.detection}</div>}
      </FormSection>

      {errors?.form && <div className="field-error" role="alert" data-testid="command-form-summary">{errors.form}</div>}

      <FooterBar
        left={(
          <>
            {onDelete && (
              <Button variant="danger-outline" onClick={onDelete} disabled={submitting || deleting}>Delete</Button>
            )}
            {loading && <span className="form-hint">Loading…</span>}
          </>
        )}
        right={(
          <>
            {onCancel && <Button variant="secondary" onClick={onCancel} disabled={submitting}>Cancel</Button>}
            <Button type="submit" variant="primary" disabled={submitting}>Save</Button>
          </>
        )}
      />
      <ConfirmDialog
        open={deleteTarget !== null}
        title={`Delete ${deleteTarget?.title ?? ''}?`}
        message="The step goes away from this form. Save to keep the change."
        confirmText="Delete"
        danger
        onConfirm={() => {
          if (deleteTarget) removeStep(deleteTarget.id);
          setDeleteTarget(null);
        }}
        onCancel={() => setDeleteTarget(null)}
      />
    </form>
  );
};
