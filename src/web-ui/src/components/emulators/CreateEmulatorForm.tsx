import React, { useState } from 'react';
import { Button } from '../ui/Button';
import type { EmulatorLimits, EmulatorRow } from '../../services/emulatorsApi';
import { nameProblem } from './emulatorText';

export type CreateEmulatorFormProps = {
  /** The instances that can be a source for a copy. */
  sources: EmulatorRow[];
  existingNames: string[];
  limits: EmulatorLimits;
  busy: boolean;
  /** The sentences of the server for each field. */
  fieldErrors: Record<string, string>;
  onSubmit: (request: { name: string; copyFromKey?: string; applyRecommended: boolean }) => void;
  onCancel: () => void;
};

/** Feature 234: the form that makes a new emulator, or a copy of an emulator that is stopped. */
export const CreateEmulatorForm: React.FC<CreateEmulatorFormProps> = ({ sources, existingNames, limits, busy, fieldErrors, onSubmit, onCancel }) => {
  const [name, setName] = useState('');
  const [copyFrom, setCopyFrom] = useState('');
  const [applyRecommended, setApplyRecommended] = useState(true);
  const [touched, setTouched] = useState(false);
  const problem = nameProblem(name, existingNames, limits);
  const shown = touched ? (problem || fieldErrors.name || '') : '';

  return (
    <form
      className="emulators__form"
      onSubmit={(e) => {
        e.preventDefault();
        setTouched(true);
        if (problem) return;
        onSubmit({ name: name.trim(), copyFromKey: copyFrom || undefined, applyRecommended });
      }}
    >
      <label className="emulators__field">
        <span>Name</span>
        <input type="text" value={name} maxLength={limits.nameMaxLength + 10} onChange={(e) => { setName(e.target.value); setTouched(true); }} aria-invalid={shown ? true : undefined} />
        {shown && <span className="emulators__field-error" role="alert">{shown}</span>}
      </label>
      <label className="emulators__field">
        <span>Copy from</span>
        <select value={copyFrom} onChange={(e) => setCopyFrom(e.target.value)}>
          <option value="">New emulator (no copy)</option>
          {sources.map((s) => (
            <option key={s.key ?? s.name} value={s.key ?? ''} disabled={s.state !== 'stopped'}>
              {s.name}{s.state === 'stopped' ? '' : ' (stop it first)'}
            </option>
          ))}
        </select>
      </label>
      {copyFrom && <p className="emulators__hint">The copy gets a new identity (IMEI, Android ID, and the other IDs).</p>}
      <label className="emulators__check">
        <input type="checkbox" checked={applyRecommended} onChange={(e) => setApplyRecommended(e.target.checked)} />
        <span>Apply the recommended settings</span>
      </label>
      <div className="emulators__buttons">
        <Button variant="primary" type="submit" disabled={busy}>{copyFrom ? 'Copy' : 'Create'}</Button>
        <Button onClick={onCancel} disabled={busy}>Cancel</Button>
      </div>
    </form>
  );
};
