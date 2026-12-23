import React, { useEffect, useRef, useState } from 'react';
import { ApiError } from '../../lib/api';
import { setTemplateEntryParameters } from '../../lib/queueEntryParameters';
import { requestLeave } from '../../lib/leaveGuard';
import { useLeaveGuard } from '../../hooks/useLeaveGuard';
import { saveQueueTemplate, QueueTemplateDetail } from '../../services/queueTemplates';
import { getSequence } from '../../services/sequences';
import type { QueueDetailDto } from '../../services/queues';
import type { ConnectionState } from '../../hooks/useConnectionState';
import { ParameterBindingForm } from '../parameters/ParameterBindingForm';
import { Button, ConfirmDialog, FooterBar } from '../ui';
import type { ParameterBinding, ParameterDeclaration } from '../parameters/types';
import { scheduleSummary } from './scheduleSummary';
import './PhoneEntryPage.css';

export type PhoneEntryPageProps = {
  detail: QueueDetailDto;
  /** The template of the queue. Null when no template is linked or it did not load. */
  template: QueueTemplateDetail | null;
  entryId: string;
  connectionState?: ConnectionState;
  /** Go back to the queue detail. */
  onBack: () => void;
  /** Called with the template that the server returned after a save. */
  onSaved: (template: QueueTemplateDetail) => void;
};

type DeclarationsState = 'loading' | 'loaded' | 'failed';

const errorText = (err: unknown): string =>
  err instanceof ApiError || err instanceof Error ? err.message : 'The request failed.';

/** A stable form of a binding list, so that the page can tell whether the draft differs from the saved values. */
const normalize = (bindings: ParameterBinding[]): string =>
  JSON.stringify(bindings.map((b) => ({ name: b.name, value: b.value ?? null, values: b.values ?? null })));

const sameBindings = (a: ParameterBinding[], b: ParameterBinding[]): boolean => normalize(a) === normalize(b);

/**
 * The entry page of the phone (feature 185). The app bar shows the entry name. The page shows the schedule of one template
 * entry as text in a card and the shared form for the parameter values of the entry in a second card. The footer has
 * Cancel and Save. Save writes the values to the linked template.
 */
