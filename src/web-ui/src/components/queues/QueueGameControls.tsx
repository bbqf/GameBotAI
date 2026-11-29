import React, { useEffect, useState } from 'react';
import { GameDto, listGames } from '../../services/games';

type QueueGameControlsProps = {
  linkedGameId: string | null;
  linkedGameName: string | null;
  /** Called with the ID of the chosen game. The link call runs at once. */
  onLink: (gameId: string) => void;
};

/**
 * The Game field of the settings form (feature 210). The select links the queue to a game when the operator chooses
 * one. The Unlink game item of the detail menu removes the link.
 */
export const QueueGameControls: React.FC<QueueGameControlsProps> = ({ linkedGameId, linkedGameName, onLink }) => {
  const [games, setGames] = useState<GameDto[]>([]);
  const [error, setError] = useState<string | undefined>(undefined);

  useEffect(() => {
    let cancelled = false;
    listGames()
      .then((data) => { if (!cancelled) { setGames(data); setError(undefined); } })
      .catch((err: unknown) => { if (!cancelled) { setGames([]); setError(err instanceof Error ? err.message : 'Failed to load games'); } });
    return () => { cancelled = true; };
  }, []);

  // A linked game that the list does not hold (for example a game that is removed) stays visible as an option.
  const options = linkedGameId && !games.some((g) => g.id === linkedGameId)
    ? [...games, { id: linkedGameId, name: linkedGameName ?? linkedGameId } as GameDto]
    : games;

  return (
    <div className="field">
      <label htmlFor="queue-game">Game</label>
      <select
        id="queue-game"
        value={linkedGameId ?? ''}
        onChange={(e) => { if (e.target.value) onLink(e.target.value); }}
      >
        <option value="" disabled>{games.length === 0 && !error ? 'No games configured yet.' : 'Select a game…'}</option>
        {options.map((g) => <option key={g.id} value={g.id}>{g.name}</option>)}
      </select>
      {error && <div className="field-error" role="alert">{error}</div>}
    </div>
  );
};
