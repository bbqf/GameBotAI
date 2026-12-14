import { apiDelete, apiGet, apiPatch, apiPost, buildApiUrl, buildAuthHeaders } from '../lib/api';

/** Feature 231: the client of the account backup API (contracts/account-backups-api.md). */

export type AccountJobKind = 'backup' | 'restore';
export type AccountConfirmation = 'rootRestart' | 'replaceAccount' | 'newerVersion';

export type AccountJobState =
  | 'queued'
  | 'startingEmulator'
  | 'checking'
  | 'enablingRoot'
  | 'stoppingGame'
  | 'copying'
  | 'savingOldFiles'
  | 'writing'
  | 'verifying'
  | 'undoing'
  | 'disablingRoot'
  | 'startingGame'
  | 'done'
  | 'failed'
  | 'cancelled'
  | 'interrupted'
  | 'interruptedNeedsAttention';

const END_STATES: ReadonlySet<string> = new Set(['done', 'failed', 'cancelled', 'interrupted', 'interruptedNeedsAttention']);
export const isAccountJobEnded = (state: string): boolean => END_STATES.has(state);

export interface AccountDataPath { location: 'private' | 'shared'; path: string; optional: boolean }

export interface AccountDataDeclaration {
  packageName: string;
  paths: AccountDataPath[];
  source: string;
  gamepackName?: string | null;
  gamepackVersion?: string | null;
}

export interface AccountEmulator {
  index?: number | null;
  name: string;
  state: string;
  deviceSerial: string;
  busyBy?: string | null;
  rootMode?: boolean | null;
}

export interface AccountEmulatorList { ldPlayerFound: boolean; items: AccountEmulator[] }

export interface PrecheckResult {
  instanceName: string;
  instanceStopped: boolean;
  gameInstalled?: boolean | null;
  targetVersionName?: string | null;
  backupVersionName?: string | null;
  needsConfirmation: AccountConfirmation[];
  blockingError?: string | null;
}

export interface AccountJob {
  id: string;
  kind: AccountJobKind;
  state: AccountJobState;
  stateText?: string | null;
  gameId?: string | null;
  packageName: string;
  gameName: string;
  instanceName: string;
  instanceIndex?: number | null;
  deviceSerial: string;
  backupId?: string | null;
  backupName?: string | null;
  confirmations: string[];
  rootChanged?: boolean;
  createdAtUtc: string;
  endedAtUtc?: string | null;
  errorCode?: string | null;
  userMessage?: string | null;
  fixSteps: string[];
  actions: string[];
  details?: string | null;
}

export interface AccountBackupFile { location: string; path: string; size: number; sha256: string }

export interface AccountBackup {
  id: string;
  name: string;
  note?: string | null;
  gameId?: string | null;
  gameName: string;
  packageName: string;
  sourceInstanceName: string;
  sourceInstanceIndex?: number | null;
  sourceDeviceSerial: string;
  gameVersionName?: string | null;
  gameVersionCode: number;
  createdAtUtc: string;
  reason: 'manual' | 'import' | string;
  importedAtUtc?: string | null;
  files: AccountBackupFile[];
}

export interface RestoreRecord {
  instanceName: string;
  packageName: string;
  backupId: string;
  backupName: string;
  restoredAtUtc: string;
  jobId: string;
}

export interface AccountBackupList { items: AccountBackup[]; lastRestores: RestoreRecord[] }

/** The target of a job: the LDPlayer index, or the device serial when the index is not known. */
export type AccountTarget = { instanceIndex: number } | { deviceSerial: string };

export const targetOf = (emulator: AccountEmulator): AccountTarget =>
  (emulator.index != null ? { instanceIndex: emulator.index } : { deviceSerial: emulator.deviceSerial });

export class AccountApiError extends Error {
  status: number;
  code: string;
  fixSteps: string[];
  actions: string[];
  jobId: string | null;
  constructor(status: number, code: string, message: string, fixSteps: string[] = [], actions: string[] = [], jobId: string | null = null) {
    super(message);
    this.status = status;
    this.code = code;
    this.fixSteps = fixSteps;
    this.actions = actions;
    this.jobId = jobId;
  }
}

const strings = (value: unknown): string[] => (Array.isArray(value) ? value.filter((v): v is string => typeof v === 'string') : []);
const listOf = <T>(value: unknown): T[] => (Array.isArray(value) ? (value as T[]) : []);

