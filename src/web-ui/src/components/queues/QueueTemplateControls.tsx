import React, { useEffect, useState } from 'react';
import { QueueStatus } from '../../services/queues';
import { ApiError } from '../../lib/api';
import { TemplatePickerDialog } from './TemplatePickerDialog';
import { TemplateUpgradeNotice } from './TemplateUpgradeNotice';
import { Button, ConfirmDialog } from '../ui';
import type { TemplateSaveState } from './useTemplateAutoSave';

/** A confirmation that the page asks before it replaces the entries of the queue. */
export type TemplateConfirm = {
  title: string;
  message: string;
  confirmText: string;
  onConfirm: () => void;
  onCancel: () => void;
};

type QueueTemplateControlsProps = {
  /** Name of the template the queue is currently associated with (loaded or saved this session). */
  associatedTemplateName?: string;
  /** ID of the template that the queue links to. When given, a template that needs an upgrade shows its mark (feature 171). */
  associatedTemplateId?: string;
  status: QueueStatus;
  /** Persists the current queue entries as a template; rejects with ApiError(409) when the name exists. */
  onSaveTemplate: (name: string, overwrite: boolean) => Promise<void>;
  /** Loads the chosen template's entries into the queue. */
  onLoadTemplate: (templateId: string) => void;
  /** When set, a replace or reload confirmation shows as a dialog. */
  pendingConfirm?: TemplateConfirm;
  /** The save outcome, shown in the card. */
  saveResult?: { kind: 'success' | 'error'; message: string };
  /**
   * The editor of a running queue (feature 173). It changes the template only. The load list and the name form are off,
   * because they replace the entries of the queue. The editor saves each edit by itself (feature 217), so the card shows
   * no save button. It shows the state of the save instead (see <c>saveState</c>).
   */
  templateOnly?: boolean;
  /** The state of the automatic save (feature 217). Shown with <c>templateOnly</c>. */
  saveState?: TemplateSaveState;
  /** Sends the rows of a failed automatic save again. */
  onRetry?: () => void;
};

const NAME_PATTERN = /^[A-Za-z0-9 _-]+$/;

const validateName = (raw: string): string | undefined => {
  const name = raw.trim();
  if (!name) return 'Name is required';
  if (name.length > 100) return 'Name must be 100 characters or fewer';
  if (!NAME_PATTERN.test(name)) return 'Name may contain only letters, digits, spaces, hyphens, and underscores';
  return undefined;
};

/** The line of the automatic save (feature 217, FR-003): waiting, saved, or the error with a "Try again" button. */
const SaveStateLine: React.FC<{ state: TemplateSaveState; onRetry?: () => void }> = ({ state, onRetry }) => {
  if (state.status === 'idle') return null;
  if (state.status === 'error') {
    return (
      <div className="form-error queue-template-card__save-state" role="alert">
        <span>{state.error ?? 'The save failed.'}</span>
        {onRetry && <Button variant="secondary" onClick={onRetry}>Try again</Button>}
      </div>
    );
  }
  const text = state.status === 'saved' ? 'All changes saved.' : 'Saving…';
  return <div className="form-hint queue-template-card__save-state" role="status">{text}</div>;
};

