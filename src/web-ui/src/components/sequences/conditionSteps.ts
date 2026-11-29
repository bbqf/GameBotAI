import React from 'react';
import { collectTreeIds, findStep, type TreeStep } from '../steps/stepTree';
import type { StepEntry } from '../../types/stepEntry';

/** One option of the "Step" select of a condition. */
export type StepOption = { value: string; label: string };

/**
 * The steps that a condition of the edited step can refer to. The sequence editor sets it, so each
 * condition field gets the list with no prop at each level. The `steps` prop has priority over it.
 */
export const ConditionStepsContext = React.createContext<StepOption[] | undefined>(undefined);

/**
 * The steps before the edited step in display order (the run order). The edited step and its children
 * are not in the list. A step with an empty stepId is skipped.
 */
export const stepOptionsBefore = <T extends TreeStep>(
  steps: T[],
  editedId: string,
  numbers: Map<string, string>,
  titleOf: (node: T | StepEntry) => string
): StepOption[] => {
  const options: StepOption[] = [];
  for (const id of collectTreeIds(steps)) {
    if (id === editedId) break;
    const found = findStep(steps, id);
    if (!found) continue;
    const node = found.node as T | StepEntry;
    if (!node.stepId) continue;
    options.push({ value: node.stepId, label: `Step ${numbers.get(id) ?? ''} · ${titleOf(node)}` });
  }
  return options;
};
