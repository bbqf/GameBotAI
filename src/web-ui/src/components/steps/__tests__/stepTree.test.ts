import type { IfStepEntry, LoopStepEntry, StepEntry } from '../../../types/stepEntry';
import {
  collectTreeIds, countChildren, duplicateStep, findStep, moveStep, numberSteps, removeStep, replaceStep, type TreeStep,
} from '../stepTree';

type TestStep = TreeStep & { label?: string };

const action = (id: string, stepId = id): StepEntry => ({
  type: 'Action', id, stepId, commandId: 'cmd', conditionType: 'none', imageId: '', minSimilarity: '', outcomeStepRef: '', expectedState: 'success',
});

const topAction = (id: string): TestStep => ({ id, stepId: id, stepType: 'Action' });

const topLoop = (id: string, body: StepEntry[]): TestStep => {
  const loopEntry: LoopStepEntry = { type: 'Loop', id, stepId: id, loopType: 'count', count: 2, body };
  return { id, stepId: id, stepType: 'Loop', loopEntry };
};

const topIf = (id: string, body: StepEntry[], elseBody?: StepEntry[]): TestStep => {
  const ifEntry: IfStepEntry = { type: 'If', id, stepId: id, body, elseBody };
  return { id, stepId: id, stepType: 'If', ifEntry };
};

const makeIdFactory = () => {
  let n = 0;
  return () => `new-${++n}`;
};

describe('numberSteps', () => {
  it('numbers top steps 1, 2, 3', () => {
    const numbers = numberSteps([topAction('a'), topAction('b'), topAction('c')]);
    expect([numbers.get('a'), numbers.get('b'), numbers.get('c')]).toEqual(['1', '2', '3']);
  });

  it('numbers the children of a loop as parent.child', () => {
    const numbers = numberSteps([topAction('a'), topLoop('loop', [action('x'), action('y')])]);
    expect(numbers.get('loop')).toBe('2');
    expect(numbers.get('x')).toBe('2.1');
    expect(numbers.get('y')).toBe('2.2');
  });

  it('numbers then children first and continues the count for else children', () => {
    const numbers = numberSteps([topIf('if', [action('t1'), action('t2')], [action('e1'), action('e2')])]);
    expect(numbers.get('t1')).toBe('1.1');
    expect(numbers.get('t2')).toBe('1.2');
    expect(numbers.get('e1')).toBe('1.3');
    expect(numbers.get('e2')).toBe('1.4');
  });

  it('numbers an if inside a loop by the same rules', () => {
    const inner: IfStepEntry = { type: 'If', id: 'inner', stepId: 'inner', body: [action('t')], elseBody: [action('e')] };
    const numbers = numberSteps([topAction('a'), topLoop('loop', [action('x'), inner])]);
    expect(numbers.get('inner')).toBe('2.2');
    expect(numbers.get('t')).toBe('2.2.1');
    expect(numbers.get('e')).toBe('2.2.2');
  });
});

describe('findStep', () => {
  const steps = [topAction('a'), topLoop('loop', [action('x'), action('y')]), topIf('if', [action('t')], [action('e1'), action('e2')])];

  it('finds a top step with its place', () => {
    const found = findStep(steps, 'loop');
    expect(found?.isTop).toBe(true);
    expect(found?.scope).toEqual({ ownerId: 'root', branch: 'root', index: 1, length: 3 });
  });

  it('finds a loop child with the loop as owner', () => {
    const found = findStep(steps, 'y');
    expect(found?.isTop).toBe(false);
    expect(found?.scope).toEqual({ ownerId: 'loop', branch: 'body', index: 1, length: 2 });
  });

  it('finds then and else children', () => {
    expect(findStep(steps, 't')?.scope).toEqual({ ownerId: 'if', branch: 'then', index: 0, length: 1 });
    expect(findStep(steps, 'e2')?.scope).toEqual({ ownerId: 'if', branch: 'else', index: 1, length: 2 });
  });

  it('returns null for an unknown id', () => {
    expect(findStep(steps, 'nope')).toBeNull();
  });
});

describe('collectTreeIds and countChildren', () => {
  it('lists all ids in display order', () => {
    const steps = [topLoop('loop', [action('x')]), topAction('a')];
    expect(collectTreeIds(steps)).toEqual(['loop', 'x', 'a']);
  });

  it('counts the steps inside a block at all levels', () => {
    const inner: IfStepEntry = { type: 'If', id: 'inner', stepId: 'inner', body: [action('t')], elseBody: [action('e')] };
    expect(countChildren(topLoop('loop', [action('x'), inner]))).toBe(4);
    expect(countChildren(topAction('a'))).toBe(0);
  });
});

describe('replaceStep', () => {
  it('replaces a top step and keeps the others', () => {
    const steps = [topAction('a'), topAction('b')];
    const next = replaceStep(steps, 'b', { ...topAction('b'), label: 'changed' } as TestStep);
    expect((next[1] as TestStep).label).toBe('changed');
    expect(next[0]).toBe(steps[0]);
  });

  it('replaces a nested step with a new tree and leaves the old tree unchanged', () => {
    const steps = [topLoop('loop', [action('x'), action('y')])];
    const changed = { ...(action('y') as Extract<StepEntry, { type: 'Action' }>), commandId: 'other' };
    const next = replaceStep(steps, 'y', changed);
    expect(next[0].loopEntry?.body[1]).toMatchObject({ commandId: 'other' });
    expect(steps[0].loopEntry?.body[1]).toMatchObject({ commandId: 'cmd' });
  });

  it('returns the same list when no step has the id', () => {
    const steps = [topAction('a')];
    expect(replaceStep(steps, 'nope', topAction('nope'))).toBe(steps);
  });
});

