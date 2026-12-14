import React from 'react';
import { Button } from '../ui/Button';
import type { GameDto } from '../../services/games';
import type { AccountEmulator } from '../../services/accountBackupsApi';
import { emulatorKey, emulatorLabel } from './accountText';

export type BackupFormProps = {
  games: GameDto[];
  /** The games that GameBot can back up: the package name is set and a declaration exists. */
  supported: (game: GameDto) => string | null;
  gameId: string;
  onGameChange: (id: string) => void;
  emulators: AccountEmulator[] | null;
  emulator: string;
  onEmulatorChange: (key: string) => void;
  name: string;
  onNameChange: (name: string) => void;
  onBackup: () => void;
  onRefresh: () => void;
  busy: boolean;
};

/** Feature 231, US1: the game, the emulator, an optional name, and the Back up button. */
export const BackupForm: React.FC<BackupFormProps> = ({
  games, supported, gameId, onGameChange, emulators, emulator, onEmulatorChange, name, onNameChange, onBackup, onRefresh, busy
}) => {
  const game = games.find((g) => g.id === gameId);
  const reason = game ? supported(game) : null;
  return (
    <section className="ui-card-block account-backups-form" aria-label="Back up an account">
      <h2 className="account-backups__title">Back up an account</h2>
      <label className="account-backups__field">
        <span>Game</span>
        <select value={gameId} onChange={(e) => onGameChange(e.target.value)} aria-label="Game">
          <option value="">Select a game</option>
          {games.map((g) => <option key={g.id} value={g.id}>{g.name}</option>)}
        </select>
      </label>
      {reason && <p className="account-backups__hint" role="note">{reason}</p>}
      <label className="account-backups__field">
        <span>Emulator</span>
        <select value={emulator} onChange={(e) => onEmulatorChange(e.target.value)} aria-label="Emulator" disabled={emulators === null}>
          <option value="">{emulators === null ? 'Loading…' : 'Select an emulator'}</option>
          {(emulators ?? []).map((e) => <option key={emulatorKey(e)} value={emulatorKey(e)}>{emulatorLabel(e)}</option>)}
        </select>
      </label>
      <label className="account-backups__field">
        <span>Name (optional)</span>
        <input type="text" value={name} maxLength={100} onChange={(e) => onNameChange(e.target.value)} aria-label="Backup name" placeholder="Game and date" />
      </label>
      <div className="account-backups__buttons">
        <Button variant="primary" onClick={onBackup} disabled={busy || !gameId || !emulator || reason !== null}>Back up</Button>
        <Button variant="secondary" onClick={onRefresh} disabled={busy}>Refresh emulators</Button>
      </div>
    </section>
  );
};
