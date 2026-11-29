import React, { useEffect, useId, useState } from 'react';
import type { ConfigurationParameter } from '../services/config';
import { Button, FooterBar, SidePanel, Toggle } from './ui';
import { SECRET_MASK, SourceChip, displayValue } from './ConfigParameterRow';

export type ConfigEditPanelProps = {
  /** The parameter to edit. The panel is closed when this is null. */
  param: ConfigurationParameter | null;
  /** Sends one update. It rejects when the service refuses it. */
  onApply: (updates: Record<string, string | null>) => Promise<void>;
  onClose: () => void;
};

const shownValue = (param: ConfigurationParameter): string => (param.isSecret ? '' : String(param.value ?? ''));

/**
 * The side panel of one configuration value (feature 212). The draft is a copy: Cancel drops it.
 * Apply sends one key, and closes the panel when the service accepts it.
 */
export const ConfigEditPanel: React.FC<ConfigEditPanelProps> = ({ param, onApply, onClose }) => {
  const [value, setValue] = useState('');
  const [useDefault, setUseDefault] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [applying, setApplying] = useState(false);
  const fieldId = useId();
  const errorId = `${fieldId}-error`;
  const name = param?.name;

  // A new parameter starts a new draft. An update of the same parameter keeps the draft.
  useEffect(() => {
    setValue(param ? shownValue(param) : '');
    setUseDefault(false);
    setError(null);
    setApplying(false);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [name]);

  if (!param) return null;

  // An empty secret field must not reset the secret by mistake: Apply needs a typed value or the default switch.
  const changed = useDefault || value !== shownValue(param);

  const apply = async () => {
    setError(null);
    setApplying(true);
    try {
      await onApply({ [param.name]: useDefault || value === '' ? null : value });
      onClose();
    } catch (err) {
      setError(err instanceof Error && err.message ? err.message : 'Failed to apply changes');
      setApplying(false);
    }
  };

  return (
    <SidePanel open title={`Edit ${param.name}`} onClose={onClose} testId="config-edit-panel">
      <div className="ui-side-panel__form-content">
        <div className="config-edit-panel__source">
          <SourceChip source={param.source} />
          <span className="ui-muted">Now: <span className="ui-mono">{displayValue(param) || SECRET_MASK}</span></span>
        </div>
        <div className={`ui-field${error ? ' ui-field--error' : ''}`}>
          <label className="ui-field__label" htmlFor={fieldId}>Value</label>
          <input
            id={fieldId}
            className="ui-field__input ui-mono"
            type={param.isSecret ? 'password' : 'text'}
            value={value}
            placeholder={param.isSecret ? SECRET_MASK : ''}
            autoComplete="off"
            disabled={useDefault || applying}
            aria-invalid={error ? true : undefined}
            aria-describedby={error ? errorId : undefined}
            onChange={(e) => setValue(e.target.value)}
          />
          {error && <div id={errorId} className="ui-field__error" role="alert">{error}</div>}
        </div>
        <div className="ui-field">
          <Toggle checked={useDefault} onChange={setUseDefault} label="Use the default value" disabled={applying} />
        </div>
      </div>
      <FooterBar
        right={(
          <>
            <Button variant="secondary" onClick={onClose} disabled={applying}>Cancel</Button>
            <Button variant="primary" onClick={() => void apply()} disabled={!changed || applying}>Apply</Button>
          </>
        )}
      />
    </SidePanel>
  );
};