describe('removeStep', () => {
  it('removes a top step', () => {
    expect(removeStep([topAction('a'), topAction('b')], 'a').map((s) => s.id)).toEqual(['b']);
  });

  it('removes a child', () => {
    const next = removeStep([topLoop('loop', [action('x'), action('y')])], 'x');
    expect(next[0].loopEntry?.body.map((s) => s.id)).toEqual(['y']);
  });

  it('removes a block with its children', () => {
    const next = removeStep([topLoop('loop', [action('x')]), topAction('a')], 'loop');
    expect(collectTreeIds(next)).toEqual(['a']);
  });

  it('removes an else child', () => {
    const next = removeStep([topIf('if', [action('t')], [action('e')])], 'e');
    expect(next[0].ifEntry?.elseBody).toEqual([]);
  });
});

describe('moveStep', () => {
  it('moves a top step down and up', () => {
    const steps = [topAction('a'), topAction('b'), topAction('c')];
    expect(moveStep(steps, 'a', 1).map((s) => s.id)).toEqual(['b', 'a', 'c']);
    expect(moveStep(steps, 'c', -1).map((s) => s.id)).toEqual(['a', 'c', 'b']);
  });

  it('does not move at the ends', () => {
    const steps = [topAction('a'), topAction('b')];
    expect(moveStep(steps, 'a', -1).map((s) => s.id)).toEqual(['a', 'b']);
    expect(moveStep(steps, 'b', 1).map((s) => s.id)).toEqual(['a', 'b']);
  });

  it('moves a child only inside its own list', () => {
    const steps = [topLoop('loop', [action('x'), action('y')]), topIf('if', [action('t1'), action('t2')], [action('e1')])];
    expect(moveStep(steps, 'x', 1)[0].loopEntry?.body.map((s) => s.id)).toEqual(['y', 'x']);
    expect(moveStep(steps, 't1', 1)[1].ifEntry?.body.map((s) => s.id)).toEqual(['t2', 't1']);
    // The last then step does not move into the else list.
    expect(moveStep(steps, 't2', 1)[1].ifEntry?.body.map((s) => s.id)).toEqual(['t1', 't2']);
  });
});

describe('duplicateStep', () => {
  it('puts a copy after a top step with a new id and a unique stepId', () => {
    const steps = [topAction('a'), topAction('b')];
    const result = duplicateStep(steps, 'a', { makeId: makeIdFactory() });
    expect(result?.steps.map((s) => s.id)).toEqual(['a', 'new-1', 'b']);
    expect(result?.copyId).toBe('new-1');
    expect(result?.steps[1].stepId).toBe('a-copy');
  });

  it('uses makeTopStepId for the stepId of a top step', () => {
    const steps = [topAction('a')];
    const result = duplicateStep(steps, 'a', { makeId: makeIdFactory(), makeTopStepId: () => 'step-9' });
    expect(result?.steps[1].stepId).toBe('step-9');
  });

  it('copies a loop deep with new ids for the step, the entry, and all children', () => {
    const steps = [topLoop('loop', [action('x'), action('y')])];
    const result = duplicateStep(steps, 'loop', { makeId: makeIdFactory() });
    expect(result).not.toBeNull();
    const copy = result!.steps[1];
    expect(copy.id).toBe('new-1');
    expect(copy.loopEntry?.id).toBe('new-1');
    expect(copy.loopEntry?.body.map((s) => s.id)).toEqual(['new-2', 'new-3']);
    expect(copy.loopEntry?.body.map((s) => s.stepId)).toEqual(['x-copy', 'y-copy']);
    // The original is unchanged.
    expect(result!.steps[0].loopEntry?.body.map((s) => s.id)).toEqual(['x', 'y']);
    const ids = collectTreeIds(result!.steps);
    expect(new Set(ids).size).toBe(ids.length);
  });

  it('copies an if with its then and else children', () => {
    const steps = [topIf('if', [action('t')], [action('e')])];
    const copy = duplicateStep(steps, 'if', { makeId: makeIdFactory() })!.steps[1];
    expect(copy.ifEntry?.body[0].id).not.toBe('t');
    expect(copy.ifEntry?.elseBody?.[0].id).not.toBe('e');
    expect(copy.ifEntry?.id).toBe(copy.id);
  });

  it('keeps an if without else as an if without else', () => {
    const steps = [topIf('if', [action('t')])];
    const copy = duplicateStep(steps, 'if', { makeId: makeIdFactory() })!.steps[1];
    expect(copy.ifEntry?.elseBody).toBeUndefined();
  });

  it('puts the copy of a child after the child in its own list', () => {
    const steps = [topLoop('loop', [action('x'), action('y')])];
    const result = duplicateStep(steps, 'x', { makeId: makeIdFactory() });
    expect(result?.steps[0].loopEntry?.body.map((s) => s.id)).toEqual(['x', 'new-1', 'y']);
  });

  it('makes the stepId of a second copy unique', () => {
    const steps = [topAction('a')];
    const first = duplicateStep(steps, 'a', { makeId: makeIdFactory() })!;
    const second = duplicateStep(first.steps, 'a', { makeId: makeIdFactory() })!;
    expect(second.steps.map((s) => s.stepId)).toEqual(['a', 'a-copy-2', 'a-copy']);
  });

  it('returns null for an unknown id', () => {
    expect(duplicateStep([topAction('a')], 'nope', { makeId: makeIdFactory() })).toBeNull();
  });
});
