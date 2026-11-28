import React from 'react';
import { Button, FooterBar, PageHeader } from '../ui';
import { useUnsavedChangesPrompt } from '../../hooks/useUnsavedChangesPrompt';
import { QueueForm, QueueFormValue } from './QueueForm';

export type QueueSettingsPageProps = {
  /** 'create' is the page "New queue". 'edit' is the page "Settings · <name>". */
  mode: 'create' | 'edit';
  /** The queue name, for the title of the edit page. */
  queueName?: string;
  value: QueueFormValue;
  onChange: (value: QueueFormValue) => void;
  fieldErrors?: { name?: string; emulatorSerial?: string };
  submitting?: boolean;
  /** True when the queue runs. A hint near Save says when the saved settings apply. */
  running?: boolean;
  /** True when the form differs from the values at the time the page opened. */
  dirty: boolean;
  /** The messages of the page (a save error or a hint). */
  messages?: React.ReactNode;
  gameControls?: React.ReactNode;
  onCancel: () => void;
  onSubmit: () => void;
};

export const RUNNING_SETTINGS_HINT =
  'Settings apply at the next start. Smart scheduling applies to the next booking. Device recovery applies within 1 minute.';

/** The form page of the queue settings and of a new queue (feature 210). The footer has Cancel and Save (last). */
export const QueueSettingsPage: React.FC<QueueSettingsPageProps> = ({
  mode,
  queueName,
  value,
  onChange,
  fieldErrors,
  submitting,
  running,
  dirty,
  messages,
  gameControls,
  onCancel,
  onSubmit,
}) => {
  const { confirmNavigate } = useUnsavedChangesPrompt(dirty);
  const creating = mode === 'create';

  const back = () => {
    if (confirmNavigate()) onCancel();
  };

  return (
    <section className="queue-settings-page" aria-label={creating ? 'New queue page' : 'Queue settings page'}>
      <PageHeader onBack={back} title={creating ? 'New queue' : `Settings · ${queueName ?? ''}`} />
      <div className="ui-message-area">{messages}</div>
      <div className="ui-form">
        <form
          aria-label={creating ? 'Create queue form' : 'Queue settings'}
          onSubmit={(e) => {
            e.preventDefault();
            onSubmit();
          }}
        >
          <QueueForm
            mode={mode}
            value={value}
            onChange={onChange}
            onSubmit={onSubmit}
            submitting={submitting}
            fieldErrors={fieldErrors}
            gameControls={gameControls}
          />
          <FooterBar
            left={!creating && running ? <span className="form-hint" id="queue-running-note">{RUNNING_SETTINGS_HINT}</span> : undefined}
            right={(
              <>
                <Button variant="secondary" disabled={submitting} onClick={back}>Cancel</Button>
                <Button variant="primary" type="submit" disabled={submitting}>Save</Button>
              </>
            )}
          />
        </form>
      </div>
    </section>
  );
};
