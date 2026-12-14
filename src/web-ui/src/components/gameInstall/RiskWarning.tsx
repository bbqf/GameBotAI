import React, { useState } from 'react';
import { Button } from '../ui/Button';
import type { InstallJob } from '../../services/gameInstallApi';
import { remainingText, useNow } from './countdown';
import { ignoredText } from './installText';

export const RISK_DANGER_TEXT =
  'It can be a changed game with malware. Malware in the emulator can steal your game account and attack your computer.';

const causeText = (job: InstallJob): string =>
  job.certificateCheck?.result === 'differentFingerprint'
    ? 'The certificate of the file is not the certificate of the original game.'
    : 'GameBot has no trusted certificate of the original game. It cannot check the file.';

export type RiskWarningProps = {
  job: InstallJob;
  onAccept: () => void;
  onCancel: () => void;
  busy?: boolean;
};

/**
 * Feature 230 (US2, FR-033, FR-034): the warning before GameBot installs a file whose certificate it cannot confirm.
 * **Install anyway** is on only after the user marks "I understand the risk".
 */
export const RiskWarning: React.FC<RiskWarningProps> = ({ job, onAccept, onCancel, busy = false }) => {
  const [understood, setUnderstood] = useState(false);
  const now = useNow();
  const left = remainingText(job.decisionDeadlineUtc, now);
  const check = job.certificateCheck;
  const ignored = ignoredText(check);

  return (
    <section className="ui-card-block game-install-risk" role="alertdialog" aria-label="Warning about the game file">
      <h2 className="game-install__title">Warning: GameBot cannot confirm this game file</h2>
      <p className="game-install-risk__cause">{causeText(job)}</p>
      <p className="game-install-risk__danger"><strong>{RISK_DANGER_TEXT}</strong></p>
      {ignored && <p>{ignored}</p>}
      {left && <p role="timer">Time left to decide: {left}. After that, GameBot cancels the install.</p>}

      <details className="game-install-result__details">
        <summary>Details</summary>
        <dl className="ui-kv">
          <div className="ui-kv__row"><dt className="ui-kv__label">Source</dt><dd className="ui-kv__value">{check?.sourceLabel ?? job.sourceType}</dd></div>
          <div className="ui-kv__row"><dt className="ui-kv__label">Certificate of the file</dt><dd className="ui-kv__value game-install-result__text">{check?.fileSha256 || 'The file has no certificate.'}</dd></div>
          <div className="ui-kv__row">
            <dt className="ui-kv__label">Trusted certificates</dt>
            <dd className="ui-kv__value game-install-result__text">
              {check && check.trusted.length > 0 ? check.trusted.map((t) => <div key={t.sha256 + (t.gamepackName ?? '')}>{t.sha256}{t.gamepackName ? ` (${t.gamepackName})` : ''}</div>) : 'None'}
            </dd>
          </div>
        </dl>
      </details>

      <label className="game-install-risk__check">
        <input type="checkbox" checked={understood} onChange={(e) => setUnderstood(e.target.checked)} disabled={busy} />
        <span>I understand the risk</span>
      </label>

      <div className="game-install__buttons">
        <Button variant="danger" onClick={onAccept} disabled={!understood || busy}>Install anyway</Button>
        <Button variant="secondary" onClick={onCancel} disabled={busy}>Cancel</Button>
      </div>
    </section>
  );
};
