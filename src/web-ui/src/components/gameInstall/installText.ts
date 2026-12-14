import type { ChipState } from '../ui/StatusChip';
import type { CertificateCheck, InstallJob, InstallRunSummary, InstallStatus } from '../../services/gameInstallApi';

/** Feature 230: the simple words of the game install page. */

export const STATE_TEXT: Record<string, string> = {
  queued: 'Waiting for its turn',
  startingEmulator: 'Starting the emulator…',
  checking: 'Checking the emulator…',
  waitingForSignIn: 'Waiting for you to sign in to Google in the emulator',
  waitingForPlayStore: 'The Play Store installs the game…',
  awaitingGamepackDecision: 'Waiting for your decision about the game data',
  downloading: 'Downloading the game…',
  verifying: 'Checking the game file…',
  awaitingRiskDecision: 'Waiting for your decision about the warning',
  installing: 'Installing the game…',
  copyingExpansions: 'Copying the game data…',
  installed: 'Installed',
  alreadyCurrent: 'Already up to date',
  failed: 'Failed',
  cancelled: 'Cancelled',
  timedOut: 'Stopped: it took too long',
  interrupted: 'Stopped: GameBot restarted'
};

export const stateText = (job: Pick<InstallJob, 'state' | 'stateText'>): string =>
  job.stateText?.trim() ? job.stateText : STATE_TEXT[job.state] ?? job.state;

export const stateChip = (state: string): ChipState => {
  if (state === 'installed' || state === 'alreadyCurrent') return 'done';
  if (state === 'failed' || state === 'timedOut' || state === 'interrupted') return 'failed';
  if (state === 'cancelled') return 'stopped';
  if (state === 'queued') return 'paused';
  return 'running';
};

export const ACTION_TEXT: Record<string, string> = {
  tryAgain: 'Try again',
  installWithoutGoogle: 'Install without Google',
  installFromGooglePlay: 'Install from Google Play',
  openPlayStore: 'Open the Play Store',
  openAdvanced: 'Advanced',
  getGamepack: 'Get the game data',
  acceptRisk: 'Install anyway'
};

export const actionText = (action: string): string => ACTION_TEXT[action] ?? action;

export const jobTarget = (job: Pick<InstallJob, 'instanceName' | 'deviceSerial'>): string => job.instanceName ?? job.deviceSerial;

/** "Installed on 2 of 3 emulators", with the failed and cancelled counts when there are some. */
export const summaryText = (summary: InstallRunSummary): string => {
  const done = summary.installed + summary.upToDate;
  const noun = summary.total === 1 ? 'emulator' : 'emulators';
  const parts = [`Installed on ${done} of ${summary.total} ${noun}.`];
  if (summary.failed > 0) parts.push(`${summary.failed} failed.`);
  if (summary.cancelled > 0) parts.push(`${summary.cancelled} cancelled.`);
  return parts.join(' ');
};

export const NO_SELF_UPDATE_TEXT = 'This game does not update itself. Click Update when the game asks for a new version.';
export const WITHOUT_GOOGLE_TEXT = 'The game then does not update itself from Google Play.';

/** The text about gamepacks whose fingerprints GameBot did not use (FR-031), or null. */
export const ignoredText = (check: CertificateCheck | null | undefined): string | null => {
  const names = [...new Set((check?.ignored ?? []).map((i) => i.gamepackName).filter((n): n is string => !!n))];
  if (names.length === 0) return null;
  return `GameBot did not use the certificates of these gamepacks, because they do not come from the catalog and have no valid signature: ${names.join(', ')}.`;
};

/** The certificate text of a successful install that is not from Google Play (FR-032, FR-037), or null. */
export const certificateResultText = (job: InstallJob): string | null => {
  if (job.riskAcceptance) return 'Installed with your risk acceptance.';
  const check = job.certificateCheck;
  if (check?.result !== 'agrees') return null;
  const pack = check.trusted.find((t) => t.sha256 === check.fileSha256)?.gamepackName ?? check.trusted[0]?.gamepackName;
  return `The file is the original game. Its certificate agrees with the certificate in the gamepack${pack ? ` ${pack}` : ''}.`;
};

/** True when the status allows the Update action: the game is installed, and not from Google Play (FR-023). */
export const canUpdate = (status: InstallStatus | null): boolean =>
  !!status && status.installed === true && status.installSource !== 'googlePlay' && status.installSource !== 'unknown';

/** The status of one emulator in simple words. */
export const statusLines = (status: InstallStatus): string[] => {
  const lines: string[] = [];
  if (status.deviceState !== 'device') {
    lines.push('The emulator is not running. GameBot starts it when the install starts.');
    return lines;
  }
  if (status.installed) {
    lines.push(`The game is installed${status.installedVersionName ? ` (version ${status.installedVersionName})` : ''}.`);
  } else if (status.installed === false) {
    lines.push('The game is not installed.');
  }
  if (status.hasPlayStore === false) lines.push('This emulator has no Play Store.');
  else if (status.hasGoogleAccount === false) lines.push('No Google account is signed in. The install asks you to sign in.');
  else if (status.hasGoogleAccount) lines.push('A Google account is signed in.');
  return lines;
};
