import { apiDelete, apiGet, apiPost, apiPut } from '../lib/api';

/** Feature 230: the client of the game install API (contracts/game-install-api.md). */

export type InstallSourceType = 'googlePlay' | 'apkPure' | 'local' | 'savedSource';

export type InstallState =
  | 'queued'
  | 'startingEmulator'
  | 'checking'
  | 'waitingForSignIn'
  | 'waitingForPlayStore'
  | 'awaitingGamepackDecision'
  | 'downloading'
  | 'verifying'
  | 'awaitingRiskDecision'
  | 'installing'
  | 'copyingExpansions'
  | 'installed'
  | 'alreadyCurrent'
  | 'failed'
  | 'cancelled'
  | 'timedOut'
  | 'interrupted';

export type InstallRunState = 'running' | 'completed' | 'cancelled' | 'interrupted';

export const END_STATES: ReadonlySet<InstallState> = new Set<InstallState>([
  'installed', 'alreadyCurrent', 'failed', 'cancelled', 'timedOut', 'interrupted'
]);

export const isEndState = (state: string): boolean => END_STATES.has(state as InstallState);
export const isSuccessState = (state: string): boolean => state === 'installed' || state === 'alreadyCurrent';

export interface TrustedGameCertificate {
  packageName: string;
  sha256: string;
  gamepackName?: string | null;
  gamepackVersion?: string | null;
  signatureStatus?: string | null;
  origin?: string | null;
}

export interface CertificateCheck {
  result: 'agrees' | 'noTrustedFingerprint' | 'differentFingerprint';
  fileSha256: string;
  fileSha1?: string | null;
  trusted: TrustedGameCertificate[];
  ignored: TrustedGameCertificate[];
  sourceLabel: string;
}

export interface RiskAcceptance {
  acceptedBy?: string | null;
  acceptedAtUtc: string;
  checkResult: string;
  fileSha256: string;
  trustedSha256: string[];
}

export interface InstallJob {
  id: string;
  runId: string;
  order: number;
  gameId: string;
  gameName: string;
  packageName: string;
  instanceIndex?: number | null;
  instanceName?: string | null;
  deviceSerial: string;
  sourceType: InstallSourceType;
  fileNames: string[];
  savedSourceId?: string | null;
  timeoutMinutes: number;
  state: InstallState;
  stateText?: string | null;
  downloadedVersionName?: string | null;
  installedVersionName?: string | null;
  installedVersionCode?: number | null;
  certificateCheck?: CertificateCheck | null;
  riskAcceptance?: RiskAcceptance | null;
  decisionDeadlineUtc?: string | null;
  offeredGamepack?: { name: string; version: string } | null;
  signInDeadlineUtc?: string | null;
  errorCode?: string | null;
  userMessage?: string | null;
  fixSteps: string[];
  actions: string[];
  details?: string | null;
  startedBy?: string | null;
  createdAtUtc: string;
  endedAtUtc?: string | null;
}

export interface InstallRunSummary {
  installed: number;
  upToDate: number;
  failed: number;
  cancelled: number;
  total: number;
}

export interface InstallRun {
  id: string;
  gameId: string;
  sourceType: InstallSourceType;
  jobIds: string[];
  state: InstallRunState;
  summary: InstallRunSummary;
  createdAtUtc: string;
  endedAtUtc?: string | null;
}

export interface InstallRunView {
  run: InstallRun;
  jobs: InstallJob[];
}

export interface EmulatorInstance {
  index?: number | null;
  name: string;
  state: 'running' | 'stopped';
  deviceSerial: string;
  busyBy?: string | null;
}

export interface EmulatorList {
  ldPlayerFound: boolean;
  items: EmulatorInstance[];
}

