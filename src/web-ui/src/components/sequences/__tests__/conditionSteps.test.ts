import { numberSteps, type TreeStep } from '../../steps/stepTree';
import type { StepEntry } from '../../../types/stepEntry';
import { stepOptionsBefore } from '../conditionSteps';

const action = (id: string, stepId = id): StepEntry => ({
  type: 'Action', id, stepId, commandId: 'c', conditionType: 'none', imageId: '', minSimilarity: '', outcomeStepRef: '', expectedState: 'success',
} as StepEntry);

const top = (id: string, extra: Partial<TreeStep> = {}): TreeStep => ({ id, stepId: id, stepType: 'Action', ...extra });

const loop = (id: string, body: StepEntry[]): TreeStep => top(id, {
  stepType: 'Loop',
  loopEntry: { type: 'Loop', id, stepId: id, loopType: 'count', count: 2, body },
});

const ifStep = (id: string, body: StepEntry[], elseBody?: StepEntry[]): TreeStep => top(id, {
  stepType: 'If',
  ifEntry: { type: 'If', id, stepId: id, condition: { type: 'imageVisible', imageId: '', minSimilarity: null }, body, elseBody },
});

const titleOf = (node: { id: string }) => `T-${node.id}`;

describe('stepOptionsBefore', () => {
  it('lists the top steps before the edited step', () => {
    const steps = [top('a'), top('b'), top('c')];
    const options = stepOptionsBefore(steps, 'c', numberSteps(steps), titleOf);
    expect(options).toEqual([
      { value: 'a', label: 'Step 1 · T-a' },
      { value: 'b', label: 'Step 2 · T-b' },
    ]);
  });

  it('lists nothing before the first step', () => {
    const steps = [top('a'), top('b')];
    expect(stepOptionsBefore(steps, 'a', numberSteps(steps), titleOf)).toEqual([]);
  });

  it('lists the earlier children of a block and the block, but not the edited step or later steps', () => {
    const steps = [top('a'), loop('l', [action('x'), action('y'), action('z')]), top('after')];
    const options = stepOptionsBefore(steps, 'y', numberSteps(steps), titleOf);
    expect(options.map((o) => o.value)).toEqual(['a', 'l', 'x']);
    expect(options[2].label).toBe('Step 2.1 · T-x');
  });

  it('lists the then children before an else child, in display order', () => {
    const steps = [ifStep('i', [action('t1')], [action('e1'), action('e2')])];
    const options = stepOptionsBefore(steps, 'e2', numberSteps(steps), titleOf);
    expect(options.map((o) => o.value)).toEqual(['i', 't1', 'e1']);
  });

  it('does not list the children of the edited block', () => {
    const steps = [top('a'), loop('l', [action('x')]), top('b')];
    const options = stepOptionsBefore(steps, 'l', numberSteps(steps), titleOf);
    expect(options.map((o) => o.value)).toEqual(['a']);
  });

  it('skips a step with an empty stepId', () => {
    const steps = [top('a', { stepId: '' }), top('b'), top('c')];
    const options = stepOptionsBefore(steps, 'c', numberSteps(steps), titleOf);
    expect(options.map((o) => o.value)).toEqual(['b']);
  });
});
