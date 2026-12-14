import React from 'react';
import { Button } from '../ui/Button';
import { StatusChip } from '../ui/StatusChip';
import { isEndState, isSuccessState, type InstallJob } from '../../services/gameInstallApi';
import { NO_SELF_UPDATE_TEXT, actionText, certificateResultText, ignoredText, jobTarget, stateChip, stateText } from './installText';

export type InstallResultProps = {
  job: InstallJob;
  /** Shows the name of the emulator. On when the run has more than one job. */
  showTarget?: boolean;
  /** A click on an action button of a failed job. */
  onAction?: (action: string, job: InstallJob) => void;
  /** False for an action that this version cannot do yet. The button shows, but it is off. */
  isActionEnabled?: (action: string) => boolean;
};

/** Feature 230: the progress and the result of one install job. */
export const InstallResult: React.FC<InstallResultProps> = ({ job, showTarget = false, onAction, isActionEnabled }) => {
  const ended = isEndState(job.state);
  const success = isSuccessState(job.state);
  const version = job.installedVersionName ?? job.downloadedVersionName;
  const actions = ended && !success ? job.actions : [];
  const certificateText = success ? certificateResultText(job) : null;
  const ignored = success ? ignoredText(job.certificateCheck) : null;
  const risk = job.riskAcceptance;

  return (
    <article className="game-install-result" aria-label={`Install on ${jobTarget(job)}`} data-testid={`install-job-${job.id}`}>
      <header className="game-install-result__head">
        {showTarget && <span className="game-install-result__target">{jobTarget(job)}</span>}
        <StatusChip state={stateChip(job.state)} text={stateText(job)} />
      </header>

      {!ended && <p role="status" className="game-install-result__progress">{stateText(job)}</p>}

      {success && (
        <p role="status">
          {job.state === 'alreadyCurrent' ? 'The game is already up to date' : 'The game is installed'}
          {version ? ` (version ${version})` : ''}.
          {job.sourceType === 'googlePlay' ? ' It updates itself from Google Play.' : ''}
        </p>
      )}
      {certificateText && <p className={risk ? 'game-install-result__risk' : undefined}>{certificateText}</p>}
      {risk && (
        <dl className="ui-kv game-install-result__risk" aria-label="Risk acceptance">
          <div className="ui-kv__row"><dt className="ui-kv__label">Date</dt><dd className="ui-kv__value">{new Date(risk.acceptedAtUtc).toLocaleString()}</dd></div>
          {risk.acceptedBy && <div className="ui-kv__row"><dt className="ui-kv__label">User</dt><dd className="ui-kv__value">{risk.acceptedBy}</dd></div>}
          <div className="ui-kv__row"><dt className="ui-kv__label">Certificate of the file</dt><dd className="ui-kv__value game-install-result__text">{risk.fileSha256 || 'None'}</dd></div>
          <div className="ui-kv__row"><dt className="ui-kv__label">Trusted certificates</dt><dd className="ui-kv__value game-install-result__text">{risk.trustedSha256.length > 0 ? risk.trustedSha256.join(', ') : 'None'}</dd></div>
        </dl>
      )}
      {ignored && <p className="ui-muted">{ignored}</p>}
      {success && job.sourceType !== 'googlePlay' && <p>{NO_SELF_UPDATE_TEXT}</p>}

      {ended && !success && (
        <div role="alert" className="game-install-result__error">
          <p className="error">{job.userMessage ?? stateText(job)}</p>
          {job.fixSteps.length > 0 && (
            <ol className="game-install-result__steps">
              {job.fixSteps.map((step) => <li key={step}>{step}</li>)}
            </ol>
          )}
        </div>
      )}

      {actions.length > 0 && onAction && (
        <div className="game-install-result__actions">
          {actions.map((action) => (
            <Button key={action} variant={action === 'tryAgain' ? 'primary' : 'secondary'} onClick={() => onAction(action, job)} disabled={isActionEnabled ? !isActionEnabled(action) : false}>
              {actionText(action)}
            </Button>
          ))}
        </div>
      )}

      <details className="game-install-result__details">
        <summary>Details</summary>
        <dl className="ui-kv">
          <div className="ui-kv__row"><dt className="ui-kv__label">Emulator</dt><dd className="ui-kv__value">{job.deviceSerial}</dd></div>
          <div className="ui-kv__row"><dt className="ui-kv__label">Android name</dt><dd className="ui-kv__value">{job.packageName}</dd></div>
          {job.errorCode && <div className="ui-kv__row"><dt className="ui-kv__label">Error code</dt><dd className="ui-kv__value">{job.errorCode}</dd></div>}
          {job.details && <div className="ui-kv__row"><dt className="ui-kv__label">Android text</dt><dd className="ui-kv__value game-install-result__text">{job.details}</dd></div>}
          {job.installedVersionCode != null && <div className="ui-kv__row"><dt className="ui-kv__label">Version code</dt><dd className="ui-kv__value">{job.installedVersionCode}</dd></div>}
          {job.certificateCheck && (
            <div className="ui-kv__row"><dt className="ui-kv__label">Certificate</dt><dd className="ui-kv__value game-install-result__text">{job.certificateCheck.fileSha256}</dd></div>
          )}
        </dl>
      </details>
    </article>
  );
};