export interface InstallStatus {
  gameId: string;
  instanceIndex?: number | null;
  instanceName?: string | null;
  deviceSerial: string;
  deviceState: string;
  installed?: boolean | null;
  installedVersionName?: string | null;
  installedVersionCode?: number | null;
  installSource: 'googlePlay' | 'apkPure' | 'local' | 'savedSource' | 'unknown';
  installedAtUtc?: string | null;
  hasPlayStore?: boolean | null;
  hasGoogleAccount?: boolean | null;
  hasTrustedCertificate: boolean;
  activeJobId?: string | null;
  activeRunId?: string | null;
}

/** One file of the package folder (Advanced). */
export interface PackageFolderEntry {
  fileName: string;
  kind: 'apk' | 'apkm' | 'xapk';
  sizeBytes: number;
  modifiedAtUtc: string;
  packageName?: string | null;
  versionName?: string | null;
  versionCode?: number | null;
  splitName?: string | null;
  readError?: string | null;
}

export interface PackageFolderListing {
  folder: string;
  files: PackageFolderEntry[];
}

/** A saved external source (Advanced). */
export interface InstallSource {
  id: string;
  name: string;
  downloadUrl: string;
  packageName: string;
  certificateSha256?: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface InstallSourceInput {
  name: string;
  downloadUrl: string;
  packageName: string;
  certificateSha256?: string | null;
}

export interface StartInstallRequest {
  gameId: string;
  instanceIndexes?: number[];
  deviceSerials?: string[];
  sourceType: InstallSourceType;
  fileNames?: string[];
  savedSourceId?: string;
  timeoutMinutes?: number;
}

/** An error answer of an install route: problem details with the code in `title`. */
export class InstallApiError extends Error {
  status: number;
  code: string;
  fixSteps: string[];
  actions: string[];
  runId: string | null;
  constructor(status: number, code: string, message: string, fixSteps: string[] = [], actions: string[] = [], runId: string | null = null) {
    super(message);
    this.status = status;
    this.code = code;
    this.fixSteps = fixSteps;
    this.actions = actions;
    this.runId = runId;
  }
}

const readJson = async (res: Response): Promise<any> => {
  try {
    return await res.json();
  } catch {
    return undefined;
  }
};

const strings = (value: unknown): string[] => (Array.isArray(value) ? value.filter((v): v is string => typeof v === 'string') : []);

export const toInstallError = async (res: Response): Promise<InstallApiError> => {
  const body = await readJson(res);
  const code = typeof body?.title === 'string' ? body.title : `http_${res.status}`;
  const message = typeof body?.detail === 'string' ? body.detail : `The request failed (HTTP ${res.status}).`;
  return new InstallApiError(res.status, code, message, strings(body?.fixSteps), strings(body?.actions), typeof body?.runId === 'string' ? body.runId : null);
};

const read = async <T>(res: Response): Promise<T> => {
  if (!res.ok) throw await toInstallError(res);
  return (await res.json()) as T;
};

const query = (values: Record<string, string | number | undefined | null>): string => {
  const params = new URLSearchParams();
  Object.entries(values).forEach(([key, value]) => {
    if (value !== undefined && value !== null && value !== '') params.set(key, String(value));
  });
  const text = params.toString();
  return text ? `?${text}` : '';
};

// An answer of an unexpected form (for example from an older service) gives empty lists, not a crash of the page.
const listOf = <T>(value: unknown): T[] => (Array.isArray(value) ? (value as T[]) : []);

const toRunView = (body: Partial<InstallRunView> | null | undefined): InstallRunView =>
  ({ ...(body ?? {}), run: body?.run as InstallRun, jobs: listOf<InstallJob>(body?.jobs) });

export const listInstallEmulators = async (): Promise<EmulatorList> => {
  const body = await read<Partial<EmulatorList> | null>(await apiGet('/api/installs/emulators'));
  return { ldPlayerFound: body?.ldPlayerFound === true, items: listOf<EmulatorInstance>(body?.items) };
};

export const startInstall = async (request: StartInstallRequest): Promise<InstallRunView> =>
  toRunView(await read<Partial<InstallRunView>>(await apiPost('/api/installs', request)));

export const getInstallRun = async (runId: string): Promise<InstallRunView> =>
  toRunView(await read<Partial<InstallRunView>>(await apiGet(`/api/installs/runs/${encodeURIComponent(runId)}`)));

export const cancelInstallRun = async (runId: string): Promise<void> => {
  const res = await apiPost(`/api/installs/runs/${encodeURIComponent(runId)}/cancel`, undefined);
  if (!res.ok) throw await toInstallError(res);
};

export const getInstall = async (id: string): Promise<InstallJob> =>
  read<InstallJob>(await apiGet(`/api/installs/${encodeURIComponent(id)}`));

export const cancelInstall = async (id: string): Promise<void> => {
  const res = await apiPost(`/api/installs/${encodeURIComponent(id)}/cancel`, undefined);
  if (!res.ok) throw await toInstallError(res);
};

export const listInstalls = async (filter: { limit?: number; gameId?: string; deviceSerial?: string; runId?: string } = {}): Promise<InstallJob[]> => {
  const body = await read<{ items: InstallJob[] }>(await apiGet(`/api/installs${query(filter)}`));
  return listOf(body?.items);
};

/**
 * Gets a picture of the emulator screen during an install, as an object address for an img element. The caller must
 * free the address with URL.revokeObjectURL. Null when the server has no picture now.
 */
export const getInstallScreenUrl = async (id: string): Promise<string | null> => {
  const res = await apiGet(`/api/installs/${encodeURIComponent(id)}/screen`);
  if (res.status === 503) return null;
  if (!res.ok) throw await toInstallError(res);
  return URL.createObjectURL(await res.blob());
};

/** Installs the file with the certificate warning anyway (FR-034). The body must have acceptRisk: true (FR-036). */
export const acceptInstallRisk = async (id: string): Promise<InstallJob> =>
  read<InstallJob>(await apiPost(`/api/installs/${encodeURIComponent(id)}/accept-risk`, { acceptRisk: true }));

/** The answer to the gamepack offer (FR-039). */
export const answerGamepackOffer = async (id: string, getGamepack: boolean): Promise<InstallJob> =>
  read<InstallJob>(await apiPost(`/api/installs/${encodeURIComponent(id)}/gamepack-decision`, { getGamepack }));

/** The trusted certificates of a game, read only. */
export const listTrustedCertificates = async (packageName?: string): Promise<TrustedGameCertificate[]> => {
  const body = await read<{ items: TrustedGameCertificate[] }>(await apiGet(`/api/installs/trusted-certificates${query({ packageName })}`));
  return listOf(body?.items);
};

export const listPackageFiles = async (): Promise<PackageFolderListing> => {
  const body = await read<Partial<PackageFolderListing> | null>(await apiGet('/api/installs/package-files'));
  return { folder: body?.folder ?? '', files: listOf<PackageFolderEntry>(body?.files) };
};

export const listInstallSources = async (): Promise<InstallSource[]> => {
  const body = await read<{ items: InstallSource[] }>(await apiGet('/api/installs/sources'));
  return listOf(body?.items);
};

export const createInstallSource = async (input: InstallSourceInput): Promise<InstallSource> =>
  read<InstallSource>(await apiPost('/api/installs/sources', input));

export const updateInstallSource = async (id: string, input: InstallSourceInput): Promise<InstallSource> =>
  read<InstallSource>(await apiPut(`/api/installs/sources/${encodeURIComponent(id)}`, input));

export const deleteInstallSource = async (id: string): Promise<void> => {
  const res = await apiDelete(`/api/installs/sources/${encodeURIComponent(id)}`);
  if (!res.ok) throw await toInstallError(res);
};

export const getInstallStatus = async (gameId: string, target: { instanceIndex?: number | null; deviceSerial?: string }): Promise<InstallStatus> =>
  read<InstallStatus>(await apiGet(`/api/installs/status${query({ gameId, instanceIndex: target.instanceIndex, deviceSerial: target.deviceSerial })}`));