/** The card "Template" of the queue detail page (feature 210). */
export const QueueTemplateControls: React.FC<QueueTemplateControlsProps> = ({
  associatedTemplateName,
  associatedTemplateId,
  status,
  onSaveTemplate,
  onLoadTemplate,
  pendingConfirm,
  saveResult,
  templateOnly,
  saveState,
  onRetry,
}) => {
  const [saveOpen, setSaveOpen] = useState(false);
  const [loadOpen, setLoadOpen] = useState(false);
  const [templateName, setTemplateName] = useState(associatedTemplateName ?? '');
  const [nameError, setNameError] = useState<string | undefined>(undefined);
  const [confirmingOverwrite, setConfirmingOverwrite] = useState(false);
  const [saving, setSaving] = useState(false);
  const running = status === 'Running';

  // Keep the editable name in sync with the associated template (first read, and after a load or a save).
  useEffect(() => {
    setTemplateName(associatedTemplateName ?? '');
    setNameError(undefined);
    setConfirmingOverwrite(false);
  }, [associatedTemplateName]);

  const persist = async (name: string, overwrite: boolean) => {
    setSaving(true);
    setNameError(undefined);
    try {
      await onSaveTemplate(name, overwrite);
      setConfirmingOverwrite(false);
      setSaveOpen(false);
    } catch (err: unknown) {
      if (err instanceof ApiError && err.status === 409) {
        setConfirmingOverwrite(true);
      } else {
        setNameError(err instanceof Error ? err.message : 'Failed to save template');
      }
    } finally {
      setSaving(false);
    }
  };

  // Save under the typed name. The same name as the linked template (any case) is a one-step overwrite. A new name
  // saves in one step. A name of another template asks to confirm (409).
  const submitName = () => {
    const validation = validateName(templateName);
    if (validation) {
      setNameError(validation);
      return;
    }
    const norm = (x: string) => x.trim().toLowerCase();
    const unchanged = Boolean(associatedTemplateName) && norm(templateName) === norm(associatedTemplateName as string);
    void persist(templateName.trim(), unchanged);
  };

  const openSave = () => {
    setTemplateName(associatedTemplateName ?? '');
    setNameError(undefined);
    setConfirmingOverwrite(false);
    setLoadOpen(false);
    setSaveOpen(true);
  };

  return (
    <section className="ui-card-block queue-template-controls" aria-label="Queue templates">
      <h3>Template</h3>
      <dl className="ui-kv">
        <div className="ui-kv__row">
          <dt className="ui-kv__label">Linked to</dt>
          <dd className="ui-kv__value queue-template-name">{associatedTemplateName ?? '—'}</dd>
        </div>
      </dl>

      {associatedTemplateId && <TemplateUpgradeNotice templateId={associatedTemplateId} />}

      <div className="queue-template-card__actions">
        {!templateOnly && (
          <Button icon="save" onClick={openSave} disabled={saving}>
            Save to template
          </Button>
        )}
        {!templateOnly && (
          <Button
            icon="open"
            disabled={running}
            onClick={() => {
              setSaveOpen(false);
              setLoadOpen((open) => !open);
            }}
          >
            Load…
          </Button>
        )}
      </div>

      {templateOnly && saveState && <SaveStateLine state={saveState} onRetry={onRetry} />}

      {saveOpen && !templateOnly && (
        <form
          className="queue-template-card__name-form"
          aria-label="Save to template"
          onSubmit={(e) => {
            e.preventDefault();
            submitName();
          }}
        >
          <label htmlFor="template-name">Template name</label>
          <input
            id="template-name"
            type="text"
            value={templateName}
            onChange={(e) => {
              setTemplateName(e.target.value);
              setNameError(undefined);
            }}
          />
          <div className="queue-template-card__actions">
            <Button variant="secondary" onClick={() => setSaveOpen(false)}>Cancel</Button>
            <Button variant="primary" type="submit" disabled={saving}>Save</Button>
          </div>
        </form>
      )}

      {!templateOnly && (
        <TemplatePickerDialog
          open={loadOpen && !pendingConfirm}
          loadDisabled={running}
          onLoad={(templateId) => {
            onLoadTemplate(templateId);
            setLoadOpen(false);
          }}
          onClose={() => setLoadOpen(false)}
        />
      )}

      {nameError && <div className="form-error" role="alert">{nameError}</div>}
      {saveResult && (
        saveResult.kind === 'success'
          ? <div className="form-hint" role="status">{saveResult.message}</div>
          : <div className="form-error" role="alert">{saveResult.message}</div>
      )}

      <ConfirmDialog
        open={confirmingOverwrite}
        title="Overwrite template?"
        message={`A template named ${templateName.trim()} already exists. Overwrite it?`}
        confirmText="Overwrite"
        danger
        busy={saving}
        onCancel={() => setConfirmingOverwrite(false)}
        onConfirm={() => void persist(templateName.trim(), true)}
      />

      <ConfirmDialog
        open={Boolean(pendingConfirm)}
        title={pendingConfirm?.title ?? ''}
        message={pendingConfirm?.message ?? ''}
        confirmText={pendingConfirm?.confirmText ?? 'Confirm'}
        onCancel={() => pendingConfirm?.onCancel()}
        onConfirm={() => pendingConfirm?.onConfirm()}
      />
    </section>
  );
};
