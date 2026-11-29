import { Buffer } from 'buffer';
import type { Page } from '@playwright/test';

/**
 * A mocked API for the Commands, Games, and Sequences page tests (features 206 and 207). It holds 3 games, 3 commands,
 * and 3 sequences.
 * Every other API call gets an empty list.
 */
export const json = { 'content-type': 'application/json' };

export const LONG_GAME_NAME = 'Very long game name '.repeat(12).trim().slice(0, 200);

export type MockGame = { id: string; name: string; packageName?: string };
export type MockCommand = { id: string; name: string; steps: Array<{ type: string; order: number } & Record<string, unknown>> };

export type MockSequence = {
  id: string;
  name: string;
  version: number;
  steps: Array<Record<string, unknown>>;
  excludeFromSuccessNotifications?: boolean;
  ignoreSmartScheduling?: boolean;
};

export type AuthoringMockState = {
  games: MockGame[];
  commands: MockCommand[];
  sequences: MockSequence[];
  calls: string[];
  /** The ids whose delete answers 409 with references. */
  conflictIds: Set<string>;
  /** Feature 209: the ids that `GET /api/images` returns. The default is none. */
  imageIds: string[];
  /** Feature 209: the answer of the restore check. */
  restoreReport: {
    hasConflicts: boolean;
    conflictingCommandNames: string[];
    conflictingSequenceNames: string[];
    conflictingImageIds: string[];
    totalCommands: number;
    totalSequences: number;
    totalImages: number;
  };
};

/** A valid 1 x 1 PNG. */
const tinyPng = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');

export const defaultRestoreReport = (): AuthoringMockState['restoreReport'] => ({
  hasConflicts: true,
  conflictingCommandNames: ['Open shop', 'Close shop'],
  conflictingSequenceNames: ['Daily farm'],
  conflictingImageIds: [],
  totalCommands: 100,
  totalSequences: 100,
  totalImages: 9,
});

export const defaultGames = (): MockGame[] => [
  { id: 'g1', name: 'Alpha Game', packageName: 'com.example.alpha' },
  { id: 'g2', name: 'Beta Game' },
  { id: 'g3', name: LONG_GAME_NAME, packageName: 'com.example.long' },
];

export const defaultCommands = (): MockCommand[] => [
  { id: 'c1', name: 'Open shop', steps: [{ type: 'GoToHomeScreen', order: 0 }, { type: 'GoToHomeScreen', order: 1 }] },
  { id: 'c2', name: 'Close shop', steps: [{ type: 'GoToHomeScreen', order: 0 }] },
  { id: 'c3', name: 'Collect reward', steps: [{ type: 'GoToHomeScreen', order: 0 }] },
];

export const LONG_SEQUENCE_NAME = 'Very long sequence name '.repeat(12).trim().slice(0, 200);

const sequenceStep = { stepId: 'step-1', label: 'Open shop', action: { type: 'command', parameters: { commandId: 'c1' } }, condition: null };

export const defaultSequences = (): MockSequence[] => [
  { id: 's1', name: 'Daily farm', version: 1, steps: [sequenceStep, { ...sequenceStep, stepId: 'step-2' }], excludeFromSuccessNotifications: true, ignoreSmartScheduling: true },
  { id: 's2', name: LONG_SEQUENCE_NAME, version: 1, steps: [sequenceStep], excludeFromSuccessNotifications: true },
  { id: 's3', name: 'Night farm', version: 1, steps: [sequenceStep] },
];

const references = { sequences: [{ id: 's1', name: 'Daily farm' }, { id: 's2', name: 'Night farm' }] };

