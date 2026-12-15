import React, { useState } from 'react';
import { Button } from '../ui/Button';
import type { EmulatorTypeInfo, RecommendedSettings } from '../../services/emulatorsApi';
import { EmulatorSettingsForm } from './EmulatorSettingsForm';

export type RecommendedSettingsCardProps = {
  recommended: RecommendedSettings;
  type: EmulatorTypeInfo;
  hostCpuCores: number;
  hostMemoryMb: number;
  busy: boolean;
  fieldErrors: Record<string, string>;
  onSave: (settings: RecommendedSettings['settings']) => void;
};

/** Feature 234: the card with the recommended settings of one emulator type. The operator can change them. */
export const RecommendedSettingsCard: React.FC<RecommendedSettingsCardProps> = ({ recommended, type, hostCpuCores, hostMemoryMb, busy, fieldErrors, onSave }) => {
  const [open, setOpen] = useState(false);
  const s = recommended.settings;
  return (
    <section className="ui-card-block emulators__recommended" aria-label="Recommended settings">
      <h2 className="emulators__title">Recommended settings</h2>
      {!open ? (
        <>
          <p className="emulators__meta">
            {s.width} x {s.height}, {s.dpi} DPI, {s.cpuCores} CPU, {s.memoryMb} MB
            {s.frameRate ? `, ${s.frameRate} FPS` : ''}
            {s.lockWindow ? ', lock window' : ''}{s.autoRotate ? ', auto rotate' : ''}{s.root ? ', root' : ''}
          </p>
          <div className="emulators__buttons">
            <Button onClick={() => setOpen(true)}>Change the recommended settings</Button>
          </div>
        </>
      ) : (
        <EmulatorSettingsForm
          current={s}
          limits={type.limits}
          capabilities={type.capabilities}
          hostCpuCores={hostCpuCores}
          hostMemoryMb={hostMemoryMb}
          running={false}
          rootLocked={false}
          busy={busy}
          fieldErrors={fieldErrors}
          sendAll
          defaults={recommended.defaults}
          submitLabel="Save recommended settings"
          onSubmit={(settings) => { onSave(settings); }}
          onCancel={() => setOpen(false)}
        />
      )}
    </section>
  );
};