export const toAccountError = async (res: Response): Promise<AccountApiError> => {
  let body: any;
  try {
    body = await res.json();
  } catch {
    body = undefined;
  }
  const code = typeof body?.title === 'string' ? body.title : `http_${res.status}`;
  const message = typeof body?.detail === 'string' ? body.detail : `The request failed (HTTP ${res.status}).`;
  return new AccountApiError(res.status, code, message, strings(body?.fixSteps), strings(body?.actions), typeof body?.jobId === 'string' ? body.jobId : null);
};

const read = async <T>(res: Response): Promise<T> => {
  if (!res.ok) throw await toAccountError(res);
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

const BASE = '/api/account-backups';

export const listAccountDeclarations = async (): Promise<AccountDataDeclaration[]> =>
  listOf((await read<{ items: AccountDataDeclaration[] }>(await apiGet(`${BASE}/declarations`)))?.items);

export const listAccountEmulators = async (): Promise<AccountEmulatorList> => {
  const body = await read<Partial<AccountEmulatorList> | null>(await apiGet(`${BASE}/emulators`));
  return { ldPlayerFound: body?.ldPlayerFound === true, items: listOf<AccountEmulator>(body?.items) };
};

export const precheckAccountJob = async (request: { kind: AccountJobKind; gameId?: string; backupId?: string } & AccountTarget): Promise<PrecheckResult> => {
  const body = await read<PrecheckResult>(await apiPost(`${BASE}/precheck`, request));
  return { ...body, needsConfirmation: listOf<AccountConfirmation>(body?.needsConfirmation) };
};

const toJob = (body: AccountJob): AccountJob => ({ ...body, fixSteps: strings(body?.fixSteps), actions: strings(body?.actions), confirmations: strings(body?.confirmations) });

export const startAccountBackup = async (request: { gameId: string; name?: string; confirmations?: AccountConfirmation[] } & AccountTarget): Promise<AccountJob> =>
  toJob(await read<AccountJob>(await apiPost(BASE, request)));

export const startAccountRestore = async (request: { backupId: string; confirmations?: AccountConfirmation[] } & AccountTarget): Promise<AccountJob> =>
  toJob(await read<AccountJob>(await apiPost(`${BASE}/restores`, request)));

export const getAccountJob = async (id: string): Promise<AccountJob> =>
  toJob(await read<AccountJob>(await apiGet(`${BASE}/jobs/${encodeURIComponent(id)}`)));

export const cancelAccountJob = async (id: string): Promise<void> => {
  const res = await apiPost(`${BASE}/jobs/${encodeURIComponent(id)}/cancel`, undefined);
  if (!res.ok) throw await toAccountError(res);
};

export const listAccountBackups = async (filter: { gameId?: string; packageName?: string; instanceName?: string } = {}): Promise<AccountBackupList> => {
  const body = await read<Partial<AccountBackupList> | null>(await apiGet(`${BASE}${query(filter)}`));
  return { items: listOf<AccountBackup>(body?.items), lastRestores: listOf<RestoreRecord>(body?.lastRestores) };
};

/** Changes the name or the note. A note of null removes the note. A missing member is no change. */
export const updateAccountBackup = async (id: string, change: { name?: string; note?: string | null }): Promise<AccountBackup> =>
  read<AccountBackup>(await apiPatch(`${BASE}/${encodeURIComponent(id)}`, change));

export const deleteAccountBackup = async (id: string): Promise<void> => {
  const res = await apiDelete(`${BASE}/${encodeURIComponent(id)}?confirm=true`);
  if (!res.ok) throw await toAccountError(res);
};

/** Downloads the backup file. The caller shows the warning of FR-052 first. */
export const downloadAccountBackup = async (id: string): Promise<void> => {
  const res = await apiGet(`${BASE}/${encodeURIComponent(id)}/download`);
  if (!res.ok) throw await toAccountError(res);
  const blob = await res.blob();
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  const match = (res.headers.get('content-disposition') ?? '').match(/filename="?([^";]+)"?/);
  link.download = match?.[1] ?? 'account.gbaccount.zip';
  link.href = url;
  link.style.display = 'none';
  document.body.appendChild(link);
  link.click();
  document.body.removeChild(link);
  URL.revokeObjectURL(url);
};

export const importAccountBackup = async (file: File): Promise<AccountBackup> => {
  const form = new FormData();
  form.append('file', file);
  const res = await fetch(buildApiUrl(`${BASE}/import`), { method: 'POST', headers: buildAuthHeaders(false), body: form });
  return read<AccountBackup>(res);
};
