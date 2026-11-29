import React, { useMemo } from 'react';
import { SearchableDropdown, SearchableOption } from '../SearchableDropdown';
import { useAdbDevices } from '../../services/useAdbDevices';
import { RecoveryFormFields, recoveryFieldErrors } from './deviceRecoveryForm';
import { FormSection } from '../unified/FormLayout';
import { Toggle } from '../ui';

export type QueueFormValue = RecoveryFormFields & {
  name: string;
  emulatorSerial: string;
  cycleExecution: boolean;
  /** Opt-in idle-pause: back the game out during idle gaps over the threshold (feature 073). */
  pauseWhenIdle: boolean;
  /** Idle-detection threshold in seconds (default 30). */
  idleThresholdSeconds: number;
  /** Optional LDPlayer instance name to cold-start before the session (feature 074); '' means unset. */
  emulatorInstanceName: string;
  /** Optional LDPlayer instance index for the pre-session cold-start (feature 074); null means unset. */
  emulatorInstanceIndex: number | null;
  /** Opt-in: start the queue again after a service restart if it was running (feature 098). */
  resumeOnServiceStart: boolean;
  /** Opt-in: move a Timer booking of a sequence to a pending firing in the window (feature 189). */
  smartScheduling: boolean;
  /** The smart scheduling window in minutes, from 1 to 120 (default 15). */
  smartSchedulingWindowMinutes: number;
  // The device recovery members (feature 199) come from RecoveryFormFields.
};

/** The permitted smart scheduling window, in minutes (feature 189). */
export const SMART_WINDOW_MIN = 1;
export const SMART_WINDOW_MAX = 120;

/** True when the window is a whole number from 1 to 120 (feature 189). */
export const isValidSmartWindow = (minutes: number): boolean =>
  Number.isInteger(minutes) && minutes >= SMART_WINDOW_MIN && minutes <= SMART_WINDOW_MAX;

/** The text of a window out of range (feature 189). */
export const SMART_WINDOW_ERROR = 'Enter a value from 1 to 120.';

type QueueFormProps = {
  mode: 'create' | 'edit';
  value: QueueFormValue;
  onChange: (value: QueueFormValue) => void;
  /** Called when the operator presses Enter in the name field. The page saves the form. */
  onSubmit?: () => void;
  submitting?: boolean;
  fieldErrors?: { name?: string; emulatorSerial?: string };
  /** Edit mode only: the Game field, shown in the General card. */
  gameControls?: React.ReactNode;
};

/**
 * The cards of the queue settings page (feature 210): General, Run, and Emulator instance and recovery. The page owns the
 * form element and the footer with Cancel and Save. A field that depends on a switch shows only while the switch is on.
 * The value of a hidden field stays in the form value, so the payload does not change.
 */
