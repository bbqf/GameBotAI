import React, { useMemo, useState } from 'react';
import { Button } from '../ui/Button';
import { Toggle } from '../ui/Toggle';
import type { EmulatorLimits, EmulatorSettings } from '../../services/emulatorsApi';
import { changedSettings, hasChanges, hostWarning } from './emulatorText';

export type EmulatorSettingsFormProps = {
  /** The values now. */
  current: EmulatorSettings;
  /** The effective frame rate (the global value when the instance value is 0). */
  effectiveFrameRate?: number | null;
  limits: EmulatorLimits;
  capabilities: string[];
  hostCpuCores: number;
  hostMemoryMb: number;
  /** True when the instance is running. The save then asks for a restart. */
  running: boolean;
  rootLocked: boolean;
  busy: boolean;
  /** The sentences of the server for each field. */
  fieldErrors: Record<string, string>;
  submitLabel?: string;
  /** True for the recommended settings: the form gives all values, not only the changed values. */
  sendAll?: boolean;
  /** The default values. When given, the form shows "Reset to defaults" (FR-022a). */
  defaults?: EmulatorSettings;
  onSubmit: (changed: EmulatorSettings) => void;
  onCancel: () => void;
};

const numberOrNull = (text: string): number | null => {
  if (text.trim() === '') return null;
  const n = Number(text);
  return Number.isFinite(n) ? n : null;
};

/** Feature 234: the form of the settings of one emulator, and the same fields for the recommended settings. */
export const EmulatorSettingsForm: React.FC<EmulatorSettingsFormProps> = ({
  current, effectiveFrameRate, limits, capabilities, hostCpuCores, hostMemoryMb, running, rootLocked, busy, fieldErrors, submitLabel, sendAll, defaults, onSubmit, onCancel
}) => {
  const start = useMemo<EmulatorSettings>(() => ({ ...current, frameRate: effectiveFrameRate ?? current.frameRate }), [current, effectiveFrameRate]);
  const [values, setValues] = useState<EmulatorSettings>(start);
  const set = (patch: EmulatorSettings) => setValues((v) => ({ ...v, ...patch }));
  const changed = changedSettings(start, values);
  const supportsFps = capabilities.includes('frameRate');
  const supportsRoot = capabilities.includes('root');
  const warning = hostWarning(values, hostCpuCores, hostMemoryMb);
  const field = (key: string) => fieldErrors[key];

  const cpuOptions: number[] = [];
  for (let n = limits.cpuCoresMin; n <= limits.cpuCoresMax; n += 1) cpuOptions.push(n);

  const errorText = (key: string) => (field(key) ? <span className="emulators__field-error" role="alert">{field(key)}</span> : null);

  return (
    <form
      className="emulators__form"
      onSubmit={(e) => {
        e.preventDefault();
        if (hasChanges(changed)) onSubmit(sendAll ? values : changed);
      }}
    >
      <div className="emulators__row">
        <label className="emulators__field">
          <span>Width</span>
          <input type="number" min={limits.sizeMin} max={limits.sizeMax} value={values.width ?? ''} onChange={(e) => set({ width: numberOrNull(e.target.value) })} />
          {errorText('width')}
        </label>
        <label className="emulators__field">
          <span>Height</span>
          <input type="number" min={limits.sizeMin} max={limits.sizeMax} value={values.height ?? ''} onChange={(e) => set({ height: numberOrNull(e.target.value) })} />
          {errorText('height')}
        </label>
        <label className="emulators__field">
          <span>DPI</span>
          <input type="number" min={limits.dpiMin} max={limits.dpiMax} value={values.dpi ?? ''} onChange={(e) => set({ dpi: numberOrNull(e.target.value) })} />
          {errorText('dpi')}
        </label>
      </div>
      <div className="emulators__row">
        <label className="emulators__field">
          <span>CPU cores</span>
          <select value={values.cpuCores ?? ''} onChange={(e) => set({ cpuCores: numberOrNull(e.target.value) })}>
            {values.cpuCores == null && <option value="">Not known</option>}
            {cpuOptions.map((n) => <option key={n} value={n}>{n}</option>)}
          </select>
          {errorText('cpuCores')}
        </label>
        <label className="emulators__field">
          <span>Memory (MB)</span>
          <select value={values.memoryMb ?? ''} onChange={(e) => set({ memoryMb: numberOrNull(e.target.value) })}>
            {values.memoryMb == null && <option value="">Not known</option>}
            {values.memoryMb != null && !limits.allowedMemoryMb.includes(values.memoryMb) && <option value={values.memoryMb}>{values.memoryMb}</option>}
            {limits.allowedMemoryMb.map((n) => <option key={n} value={n}>{n}</option>)}
          </select>
          {errorText('memoryMb')}
        </label>
        {supportsFps && (
          <label className="emulators__field">
            <span>Frame rate (FPS)</span>
            <select value={values.frameRate ?? ''} onChange={(e) => set({ frameRate: numberOrNull(e.target.value) })}>
              {values.frameRate == null && <option value="">Not known</option>}
              {values.frameRate != null && !limits.allowedFrameRates.includes(values.frameRate) && <option value={values.frameRate}>{values.frameRate}</option>}
              {limits.allowedFrameRates.map((n) => <option key={n} value={n}>{n}</option>)}
            </select>
            {errorText('frameRate')}
          </label>
        )}
      </div>
      {warning && <p className="emulators__warning" role="status">{warning}</p>}
      <div className="emulators__toggles">
        <Toggle label="Lock window" checked={values.lockWindow === true} onChange={(checked) => set({ lockWindow: checked })} />
        <Toggle label="Auto rotate" checked={values.autoRotate === true} onChange={(checked) => set({ autoRotate: checked })} />
        {supportsRoot && (
          <>
            <Toggle label="Root" checked={values.root === true} disabled={rootLocked} onChange={(checked) => set({ root: checked })} />
            {rootLocked && <p className="emulators__hint">Root is on because of an account backup. Use the Account backups page to change it.</p>}
          </>
        )}
      </div>
      {running && hasChanges(changed) && (
        <p className="emulators__hint" role="status">This emulator is running. GameBot stops it, saves the settings, and starts it again.</p>
      )}
      <div className="emulators__buttons">
        <Button variant="primary" type="submit" disabled={busy || !hasChanges(changed)}>{submitLabel ?? 'Save'}</Button>
        {defaults && <Button onClick={() => setValues({ ...defaults })} disabled={busy}>Reset to defaults</Button>}
        <Button onClick={onCancel} disabled={busy}>Cancel</Button>
      </div>
    </form>
  );
};
