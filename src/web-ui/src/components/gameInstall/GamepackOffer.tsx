import React from 'react';
import { Button } from '../ui/Button';
import type { InstallJob } from '../../services/gameInstallApi';
import { remainingText, useNow } from './countdown';

export type GamepackOfferProps = {
  job: InstallJob;
  onAnswer: (getGamepack: boolean) => void;
  busy?: boolean;
};

/** Feature 230 (US2, FR-039): the offer to get the gamepack from the catalog before "Install without Google". */
export const GamepackOffer: React.FC<GamepackOfferProps> = ({ job, onAnswer, busy = false }) => {
  const now = useNow();
  const left = remainingText(job.decisionDeadlineUtc, now);
  const pack = job.offeredGamepack;

  return (
    <section className="ui-card-block game-install-offer" aria-label="Game data from the catalog">
      <h2 className="game-install__title">Get the game data first?</h2>
      <p>GameBot can check the game file with the game data from the catalog.</p>
      {pack && <p className="ui-muted">Gamepack: {pack.name} {pack.version}</p>}
      {left && <p role="timer">Time left to decide: {left}.</p>}
      <div className="game-install__buttons">
        <Button variant="primary" onClick={() => onAnswer(true)} disabled={busy}>Get the gamepack first</Button>
        <Button variant="secondary" onClick={() => onAnswer(false)} disabled={busy}>Continue without it</Button>
      </div>
    </section>
  );
};
