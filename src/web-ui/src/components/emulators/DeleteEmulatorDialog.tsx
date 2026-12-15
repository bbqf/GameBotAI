import React from 'react';
import { ConfirmDialog } from '../ui/ConfirmDialog';
import type { EmulatorQueueRef, EmulatorRow } from '../../services/emulatorsApi';

export type DeleteEmulatorDialogProps = {
  row: EmulatorRow | null;
  busy: boolean;
  /** The queues that the server names in a "used by queues" error. They stop the delete. */
  blockingQueues: EmulatorQueueRef[];
  /** True when the last delete failed at the backup step. Then the operator can skip the backup. */
  canSkipBackup: boolean;
  onConfirm: (skipBackup: boolean) => void;
  onCancel: () => void;
};

/** Feature 234: the delete dialog. It says that GameBot backs up the account first. */
export const DeleteEmulatorDialog: React.FC<DeleteEmulatorDialogProps> = ({ row, busy, blockingQueues, canSkipBackup, onConfirm, onCancel }) => {
  const [skip, setSkip] = React.useState(false);
  const queues = blockingQueues.length > 0 ? blockingQueues : (row?.queues ?? []);
  const blocked = queues.length > 0;
  return (
    <ConfirmDialog
      open={row !== null}
      title={row ? `Delete ${row.name}?` : 'Delete'}
      message={blocked
        ? 'These queues use this emulator. Change or delete the queues first.'
        : 'GameBot backs up the game account first, then stops and deletes the emulator. You cannot undo this.'}
      details={(
        <>
          {blocked && <ul>{queues.map((q) => <li key={q.id}>{q.name}</li>)}</ul>}
          {!blocked && canSkipBackup && (
            <label className="emulators__check">
              <input type="checkbox" checked={skip} onChange={(e) => setSkip(e.target.checked)} />
              <span>Delete without a backup</span>
            </label>
          )}
        </>
      )}
      confirmText="Delete"
      danger
      busy={busy}
      confirmDisabled={blocked}
      onConfirm={() => onConfirm(skip)}
      onCancel={onCancel}
    />
  );
};
