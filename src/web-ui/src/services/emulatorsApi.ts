import { apiDelete, apiGet, apiPost, apiPut } from '../lib/api';

/** Feature 234: the client of the emulator management API (contracts/emulators-api.md). */

const BASE = '/api/emulators';

export type EmulatorSettings = {
  width?: number | null;
  height?: number | null;
  dpi?: number | null;
  cpuCores?: number | null;
  memoryMb?: number | null;
  frameRate?: number | null;
  lockWindow?: boolean | null;
  autoRotate?: boolean | null;
  root?: boolean | null;
};

export type SettingDifference = { name: string; actual: string; expected: string };

export type EmulatorQueueRef = { id: string; name: string; running: boolean };

export type EmulatorJobState = 'waiting' | 'running' | 'done' | 'failed' | 'skipped';
export type EmulatorJobKind = 'create' | 'copy' | 'delete' | 'apply-recommended';

export type EmulatorJob = {
  id: string;
  kind: EmulatorJobKind;
  typeId: string;
  instanceIndex?: number | null;
  instanceName: string;
  state: EmulatorJobState;
  step?: string | null;
  errorCode?: string | null;
  errorText?: string | null;
  backupResult?: string | null;
  backupIds?: string[];
  batchId?: string | null;
  dismissed?: boolean;
};

export type EmulatorRowState = 'running' | 'stopped' | 'waiting' | 'creating' | 'deleting' | 'failed';

export type EmulatorRow = {
  key?: string | null;
  typeId: string;
  typeName: string;
  index?: number | null;
  name: string;
  state: EmulatorRowState;
  deviceSerial?: string | null;
  settings: EmulatorSettings;
  effectiveFrameRate?: number | null;
  differences: SettingDifference[];
  queues: EmulatorQueueRef[];
  busyBy?: string | null;
  rootLocked: boolean;
  lastJob?: EmulatorJob | null;
};

export type EmulatorList = {
  anyTypeAvailable: boolean;
  items: EmulatorRow[];
  recommendedCount: number;
  notRecommendedCount: number;
};

export type EmulatorLimits = {
  allowedMemoryMb: number[];
  allowedFrameRates: number[];
  cpuCoresMin: number;
  cpuCoresMax: number;
  dpiMin: number;
  dpiMax: number;
  sizeMin: number;
  sizeMax: number;
  nameMaxLength: number;
  nameForbiddenCharacters: string;
};

export type EmulatorTypeInfo = {
  typeId: string;
  name: string;
  available: boolean;
  version?: string | null;
  capabilities: string[];
  limits: EmulatorLimits;
};

export type EmulatorTypes = { items: EmulatorTypeInfo[]; hostCpuCores: number; hostMemoryMb: number };

export type RecommendedSettings = { typeId: string; settings: EmulatorSettings; defaults: EmulatorSettings; isDefault: boolean };

export type CreateEmulatorRequest = { typeId?: string; name: string; copyFromKey?: string; applyRecommended: boolean };

/** An error of the emulator API: the problem details with the field texts and the queues. */
export class EmulatorApiError extends Error {
  status: number;
  code: string;
  fixSteps: string[];
  fields: Record<string, string>;
  queues: EmulatorQueueRef[];

  constructor(status: number, code: string, message: string, fixSteps: string[] = [], fields: Record<string, string> = {}, queues: EmulatorQueueRef[] = []) {
    super(message);
    this.name = 'EmulatorApiError';
    this.status = status;
    this.code = code;
    this.fixSteps = fixSteps;
    this.fields = fields;
    this.queues = queues;
  }
}

const strings = (value: unknown): string[] => (Array.isArray(value) ? value.filter((v): v is string => typeof v === 'string') : []);

export const toEmulatorError = async (res: Response): Promise<EmulatorApiError> => {
  let body: Record<string, unknown> | null = null;
  try {
    body = (await res.json()) as Record<string, unknown>;
  } catch {
    body = null;
  }
  const code = typeof body?.title === 'string' ? body.title : 'error';
  const detail = typeof body?.detail === 'string' && body.detail ? body.detail : `The request failed (${res.status}).`;
  const fields = body?.fields && typeof body.fields === 'object' ? (body.fields as Record<string, string>) : {};
  const queues = Array.isArray(body?.queues) ? (body.queues as EmulatorQueueRef[]) : [];
  return new EmulatorApiError(res.status, code, detail, strings(body?.fixSteps), fields, queues);
};