export const QueueForm: React.FC<QueueFormProps> = ({ mode, value, onChange, onSubmit, submitting, fieldErrors, gameControls }) => {
  const isEdit = mode === 'edit';
  const { devices, loading: devicesLoading } = useAdbDevices(!isEdit);

  const recoveryErrors = recoveryFieldErrors(value, value.emulatorInstanceName);

  const emulatorOptions = useMemo<SearchableOption[]>(
    () => devices.map((d) => ({ value: d.serial, label: d.serial, description: d.state })),
    [devices]
  );

  return (
    <>
      <FormSection id="queue-general" title="General">
        <div className="field">
          <label htmlFor="queue-name">Name *</label>
          <input
            id="queue-name"
            value={value.name}
            onChange={(e) => onChange({ ...value, name: e.target.value })}
            onKeyDown={(e) => {
              if (e.key === 'Enter' && onSubmit) {
                e.preventDefault();
                onSubmit();
              }
            }}
            aria-invalid={Boolean(fieldErrors?.name)}
            aria-describedby={fieldErrors?.name ? 'queue-name-error' : undefined}
            disabled={submitting}
          />
          {fieldErrors?.name && <div id="queue-name-error" className="field-error" role="alert">{fieldErrors.name}</div>}
        </div>

        <div className="field">
          <label htmlFor="queue-emulator">Emulator *</label>
          {isEdit ? (
            <input id="queue-emulator" value={value.emulatorSerial} readOnly aria-readonly="true" disabled />
          ) : (
            <SearchableDropdown
              id="queue-emulator"
              value={value.emulatorSerial || undefined}
              options={emulatorOptions}
              placeholder={devicesLoading ? 'Loading devices…' : 'Select an emulator…'}
              disabled={submitting}
              onChange={(serial) => onChange({ ...value, emulatorSerial: serial ?? '' })}
              error={fieldErrors?.emulatorSerial}
            />
          )}
        </div>

        {isEdit && gameControls}
      </FormSection>

      <FormSection id="queue-run" title="Run">
        <div className="field">
          <Toggle
            checked={value.cycleExecution}
            onChange={(checked) => onChange({ ...value, cycleExecution: checked })}
            disabled={submitting}
            label="Cycle execution"
          />
        </div>

        <div className="field">
          <Toggle
            checked={value.pauseWhenIdle}
            onChange={(checked) => onChange({ ...value, pauseWhenIdle: checked })}
            disabled={submitting}
            label="Pause game when idle"
          />
        </div>
        {value.pauseWhenIdle && (
          <div className="field">
            <label htmlFor="queue-idle-threshold">Idle threshold (seconds)</label>
            <input
              id="queue-idle-threshold"
              type="number"
              min={1}
              value={value.idleThresholdSeconds}
              onChange={(e) => onChange({ ...value, idleThresholdSeconds: Number(e.target.value) })}
              disabled={submitting}
              aria-label="Idle threshold seconds"
            />
          </div>
        )}

        {/* Smart scheduling (feature 189) */}
        <div className="field">
          <Toggle
            checked={value.smartScheduling}
            onChange={(checked) => onChange({ ...value, smartScheduling: checked })}
            disabled={submitting}
            label="Smart scheduling"
            describedBy="queue-smart-help"
          />
          <div id="queue-smart-help" className="form-hint">
            Moves a booking of a sequence to a pending firing that is not more than the window later. The queue wakes up less often.
          </div>
        </div>
        {value.smartScheduling && (
          <div className="field">
            <label htmlFor="queue-smart-window">Window (minutes)</label>
            <input
              id="queue-smart-window"
              type="number"
              min={SMART_WINDOW_MIN}
              max={SMART_WINDOW_MAX}
              value={value.smartSchedulingWindowMinutes}
              onChange={(e) => onChange({ ...value, smartSchedulingWindowMinutes: Number(e.target.value) })}
              disabled={submitting}
              aria-label="Window (minutes)"
              aria-invalid={!isValidSmartWindow(value.smartSchedulingWindowMinutes)}
              aria-describedby={isValidSmartWindow(value.smartSchedulingWindowMinutes) ? undefined : 'queue-smart-window-error'}
            />
            {!isValidSmartWindow(value.smartSchedulingWindowMinutes) && (
              <div id="queue-smart-window-error" className="field-error" role="alert">{SMART_WINDOW_ERROR}</div>
            )}
          </div>
        )}

        {/* Resume after a service restart (feature 098) */}
        <div className="field">
          <Toggle
            checked={value.resumeOnServiceStart}
            onChange={(checked) => onChange({ ...value, resumeOnServiceStart: checked })}
            disabled={submitting}
            label="Resume after service restart"
            describedBy="queue-resume-help"
          />
          <div id="queue-resume-help" className="form-hint">
            If the queue is running when the service stops, start it again when the service comes back.
          </div>
        </div>
      </FormSection>

      <FormSection id="queue-recovery" title="Emulator instance and recovery">
        {/* Emulator cold-start (feature 074). When the instance is set, the queue starts it before it binds its session. */}
        <div className="field">
          <label htmlFor="queue-emulator-instance-name">Emulator instance name</label>
          <input
            id="queue-emulator-instance-name"
            value={value.emulatorInstanceName}
            onChange={(e) => onChange({ ...value, emulatorInstanceName: e.target.value })}
            placeholder="e.g. PNS (optional — cold-start this instance)"
            disabled={submitting}
            aria-label="Emulator instance name"
          />
        </div>
        <div className="field">
          <label htmlFor="queue-emulator-instance-index">Emulator instance index</label>
          <input
            id="queue-emulator-instance-index"
            type="number"
            min={0}
            value={value.emulatorInstanceIndex ?? ''}
            onChange={(e) =>
              onChange({ ...value, emulatorInstanceIndex: e.target.value === '' ? null : Number(e.target.value) })
            }
            placeholder="optional"
            disabled={submitting}
            aria-label="Emulator instance index"
          />
        </div>

        {/* Device recovery (feature 199). The option follows the pattern of smart scheduling. */}
        <div className="field">
          <Toggle
            checked={value.deviceRecoveryOn}
            onChange={(checked) => onChange({ ...value, deviceRecoveryOn: checked })}
            disabled={submitting}
            label="Device recovery"
            invalid={Boolean(recoveryErrors.instanceName)}
            describedBy={recoveryErrors.instanceName ? 'queue-recovery-help queue-recovery-instance-error' : 'queue-recovery-help'}
          />
          <div id="queue-recovery-help" className="form-hint">
            Reboot the instance when the device is not live. When the device stays not live, the service reboots the emulator
            instance. It needs the emulator instance name.
          </div>
          {recoveryErrors.instanceName && (
            <div id="queue-recovery-instance-error" className="field-error" role="alert">{recoveryErrors.instanceName}</div>
          )}
        </div>
        {value.deviceRecoveryOn && (
          <>
            <div className="field">
              <label htmlFor="queue-recovery-after">Wait before the first reboot (minutes)</label>
              <input
                id="queue-recovery-after"
                type="number"
                min={1}
                step={0.1}
                value={value.recoveryAfterMinutes}
                onChange={(e) => onChange({ ...value, recoveryAfterMinutes: Number(e.target.value) })}
                disabled={submitting}
                aria-label="Recovery wait minutes"
                aria-invalid={recoveryErrors.afterMinutes ? true : undefined}
                aria-describedby={recoveryErrors.afterMinutes ? 'queue-recovery-after-error' : undefined}
              />
              {recoveryErrors.afterMinutes && (
                <div id="queue-recovery-after-error" className="field-error" role="alert">{recoveryErrors.afterMinutes}</div>
              )}
            </div>
            <div className="field">
              <label htmlFor="queue-recovery-attempts">Maximum attempts</label>
              <input
                id="queue-recovery-attempts"
                type="number"
                min={1}
                max={5}
                step={1}
                value={value.recoveryMaxAttempts}
                onChange={(e) => onChange({ ...value, recoveryMaxAttempts: Number(e.target.value) })}
                disabled={submitting}
                aria-label="Recovery maximum attempts"
                aria-invalid={recoveryErrors.maxAttempts ? true : undefined}
                aria-describedby={recoveryErrors.maxAttempts ? 'queue-recovery-attempts-error' : undefined}
              />
              {recoveryErrors.maxAttempts && (
                <div id="queue-recovery-attempts-error" className="field-error" role="alert">{recoveryErrors.maxAttempts}</div>
              )}
            </div>
            <div className="field">
              <label htmlFor="queue-recovery-cooldown">Time between attempts (minutes)</label>
              <input
                id="queue-recovery-cooldown"
                type="number"
                min={0}
                step={0.1}
                value={value.recoveryCooldownMinutes}
                onChange={(e) => onChange({ ...value, recoveryCooldownMinutes: Number(e.target.value) })}
                disabled={submitting}
                aria-label="Recovery time between attempts minutes"
                aria-invalid={recoveryErrors.cooldownMinutes ? true : undefined}
                aria-describedby={recoveryErrors.cooldownMinutes ? 'queue-recovery-cooldown-error' : undefined}
              />
              {recoveryErrors.cooldownMinutes && (
                <div id="queue-recovery-cooldown-error" className="field-error" role="alert">{recoveryErrors.cooldownMinutes}</div>
              )}
            </div>
          </>
        )}
      </FormSection>
    </>
  );
};
