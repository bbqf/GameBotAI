import React from 'react';
import { StatusChip } from '../ui/StatusChip';
import type { InstallJob } from '../../services/gameInstallApi';
import { jobTarget, stateChip, stateText } from './installText';

const SOURCE_TEXT: Record<string, string> = {
  googlePlay: 'Google Play',
  apkPure: 'Without Google',
  local: 'Game file folder',
  savedSource: 'Saved source'
};

export type InstallHistoryProps = {
  jobs: InstallJob[];
  error?: string | null;
};

/** Feature 230: the last 20 installs. */
export const InstallHistory: React.FC<InstallHistoryProps> = ({ jobs, error }) => (
  <section className="ui-card-block game-install-history" aria-label="Last installs">
    <h2 className="game-install__title">Last installs</h2>
    {error && <p className="error" role="alert">{error}</p>}
    {!error && jobs.length === 0 && <p className="ui-muted">No install yet.</p>}
    {jobs.length > 0 && (
      <ul className="game-install-history__list">
        {jobs.map((job) => (
          <li key={job.id} className="game-install-history__row">
            <div className="game-install-history__main">
              <span className="game-install-history__game">{job.gameName || job.gameId}</span>
              <span className="ui-muted">{jobTarget(job)} · {SOURCE_TEXT[job.sourceType] ?? job.sourceType}</span>
              <span className="ui-muted">{new Date(job.createdAtUtc).toLocaleString()}</span>
            </div>
            <StatusChip state={stateChip(job.state)} text={stateText(job)} />
          </li>
        ))}
      </ul>
    )}
  </section>
);