export const PhoneEntryPage: React.FC<PhoneEntryPageProps> = ({
  template,
  entryId,
  connectionState = 'online',
  onBack,
  onSaved
}) => {
  const entryIndex = template ? template.entries.findIndex((e) => e.entryId === entryId) : -1;
  const entry = template && entryIndex >= 0 ? template.entries[entryIndex] : null;
  const sequenceId = entry?.sequenceId ?? null;

  const [declarations, setDeclarations] = useState<ParameterDeclaration[]>([]);
  const [declarationsState, setDeclarationsState] = useState<DeclarationsState>('loading');
  // null = the operator changed nothing. The page then shows the saved values, so a new template read can replace them.
  const [draft, setDraft] = useState<ParameterBinding[] | null>(null);
  const [adHocShown, setAdHocShown] = useState(false);
  const [saving, setSaving] = useState(false);
  const [savedNote, setSavedNote] = useState(false);
  const [saveError, setSaveError] = useState<string | null>(null);
  const savingRef = useRef(false);
  const [leavePrompt, setLeavePrompt] = useState(false);
  // The action that met the leave guard. It runs after "Drop changes" (feature 239).
  const pendingLeave = useRef<(() => void) | null>(null);

  // One read of the sequence gives the declarations.
  useEffect(() => {
    if (!sequenceId) return undefined;
    let cancelled = false;
    setDeclarationsState('loading');
    getSequence(sequenceId)
      .then((sequence) => {
        if (cancelled) return;
        setDeclarations(sequence.parameters ?? []);
        setDeclarationsState('loaded');
      })
      .catch(() => {
        if (!cancelled) setDeclarationsState('failed');
      });
    return () => { cancelled = true; };
  }, [sequenceId]);

  // The page has unsaved edits when the draft differs from the saved values.
  const unsaved = draft !== null && !!entry && !sameBindings(draft, entry.parameterValues ?? []);

  // While there are unsaved edits, each leave asks the operator first (rule E-08).
  useLeaveGuard(unsaved, (proceed) => {
    pendingLeave.current = proceed;
    setLeavePrompt(true);
  });

  if (!entry || !template) {
    return (
      <section className="phone-entry-page" data-testid="phone-entry-page">
        <p role="alert">Entry not found</p>
      </section>
    );
  }

  const saved = entry.parameterValues ?? [];
  const values = draft ?? saved;
  const dirty = draft !== null && !sameBindings(draft, saved);
  const lost = connectionState === 'lost';
  const showForm = declarations.length > 0 || values.length > 0 || adHocShown;
  const canSave = dirty && !saving && !lost && declarationsState === 'loaded';

  const change = (next: ParameterBinding[]) => {
    setDraft(sameBindings(next, saved) ? null : next);
    setSavedNote(false);
    setSaveError(null);
  };

  /** The on-screen Back asks the guard first, like the phone back step does. */
  const requestBack = () => requestLeave(onBack);

  const keepEditing = () => {
    pendingLeave.current = null;
    setLeavePrompt(false);
  };

  const discard = () => {
    const leave = pendingLeave.current;
    pendingLeave.current = null;
    setLeavePrompt(false);
    setDraft(null);
    leave?.();
  };

  const save = async () => {
    if (!canSave || savingRef.current) return;
    savingRef.current = true;
    setSaving(true);
    setSavedNote(false);
    setSaveError(null);
    try {
      const result = await saveQueueTemplate(setTemplateEntryParameters(template, entryIndex, values));
      setDraft(null);
      setSavedNote(true);
      onSaved(result);
    } catch (err) {
      // The typed values stay. The page does not send the call again.
      setSaveError(errorText(err));
    } finally {
      savingRef.current = false;
      setSaving(false);
    }
  };

  return (
    <section className="phone-entry-page" data-testid="phone-entry-page">
      <ConfirmDialog
        open={leavePrompt}
        title="Drop your changes?"
        message="Your changes to this entry are not saved."
        cancelText="Keep editing"
        confirmText="Drop changes"
        danger
        onCancel={keepEditing}
        onConfirm={discard}
      />

      <section className="ui-card-block" aria-label="Schedule">
        <h3>Schedule</h3>
        <dl className="ui-kv">
          <div className="ui-kv__row">
            <dt className="ui-kv__label">Schedule</dt>
            <dd className="ui-kv__value" data-testid="entry-schedule">{scheduleSummary(entry)}</dd>
          </div>
          <div className="ui-kv__row">
            <dt className="ui-kv__label">State</dt>
            <dd className="ui-kv__value">{entry.enabled === false ? 'Off' : 'On'}</dd>
          </div>
        </dl>
        <p className="form-hint">Use a larger screen to edit schedules.</p>
      </section>

      <section className="ui-card-block phone-entry-page__values" aria-label="Values of the entry">
        {/* The loaded form has its own heading "Parameters", so the card heading shows only while it loads or failed. */}
        {declarationsState !== 'loaded' && <h3>Parameter values</h3>}
        {declarationsState === 'loading' && <p role="status">Loading…</p>}

        {declarationsState === 'failed' && (
          <div className="phone-entry-page__failed">
            <p role="alert">The parameters did not load.</p>
            {saved.length > 0 && (
              <ul className="phone-entry-page__stored" aria-label="Stored values">
                {saved.map((b) => (
                  <li key={b.name}>{b.name}: {b.value ?? 'default'}</li>
                ))}
              </ul>
            )}
          </div>
        )}

        {declarationsState === 'loaded' && (
          <>
            {showForm ? (
              <ParameterBindingForm
                declarations={declarations}
                bindings={values}
                effective={entry.effectiveParameters ?? undefined}
                allowAdHoc
                disabled={saving}
                onChange={change}
              />
            ) : (
              <div className="phone-entry-page__empty">
                <p>This sequence has no parameters.</p>
                <Button icon="add" onClick={() => setAdHocShown(true)}>Add a value</Button>
              </div>
            )}
          </>
        )}

        {savedNote && <p role="status" className="phone-entry-page__saved">Saved.</p>}
        {saveError && <p role="alert" className="phone-entry-page__error">{saveError}</p>}
      </section>

      <FooterBar
        right={(
          <>
            <Button variant="secondary" onClick={requestBack}>Cancel</Button>
            <Button variant="primary" disabled={!canSave} onClick={() => void save()}>Save</Button>
          </>
        )}
      />
    </section>
  );
};
