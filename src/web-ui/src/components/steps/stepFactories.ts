import type { StepEntry } from '../../types/stepEntry';

export const makeStepId = (): string =>
  typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
    ? crypto.randomUUID()
    : Math.random().toString(36).slice(2);

export type ChildBranchName = 'body' | 'then' | 'else';
export type NewChildKind = 'action' | 'break' | 'if';

/**
 * A new child step for a loop body or an if branch. `count` is the number of steps in the list now.
 * The `stepId` names follow the old block editors, so a saved sequence keeps the same form.
 */
export const createChildEntry = (kind: NewChildKind, branch: ChildBranchName, count: number): StepEntry => {
  const id = makeStepId();
  if (kind === 'break') {
    return {
      type: 'Break',
      id,
      stepId: branch === 'body' ? `break-${count + 1}` : `${branch}-break-${count + 1}`,
      breakCondition: undefined,
    };
  }
  if (kind === 'if') {
    return {
      type: 'If',
      id,
      stepId: `if-${count + 1}`,
      condition: { type: 'imageVisible', imageId: '', minSimilarity: null },
      body: [],
    };
  }
  return {
    type: 'Action',
    id,
    stepId: branch === 'body' ? `body-step-${count + 1}` : `${branch}-step-${count + 1}`,
    commandId: '',
    conditionType: 'none',
    imageId: '',
    minSimilarity: '',
    outcomeStepRef: '',
    expectedState: 'success',
  };
};
