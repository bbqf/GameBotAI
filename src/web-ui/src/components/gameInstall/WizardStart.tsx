import React from 'react';
import { Button } from '../ui/Button';
import { CheckboxList } from '../ui/CheckboxList';
import type { GameDto } from '../../services/games';
import type { EmulatorInstance, EmulatorList } from '../../services/gameInstallApi';
import { NO_SELF_UPDATE_TEXT, WITHOUT_GOOGLE_TEXT } from './installText';

/** The key of an emulator in the selection: the LDPlayer index, or the serial when GameBot does not know LDPlayer. */
export const emulatorKey = (item: Pick<EmulatorInstance, 'index' | 'deviceSerial'>): string =>
  item.index != null ? `i:${item.index}` : `s:${item.deviceSerial}`;

const emulatorLabel = (item: EmulatorInstance): string => {
  const state = item.state === 'running' ? 'running' : 'stopped';
  const busy = item.busyBy ? ` · used by ${item.busyBy}` : '';
  return `${item.name} (${state}${busy})`;
};

export type WizardStartProps = {
  games: GameDto[];
  gameId: string;
  onGameChange: (gameId: string) => void;
  emulators: EmulatorList | null;
  selected: Set<string>;
  onSelectedChange: (next: Set<string>) => void;
  statusLines: string[];
  onStart: () => void;
  onRefresh: () => void;
  starting: boolean;
  disabled: boolean;
  /** The text of the time limit field, in minutes. */
  timeoutText: string;
  onTimeoutChange: (text: string) => void;
  /** US2: starts the install from APKPure. */
  onStartWithoutGoogle?: () => void;
  /** US2: shows the Update action for a game that was not installed from Google Play (FR-023). */
  onUpdate?: () => void;
};

/** The time limit in minutes, or null when the text is not a whole number from 1 to 180 (FR-014). */
export const parseTimeout = (text: string): number | null => {
  if (!/^\d{1,3}$/.test(text.trim())) return null;
  const value = Number(text.trim());
  return value >= 1 && value <= 180 ? value : null;
};

/** Feature 230: the first step of the wizard: the game and the emulators. */
export const WizardStart: React.FC<WizardStartProps> = ({
  games, gameId, onGameChange, emulators, selected, onSelectedChange, statusLines, onStart, onRefresh, starting, disabled, timeoutText, onTimeoutChange,
  onStartWithoutGoogle, onUpdate
}) => {
  const items = emulators?.items ?? [];
  const noEmulator = emulators !== null && items.length === 0;
  const game = games.find((g) => g.id === gameId);
  const noPackage = game !== undefined && !game.packageName?.trim();
  const timeoutOk = parseTimeout(timeoutText) !== null;
  const canStartAny = !disabled && !starting && game !== undefined && !noPackage && selected.size > 0;
  const canStart = canStartAny && timeoutOk;

  return (
    <section className="ui-card-block game-install-start" aria-label="Install the game">
      <label className="game-install__field">
        <span>Game</span>
        <select value={gameId} onChange={(e) => onGameChange(e.target.value)} disabled={disabled} aria-label="Game">
          {games.length !== 1 && <option value="">Select a game</option>}
          {games.map((g) => <option key={g.id} value={g.id}>{g.name}</option>)}
        </select>
      </label>
      {noPackage && (
        <p className="error" role="alert">GameBot does not know the Android name of this game. Set it on the Games page first.</p>
      )}

      {emulators === null && <p className="ui-muted" role="status">Looking for emulators…</p>}
      {noEmulator && emulators?.ldPlayerFound && (
        <div role="alert">
          <p className="error">LDPlayer has no emulator.</p>
          <p>Make an emulator in the LDPlayer Multi-Instance Manager. Then click Refresh.</p>
        </div>
      )}
      {noEmulator && emulators && !emulators.ldPlayerFound && (
        <div role="alert">
          <p className="error">GameBot did not find LDPlayer or a running emulator.</p>
          <p>Install LDPlayer 9 and start it. Then click Refresh.</p>
        </div>
      )}
      {items.length > 0 && (
        <CheckboxList
          ariaLabel="Emulators"
          title="Emulators"
          items={items.map((item) => ({ id: emulatorKey(item), label: emulatorLabel(item) }))}
          selected={selected}
          onChange={onSelectedChange}
          disabled={disabled}
          testId="install-emulators"
        />
      )}

      {statusLines.length > 0 && (
        <ul className="game-install-start__status" aria-label="Emulator status">
          {statusLines.map((line) => <li key={line}>{line}</li>)}
        </ul>
      )}
      {onUpdate && (
        <div className="game-install-start__update">
          <p>{NO_SELF_UPDATE_TEXT}</p>
          <Button variant="secondary" icon="download" onClick={onUpdate} disabled={!canStartAny}>Update</Button>
        </div>
      )}

      <details className="game-install-start__details">
        <summary>Details</summary>
        <label className="game-install__field">
          <span>Time limit (minutes)</span>
          <input
            type="number"
            min={1}
            max={180}
            step={1}
            value={timeoutText}
            onChange={(e) => onTimeoutChange(e.target.value)}
            disabled={disabled}
            aria-invalid={!timeoutOk}
          />
        </label>
        {!timeoutOk && <p className="error" role="alert">Enter a whole number from 1 to 180.</p>}
      </details>

      <div className="game-install__buttons">
        <Button variant="primary" icon="download" onClick={onStart} disabled={!canStart}>
          {starting ? 'Starting…' : 'Install the game'}
        </Button>
        <Button variant="secondary" icon="reload" onClick={onRefresh} disabled={disabled}>Refresh</Button>
      </div>

      {onStartWithoutGoogle && (
        <details className="game-install-start__other">
          <summary>Other ways to install</summary>
          <p>{WITHOUT_GOOGLE_TEXT}</p>
          <Button variant="secondary" onClick={onStartWithoutGoogle} disabled={!canStartAny}>Install without Google</Button>
        </details>
      )}
    </section>
  );
};