const read = async <T>(res: Response): Promise<T> => {
  if (!res.ok) throw await toEmulatorError(res);
  return (await res.json()) as T;
};

const done = async (res: Response): Promise<void> => {
  if (!res.ok) throw await toEmulatorError(res);
};

export const listEmulators = async (): Promise<EmulatorList> => {
  const body = await read<Partial<EmulatorList>>(await apiGet(BASE));
  return {
    anyTypeAvailable: body.anyTypeAvailable === true,
    items: Array.isArray(body.items) ? body.items : [],
    recommendedCount: body.recommendedCount ?? 0,
    notRecommendedCount: body.notRecommendedCount ?? 0
  };
};

export const listEmulatorTypes = async (): Promise<EmulatorTypes> => {
  const body = await read<Partial<EmulatorTypes> | null>(await apiGet(`${BASE}/types`));
  return { items: Array.isArray(body?.items) ? body.items : [], hostCpuCores: body?.hostCpuCores ?? 0, hostMemoryMb: body?.hostMemoryMb ?? 0 };
};

export const changeEmulatorSettings = async (key: string, settings: EmulatorSettings, confirmRestart: boolean): Promise<EmulatorRow> =>
  read<EmulatorRow>(await apiPut(`${BASE}/${encodeURIComponent(key)}/settings`, { settings, confirmRestart }));

export const startEmulator = async (key: string): Promise<void> => done(await apiPost(`${BASE}/${encodeURIComponent(key)}/start`, undefined));

export const stopEmulator = async (key: string, confirm: boolean): Promise<void> =>
  done(await apiPost(`${BASE}/${encodeURIComponent(key)}/stop${confirm ? '?confirm=true' : ''}`, undefined));

export const createEmulator = async (request: CreateEmulatorRequest): Promise<EmulatorJob> => read<EmulatorJob>(await apiPost(BASE, request));

export const deleteEmulator = async (key: string, skipBackup: boolean): Promise<EmulatorJob> =>
  read<EmulatorJob>(await apiDelete(`${BASE}/${encodeURIComponent(key)}?confirm=true${skipBackup ? '&skipBackup=true' : ''}`));

export const applyRecommended = async (keys: string[], confirmRestart: boolean): Promise<{ batchId: string; jobs: EmulatorJob[] }> =>
  read<{ batchId: string; jobs: EmulatorJob[] }>(await apiPost(`${BASE}/apply-recommended`, { keys, confirmRestart }));

const checkedRecommended = (body: Partial<RecommendedSettings> | null): RecommendedSettings => {
  if (!body || typeof body.settings !== 'object' || body.settings === null) throw new EmulatorApiError(500, 'error', 'The recommended settings are not known.');
  return { typeId: body.typeId ?? '', settings: body.settings, defaults: body.defaults ?? body.settings, isDefault: body.isDefault === true };
};

export const getRecommended = async (typeId?: string): Promise<RecommendedSettings> =>
  checkedRecommended(await read<Partial<RecommendedSettings> | null>(await apiGet(`${BASE}/recommended${typeId ? `?typeId=${encodeURIComponent(typeId)}` : ''}`)));

export const saveRecommended = async (typeId: string, settings: EmulatorSettings): Promise<RecommendedSettings> =>
  checkedRecommended(await read<Partial<RecommendedSettings> | null>(await apiPut(`${BASE}/recommended`, { typeId, settings })));

export const listEmulatorJobs = async (batchId?: string): Promise<EmulatorJob[]> => {
  const body = await read<{ items?: EmulatorJob[] }>(await apiGet(`${BASE}/jobs${batchId ? `?batchId=${encodeURIComponent(batchId)}` : ''}`));
  return Array.isArray(body.items) ? body.items : [];
};

export const retryEmulatorJob = async (id: string): Promise<EmulatorJob> =>
  read<EmulatorJob>(await apiPost(`${BASE}/jobs/${encodeURIComponent(id)}/retry`, undefined));

export const dismissEmulatorJob = async (id: string): Promise<void> => done(await apiPost(`${BASE}/jobs/${encodeURIComponent(id)}/dismiss`, undefined));

export const isJobActive = (job: Pick<EmulatorJob, 'state'>): boolean => job.state === 'waiting' || job.state === 'running';
