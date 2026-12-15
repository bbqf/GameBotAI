import { getJson, putJson } from '../lib/api';

export type ExecutionLogListSortBy = 'timestamp' | 'objectName' | 'status';
export type ExecutionLogSortDirection = 'asc' | 'desc';

export type ExecutionLogObjectRefDto = {
  objectType: string;
  objectId: string;
  displayNameSnapshot: string;
  versionSnapshot?: string;
};

export type ExecutionStatus = 'running' | 'success' | 'failure' | 'goalReached';

export type ExecutionLogEntryDto = {
  id: string;
  timestampUtc: string;
  executionType: string;
  finalStatus: ExecutionStatus;
  childCount: number;
  objectRef: ExecutionLogObjectRefDto;
  summary: string;
  /** Set on a queue run segment closed by log rotation: the segment continuing the run. */
  rotatedToExecutionId?: string;
  /** Set on a queue run segment opened by log rotation: the segment it continues from. */
  rotatedFromExecutionId?: string;
  /** Feature 127: 'step-through' for a step that the author ran in a step-through. Absent for an ordinary run. */
  origin?: string | null;
};

export type ExecutionTreeNodeKind =
  | 'queue'
  | 'sequence'
  | 'command'
  | 'step'
  | 'condition'
  | 'loop'
  | 'loopIteration'
  | 'if'
  | 'wait'
  | 'tap';

export type ExecutionTreeNodeStatus = ExecutionStatus | 'skipped' | 'not_executed' | 'no_break' | 'goal_reached';

/** Feature 168: a parameter value that a step used. `label` is the readable label of a choice option. */
export type ExecutionTreeParameterDto = {
  name: string;
  value: string;
  label?: string;
};

export type ExecutionTreeNodeDto = {
  nodeKind: ExecutionTreeNodeKind;
  executionId?: string;
  order: number;
  label: string;
  status: ExecutionTreeNodeStatus;
  message?: string;
  timestampUtc?: string;
  appliedDelayMs?: number;
  commandName?: string;
  detailAttributes?: ExecutionLogWaitForImageDetailAttributesDto;
  conditionTrace?: ExecutionLogConditionTraceDto;
  deepLink?: ExecutionLogStepDeepLinkDto;
  /** Feature 168: the parameter values that this step used. Absent when it used none. */
  parameters?: ExecutionTreeParameterDto[];
  children: ExecutionTreeNodeDto[];
};

export type ExecutionSubtreeResponseDto = {
  executionId: string;
  finalStatus: ExecutionStatus;
  root: ExecutionTreeNodeDto;
};

export type ExecutionLogListResponseDto = {
  items: ExecutionLogEntryDto[];
  nextPageToken?: string;
  nextCursor?: string;
};

export type ExecutionLogRelatedObjectDto = {
  label: string;
  targetType: string;
  targetId: string;
  isAvailable: boolean;
  unavailableReason?: string;
};

export type ExecutionLogSnapshotDto = {
  isAvailable: boolean;
  imageUrl?: string;
  caption?: string;
};

export type ExecutionLogStepOutcomeDto = {
  sequenceId?: string;
  sequenceLabel?: string;
  stepId?: string;
  stepLabel?: string;
  stepName: string;
  commandName?: string;
  stepType?: string;
  status: string;
  message: string;
  appliedDelayMs?: number;
  detailAttributes?: ExecutionLogWaitForImageDetailAttributesDto;
  deepLink?: ExecutionLogStepDeepLinkDto;
  conditionTrace?: ExecutionLogConditionTraceDto;
  startedAtUtc?: string;
  endedAtUtc?: string;
};

export type ExecutionLogWaitForImageDetailAttributesDto = {
  timeoutMs?: number;
  effectiveTimeoutMs?: number;
  referenceImageId?: string;
  confidence?: number;
  exitCondition?: 'image_detected' | 'image_absent' | 'timeout_elapsed' | 'image_unavailable';
  imageLoadStatus?: string;
  matchedImageId?: string;
  // Feature 232: transparent captures of the step.
  captureEvent?: string;
  transparentCaptureCount?: number;
  transparentWaitMs?: number;
};

export type ExecutionLogStepDeepLinkDto = {
  sequenceId: string;
  stepId?: string;
  sequenceLabel: string;
  stepLabel: string;
  resolutionStatus: 'resolved' | 'step_missing' | 'sequence_missing';
  directPath: string;
  fallbackRoute?: string;
};

export type ExecutionLogConditionTraceDto = {
  finalResult: boolean;
  selectedBranch: string;
  failureReason?: string;
  operandResults: Record<string, unknown>[];
  operatorSteps: Record<string, unknown>[];
};

export type ExecutionLogDetailDto = {
  executionId: string;
  summary: string;
  relatedObjects: ExecutionLogRelatedObjectDto[];
  snapshot: ExecutionLogSnapshotDto;
  stepOutcomes: ExecutionLogStepOutcomeDto[];
};