export const mockAuthoringApi = async (page: Page): Promise<AuthoringMockState> => {
  const state: AuthoringMockState = { games: defaultGames(), commands: defaultCommands(), sequences: defaultSequences(), calls: [], conflictIds: new Set(), imageIds: [], restoreReport: defaultRestoreReport() };

  await page.route(/fonts\.(googleapis|gstatic)\.com/, (route) =>
    route.fulfill({ status: 200, headers: { 'content-type': 'text/css' }, body: '' }));
  await page.route('**/health', (route) =>
    route.fulfill({ status: 200, headers: json, body: JSON.stringify({ status: 'ok' }) }));
  await page.route('**/api/**', async (route) => {
    const request = route.request();
    const path = new URL(request.url()).pathname.toLowerCase();
    const method = request.method();
    state.calls.push(`${method} ${path}`);
    const ok = (body: unknown) => route.fulfill({ status: 200, headers: json, body: JSON.stringify(body) });

    // Feature 209: the images routes. A test fills `state.imageIds` to get a list.
    if (path === '/api/images' && method === 'GET') return ok({ ids: state.imageIds });
    const imageMeta = /^\/api\/images\/([^/]+)\/metadata$/.exec(path);
    if (imageMeta && method === 'GET') {
      return ok({ id: decodeURIComponent(imageMeta[1]), contentType: 'image/png', sizeBytes: tinyPng.length, filename: 'image.png', updatedAtUtc: '2026-01-02T03:04:05Z' });
    }
    const imageItem = /^\/api\/images\/([^/]+)$/.exec(path);
    if (imageItem && imageItem[1] !== 'detect' && imageItem[1] !== 'crop') {
      const imageId = decodeURIComponent(imageItem[1]);
      if (method === 'GET') return route.fulfill({ status: 200, headers: { 'content-type': 'image/png' }, body: tinyPng });
      if (method === 'DELETE') {
        state.imageIds = state.imageIds.filter((x) => x.toLowerCase() !== imageId.toLowerCase());
        return route.fulfill({ status: 204, headers: json, body: '' });
      }
    }
    if (path === '/api/images' && method === 'POST') return route.fulfill({ status: 201, headers: json, body: JSON.stringify({ id: 'new', overwrite: false }) });

    // Feature 209: the backup and restore routes.
    if (path === '/api/authoring/backup' && method === 'POST') {
      return route.fulfill({ status: 200, headers: { 'content-type': 'application/zip', 'content-disposition': 'attachment; filename="backup.zip"' }, body: 'zip' });
    }
    if (path === '/api/authoring/restore/dry-run' && method === 'POST') return ok(state.restoreReport);
    if (path === '/api/authoring/restore/apply' && method === 'POST') {
      return ok({ restoredCommands: state.restoreReport.totalCommands, restoredSequences: state.restoreReport.totalSequences, restoredImages: state.restoreReport.totalImages, rolledBack: false });
    }

    const match = /^\/api\/(games|commands|sequences)(?:\/([^/]+))?$/.exec(path);
    if (!match) return ok([]);
    const kind = match[1] as 'games' | 'commands' | 'sequences';
    const id = match[2];
    const items = (kind === 'games' ? state.games : kind === 'commands' ? state.commands : state.sequences) as Array<{ id: string; name: string }>;

    if (!id) {
      if (method === 'GET') return ok(items);
      if (method === 'POST') {
        const created = { id: `${kind[0]}${items.length + 10}`, ...request.postDataJSON() };
        items.push(created);
        return ok(created);
      }
      return ok([]);
    }

    const index = items.findIndex((item) => item.id === id);
    if (method === 'GET') {
      return index >= 0
        ? ok(items[index])
        : route.fulfill({ status: 404, headers: json, body: JSON.stringify({ message: 'Not found' }) });
    }
    if (method === 'PUT') {
      if (index >= 0) items[index] = { ...items[index], ...request.postDataJSON() };
      return ok(items[index] ?? {});
    }
    if (method === 'DELETE') {
      if (state.conflictIds.has(id)) {
        return route.fulfill({
          status: 409,
          headers: json,
          body: JSON.stringify({ message: 'The item is in use.', references }),
        });
      }
      if (index >= 0) items.splice(index, 1);
      return route.fulfill({ status: 204, headers: json, body: '' });
    }
    return ok({});
  });

  return state;
};

