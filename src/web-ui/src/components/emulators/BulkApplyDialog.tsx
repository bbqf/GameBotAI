import React from 'react';
import { ConfirmDialog } from '../ui/ConfirmDialog';
import type { EmulatorRow } from '../../services/emulatorsApi';

export type BulkApplyDialogProps = {
  open: boolean;
  /** The rows that differ from the recommended settings. */
  rows: EmulatorRow[];
  busy: boolean;
  onConfirm: (keys: string[], confirmRestart: boolean) => void;
  onCancel: () => void;
};

/** Feature 234: "Apply recommended to all". It lists the emulators and says which ones restart. */
export const BulkApplyDialog: React.FC<BulkApplyDialogProps> = ({ open, rows, busy, onConfirm, onCancel }) => {
  const keys = rows.filter((r) => r.key).map((r) => r.key as string);
  const running = rows.filter((r) => r.state === 'running');
  return (
    <ConfirmDialog
      open={open}
      title="Apply the recommended settings"
      message={`GameBot changes ${rows.length} ${rows.length === 1 ? 'emulator' : 'emulators'}. One emulator at a time.`}
      details={(
        <>
          <ul>{rows.map((r) => <li key={r.key ?? r.name}>{r.name}{r.state === 'running' ? ' (running, restarts)' : ''}</li>)}</ul>
          {running.length > 0 && <p>GameBot stops each running emulator, saves the settings, and starts it again.</p>}
        </>
      )}
      confirmText="Apply"
      busy={busy}
      onConfirm={() => onConfirm(keys, running.length > 0)}
      onCancel={onCancel}
    />
  );
};