export type ListExecutionLogsRequest = {
  sortBy?: ExecutionLogListSortBy;
  sortDirection?: ExecutionLogSortDirection;
  filterTimestamp?: string;
  filterObjectName?: string;
  filterStatus?: string;
  pageSize?: number;
  pageToken?: string;
  /** Feature 127: only entries with this origin, for example 'step-through'. */
  origin?: string;
};

const toQueryString = (query: ListExecutionLogsRequest): string => {
  const params = new URLSearchParams();
  if (query.sortBy) params.set('sortBy', query.sortBy);
  if (query.sortDirection) params.set('sortDirection', query.sortDirection);
  if (query.filterTimestamp) params.set('filterTimestamp', query.filterTimestamp);
  if (query.filterObjectName) params.set('filterObjectName', query.filterObjectName);
  if (query.filterStatus) params.set('filterStatus', query.filterStatus);
  if (query.pageSize && query.pageSize > 0) params.set('pageSize', `${query.pageSize}`);
  if (query.pageToken) params.set('pageToken', query.pageToken);
  if (query.origin) params.set('origin', query.origin);
  const rendered = params.toString();
  return rendered.length > 0 ? `?${rendered}` : '';
};

export const listExecutionLogs = async (query: ListExecutionLogsRequest = {}): Promise<ExecutionLogListResponseDto> => {
  const response = await getJson<ExecutionLogListResponseDto>(`/api/execution-logs${toQueryString(query)}`);
  return {
    items: Array.isArray(response?.items) ? response.items : [],
    nextPageToken: response?.nextPageToken ?? response?.nextCursor,
    nextCursor: response?.nextCursor
  };
};

export const getExecutionLogDetail = (executionId: string) => getJson<ExecutionLogDetailDto>(`/api/execution-logs/${encodeURIComponent(executionId)}`);

export const getExecutionSubtree = (executionId: string) =>
  getJson<ExecutionSubtreeResponseDto>(`/api/execution-logs/${encodeURIComponent(executionId)}/subtree`);

/** Feature 228: the result of one sequence run in the standard log. */
export type StandardLogResult = 'running' | 'success' | 'failure' | 'cancelled';

/** Feature 230: the standard log has sequence runs and game installs. */
export type StandardLogKind = 'sequence' | 'install' | 'emulator';

export type StandardLogEntryDto = {
  id: string;
  /** Absent in answers of older services. Then the entry is a sequence run. */
  kind?: StandardLogKind;
  /** Null for a direct run or a step-through run. */
  queueId?: string | null;
  queueName?: string | null;
  sequenceId?: string | null;
  sequenceName?: string | null;
  startedAtUtc: string;
  /** Null while the result is 'running'. */
  endedAtUtc?: string | null;
  result: StandardLogResult;
  goalReached: boolean;
  message?: string | null;
  origin?: string | null;
  hasVerboseEntry: boolean;
  verboseRootId?: string | null;
};

export type StandardLogListResponseDto = {
  items: StandardLogEntryDto[];
  nextCursor?: string | null;
};

export type ListStandardLogsRequest = {
  kind?: StandardLogKind;
  filterTimestamp?: string;
  filterObjectName?: string;
  filterStatus?: string;
  pageSize?: number;
  cursor?: string;
  origin?: string;
};

const toStandardQueryString = (query: ListStandardLogsRequest): string => {
  const params = new URLSearchParams();
  if (query.kind && query.kind !== 'sequence') params.set('kind', query.kind);
  if (query.filterTimestamp) params.set('filterTimestamp', query.filterTimestamp);
  if (query.filterObjectName) params.set('filterObjectName', query.filterObjectName);
  if (query.filterStatus) params.set('filterStatus', query.filterStatus);
  if (query.pageSize && query.pageSize > 0) params.set('pageSize', `${query.pageSize}`);
  if (query.cursor) params.set('cursor', query.cursor);
  if (query.origin) params.set('origin', query.origin);
  const rendered = params.toString();
  return rendered.length > 0 ? `?${rendered}` : '';
};

export const listStandardLogs = async (query: ListStandardLogsRequest = {}): Promise<StandardLogListResponseDto> => {
  const response = await getJson<StandardLogListResponseDto>(`/api/execution-logs/standard${toStandardQueryString(query)}`);
  return {
    items: Array.isArray(response?.items) ? response.items : [],
    nextCursor: response?.nextCursor ?? null
  };
};

export type ExecutionLogSettingsDto = {
  verboseEnabled: boolean;
  updatedAtUtc?: string | null;
};

export const getExecutionLogSettings = () => getJson<ExecutionLogSettingsDto>('/api/execution-logs/settings');

export const setExecutionLogSettings = (verboseEnabled: boolean) =>
  putJson<ExecutionLogSettingsDto>('/api/execution-logs/settings', { verboseEnabled });

/** Gives the verbose root entry of a run, for the "Details" link of the standard log. */
export const getExecutionLog = (executionId: string) =>
  getJson<ExecutionLogEntryDto>(`/api/execution-logs/${encodeURIComponent(executionId)}`);