/**
 * Feature 208: a sequence for the step editor tests. It has a command step, a wait step, a loop with 2 child steps, and an if
 * with a then step and an else step. The step ids and the titles are fixed, so the tests can name each row.
 * A test adds it to `state.sequences` after `mockAuthoringApi`.
 */
export const stepEditorSequence = (): MockSequence => {
  const command = (stepId: string, commandId: string) => ({
    stepId,
    stepType: 'Action',
    primitiveAction: { type: 'command', schemaVersion: 'v1', payload: { commandId } },
    condition: null,
  });
  return {
    id: 's4',
    name: 'Step editor demo',
    version: 1,
    steps: [
      command('step-1', 'c1'),
      {
        stepId: 'step-2',
        stepType: 'Action',
        primitiveAction: { type: 'WaitForImage', schemaVersion: 'v1', payload: { timeoutMs: 2000, detectionTarget: { referenceImageId: 'toast', confidence: 0.9 } } },
        condition: null,
      },
      { stepId: 'loop-1', stepType: 'Loop', loop: { loopType: 'count', count: 3 }, body: [command('loop-a', 'c2'), command('loop-b', 'c3')] },
      {
        stepId: 'if-1',
        stepType: 'If',
        if: { condition: { type: 'imageVisible', imageId: 'popup', minSimilarity: null } },
        body: [command('then-a', 'c1')],
        elseBody: [command('else-a', 'c2')],
      },
    ],
  };
};

/** Feature 208: a command with a tap step and a wait step. A test adds it to `state.commands` after `mockAuthoringApi`. */
export const stepEditorCommand = (): MockCommand => ({
  id: 'c4',
  name: 'Tap and wait',
  steps: [
    { type: 'PrimitiveTap', order: 0, primitiveTap: { detectionTarget: { referenceImageId: 'img-a', offsetX: 1, offsetY: 2 } } },
    { type: 'WaitForImage', order: 1, waitForImage: { timeoutMs: 2000, detectionTarget: { referenceImageId: 'img-b', confidence: 0.8 } } },
  ] as MockCommand['steps'],
});

/**
 * Feature 211: a sequence for the step panel field tests. It has a command step with a condition, an if, a count loop,
 * and a while loop with a break. A test adds it to `state.sequences` after `mockAuthoringApi`.
 */
export const stepPanelFieldsSequence = (): MockSequence => {
  const command = (stepId: string, commandId: string, condition: unknown = null) => ({
    stepId,
    stepType: 'Action',
    primitiveAction: { type: 'command', schemaVersion: 'v1', payload: { commandId } },
    condition,
  });
  return {
    id: 's5',
    name: 'Panel fields demo',
    version: 1,
    steps: [
      command('step-1', 'c1'),
      command('step-2', 'c2', { type: 'commandStepOutcome', stepRef: 'step-1', commandStepOrder: 1, expectedState: 'executed', negate: true }),
      {
        stepId: 'if-1',
        stepType: 'If',
        if: { condition: { type: 'imageVisible', imageId: 'popup', minSimilarity: 0.8 } },
        body: [command('then-a', 'c1')],
        elseBody: null,
      },
      { stepId: 'loop-1', stepType: 'Loop', loop: { loopType: 'count', count: 3 }, body: [command('loop-a', 'c2')] },
      {
        stepId: 'loop-2',
        stepType: 'Loop',
        loop: { loopType: 'while', condition: { type: 'imageVisible', imageId: 'popup', minSimilarity: null }, maxIterations: 5 },
        body: [
          command('loop-b', 'c3'),
          { stepId: 'brk', stepType: 'Break', breakCondition: { type: 'commandOutcome', stepRef: 'loop-b', expectedState: 'failed' } },
        ],
      },
    ],
  };
};
