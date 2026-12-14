import React from 'react';
import { ConfirmDialog } from '../ui/ConfirmDialog';
import { rootRestartText } from './accountText';

export type ConfirmRootRestartProps = {
  /** The instance name, or null when the dialog is closed. */
  instanceName: string | null;
  onContinue: () => void;
  onCancel: () => void;
};

/** Feature 231, FR-012: GameBot asks each time before it changes root access and restarts the emulator. */
export const ConfirmRootRestart: React.FC<ConfirmRootRestartProps> = ({ instanceName, onContinue, onCancel }) => (
  <ConfirmDialog
    open={instanceName !== null}
    title="Root access"
    message={rootRestartText(instanceName ?? '')}
    details="GameBot needs root access to read the game data. After the operation, GameBot sets root access back to off. The game on the emulator stops during the restarts."
    confirmText="Continue"
    cancelText="Cancel"
    onConfirm={onContinue}
    onCancel={onCancel}
  />
);
