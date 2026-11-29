import type { SequenceStepCondition } from '../../../types/sequenceFlow';
import type { StepEntry } from '../../../types/stepEntry';
import {
  conditionFromFields, describeCondition, summarizeCondition, summarizeEntry, summarizeSequenceStep,
} from '../sequenceStepSummary';
import type { SequenceStep } from '../sequenceStepTypes';

const lookup = new Map([['cmd-1', 'Open mail']]);

const baseStep = (overrides: Partial<SequenceStep> = {}): SequenceStep => ({
  id: 's1',
  stepId: 'step-1',
  stepType: 'Action',
  actionType: 'command',
  commandId: 'cmd-1',
  waitReferenceImageId: '',
  waitConfidence: '',
  waitTimeoutMs: '1000',
  conditionType: 'none',
  conditionNegate: false,
  imageId: '',
  minSimilarity: '',
  outcomeStepRef: '',
  expectedState: 'success',
  ...overrides,
});

describe('summarizeCondition', () => {
  const cases: Array<[string, SequenceStepCondition | null, string]> = [
    ['none', null, 'No condition'],
    ['image visible', { type: 'imageVisible', imageId: 'logo' }, 'If image logo is visible'],
    ['image not visible', { type: 'imageVisible', imageId: 'logo', negate: true }, 'If image logo is not visible'],
    ['command outcome', { type: 'commandOutcome', stepRef: 'step-1', expectedState: 'failed' }, 'If step step-1 is failed'],
    ['command outcome negated', { type: 'commandOutcome', stepRef: 'step-1', expectedState: 'failed', negate: true }, 'If step step-1 is not failed'],
    ['command step outcome', { type: 'commandStepOutcome', stepRef: 'send', commandStepOrder: 3, expectedState: 'executed' }, 'If command step 3 is ran'],
    ['command step outcome negated', { type: 'commandStepOutcome', stepRef: 'send', commandStepOrder: 3, expectedState: 'executed', negate: true }, 'If command step 3 is not ran'],
    ['command step outcome not found', { type: 'commandStepOutcome', stepRef: 'send', commandStepOrder: 3, expectedState: 'skipped_detection_failed' }, 'If command step 3 is not found'],
    ['command step outcome timed out', { type: 'commandStepOutcome', stepRef: 'send', commandStepOrder: 3, expectedState: 'completed_timeout' }, 'If command step 3 is timed out'],
    ['command step outcome found', { type: 'commandStepOutcome', stepRef: 'send', commandStepOrder: 3, expectedState: 'image_detected' }, 'If command step 3 is found'],
    ['command step outcome empty state', { type: 'commandStepOutcome', stepRef: 'send', commandStepOrder: 3, expectedState: '' }, 'If command step 3 is (none)'],
    ['matched image', { type: 'matchedImage', stepRef: 'step-1', imageId: 'icon' }, 'If matched image is icon'],
    ['matched image negated', { type: 'matchedImage', stepRef: 'step-1', imageId: 'icon', negate: true }, 'If matched image is not icon'],
    ['parameter', { type: 'parameter', name: 'count', operator: 'greaterThan', value: 5 }, 'If count > 5'],
    ['parameter negated', { type: 'parameter', name: 'count', operator: 'equals', value: 'a', negate: true }, 'If not count = a'],
  ];

  it.each(cases)('%s', (_name, condition, expected) => {
    expect(summarizeCondition(condition)).toBe(expected);
  });

  it('shows (none) for an empty image id', () => {
    expect(describeCondition({ type: 'imageVisible', imageId: '' })).toBe('image (none) is visible');
  });
});

describe('conditionFromFields', () => {
  it('gives null for no condition', () => {
    expect(conditionFromFields(baseStep())).toBeNull();
  });

  it('reads the command step outcome fields as typed', () => {
    const condition = conditionFromFields(baseStep({ conditionType: 'commandStepOutcome', outcomeStepRef: 'send', stepOutcomeOrder: '4', stepOutcomeState: 'executed' }));
    expect(condition).toMatchObject({ type: 'commandStepOutcome', commandStepOrder: 4, expectedState: 'executed' });
  });

  it('reads the negation', () => {
    expect(conditionFromFields(baseStep({ conditionType: 'imageVisible', imageId: 'a', conditionNegate: true }))).toMatchObject({ negate: true });
  });
});

describe('summarizeSequenceStep', () => {
  it('summarizes a command step with no condition', () => {
    expect(summarizeSequenceStep(baseStep(), lookup)).toEqual({ kind: 'action', icon: 'play', title: 'Open mail', detail: 'No condition' });
  });

  it('summarizes a command step with an image condition', () => {
    const summary = summarizeSequenceStep(baseStep({ conditionType: 'imageVisible', imageId: 'logo' }), lookup);
    expect(summary.detail).toBe('If image logo is visible');
  });

  it('uses the unresolved label for a command that is not in the list', () => {
    const summary = summarizeSequenceStep(baseStep({ commandId: 'gone', commandReference: { commandId: 'gone', commandName: 'Old name' } }), lookup);
    expect(summary.title).toBe('Old name (unresolved)');
    const noName = summarizeSequenceStep(baseStep({ commandId: 'gone' }), lookup);
    expect(noName.title).toBe('gone (unresolved)');
  });

  it('summarizes a wait for image step', () => {
    const summary = summarizeSequenceStep(baseStep({ actionType: 'WaitForImage', waitReferenceImageId: 'toast', waitTimeoutMs: '6000' }), lookup);
    expect(summary).toEqual({ kind: 'action', icon: 'image', title: 'Wait for image: toast', detail: 'timeout 6000 ms' });
  });

  it('summarizes a wait for image step with no image and a condition', () => {
    const summary = summarizeSequenceStep(baseStep({ actionType: 'WaitForImage', conditionType: 'imageVisible', imageId: 'x' }), lookup);
    expect(summary.title).toBe('Wait for image: any image');
    expect(summary.detail).toBe('timeout 1000 ms · If image x is visible');
  });

  it('summarizes a wait until the image is gone', () => {
    const summary = summarizeSequenceStep(baseStep({ actionType: 'WaitForImage', waitUntil: 'absent', waitReferenceImageId: 'toast' }), lookup);
    expect(summary.title).toBe('Wait until image is gone: toast');
  });

  it('summarizes a reschedule step with the option label', () => {
    const summary = summarizeSequenceStep(baseStep({ actionType: 'reschedule-self', rescheduleOption: 'Timer' }), lookup);
    expect(summary).toEqual({ kind: 'action', icon: 'reload', title: 'Reschedule this sequence', detail: 'Timer' });
    expect(summarizeSequenceStep(baseStep({ actionType: 'reschedule-self' }), lookup).detail).toBe('Once Per Run');
  });

  it('summarizes an inline tap with the tap icon', () => {
    const summary = summarizeSequenceStep(baseStep({ actionType: 'primitive', primitiveAction: { type: 'tap', payload: { x: 1, y: 2 } } }), lookup);
    expect(summary).toEqual({ kind: 'action', icon: 'tap', title: 'tap (x: 1, y: 2)', detail: 'No condition' });
  });

  it('summarizes another inline action with the run next icon', () => {
    const summary = summarizeSequenceStep(baseStep({ actionType: 'primitive', primitiveAction: { type: 'swipe', payload: {} } }), lookup);
    expect(summary.icon).toBe('runNext');
    expect(summary.title).toBe('swipe');
  });

  it('summarizes quiz lookup and quiz learn', () => {
    const lookupStep = summarizeSequenceStep(baseStep({ actionType: 'primitive', primitiveAction: { type: 'quiz-lookup', payload: {} } }), lookup);
    const learnStep = summarizeSequenceStep(baseStep({ actionType: 'primitive', primitiveAction: { type: 'quiz-learn', payload: {} } }), lookup);
    expect(lookupStep).toMatchObject({ icon: 'search', title: 'Quiz lookup' });
    expect(learnStep).toMatchObject({ icon: 'search', title: 'Quiz learn' });
  });

  it('summarizes a wait for still step with its times', () => {
    const summary = summarizeSequenceStep(baseStep({ actionType: 'primitive', primitiveAction: { type: 'WaitForStill', payload: { stableMs: 300, timeoutMs: 5000 } } }), lookup);
    expect(summary).toEqual({ kind: 'action', icon: 'timer', title: 'Wait for still', detail: 'stable 300 ms, timeout 5000 ms' });
  });

  it('summarizes a count loop with the number of steps', () => {
    const loopEntry = { type: 'Loop' as const, id: 'l', stepId: 'l', loopType: 'count' as const, count: 5, body: [{ type: 'Break' as const, id: 'b1', stepId: 'b1' }, { type: 'Break' as const, id: 'b2', stepId: 'b2' }, { type: 'Break' as const, id: 'b3', stepId: 'b3' }] };
    const summary = summarizeSequenceStep(baseStep({ stepType: 'Loop', loopEntry }), lookup);
    expect(summary).toEqual({ kind: 'loop', icon: 'loop', title: 'Repeat 5 times', detail: '3 steps' });
  });

  it('summarizes loops with a condition and a maximum', () => {
    const condition: SequenceStepCondition = { type: 'imageVisible', imageId: 'done' };
    const whileLoop = { type: 'Loop' as const, id: 'l', stepId: 'l', loopType: 'while' as const, condition, maxIterations: 10, body: [] };
    const untilLoop = { ...whileLoop, loopType: 'repeatUntil' as const };
    expect(summarizeSequenceStep(baseStep({ stepType: 'Loop', loopEntry: whileLoop }), lookup))
      .toMatchObject({ title: 'Repeat while image done is visible', detail: '0 steps, max. 10 iterations' });
    expect(summarizeSequenceStep(baseStep({ stepType: 'Loop', loopEntry: untilLoop }), lookup).title).toBe('Repeat until image done is visible');
  });

  it('uses the singular for one time and one step', () => {
    const loopEntry = { type: 'Loop' as const, id: 'l', stepId: 'l', loopType: 'count' as const, count: 1, body: [{ type: 'Break' as const, id: 'b1', stepId: 'b1' }] };
    expect(summarizeSequenceStep(baseStep({ stepType: 'Loop', loopEntry }), lookup))
      .toMatchObject({ title: 'Repeat 1 time', detail: '1 step' });
  });

  it('summarizes an if with and without else', () => {
    const child: StepEntry = { type: 'Break', id: 'b', stepId: 'b' };
    const ifEntry = { type: 'If' as const, id: 'i', stepId: 'i', condition: { type: 'imageVisible' as const, imageId: 'x' }, body: [child, child] };
    expect(summarizeSequenceStep(baseStep({ stepType: 'If', ifEntry }), lookup))
      .toEqual({ kind: 'if', icon: 'branch', title: 'If image x is visible', detail: 'Then 2 steps' });
    expect(summarizeSequenceStep(baseStep({ stepType: 'If', ifEntry: { ...ifEntry, elseBody: [child] } }), lookup).detail)
      .toBe('Then 2 steps, else 1 step');
  });

  it('summarizes a top-level break', () => {
    expect(summarizeSequenceStep(baseStep({ stepType: 'Break' }), lookup)).toEqual({ kind: 'break', icon: 'stop', title: 'Break', detail: 'Always' });
  });
});

describe('summarizeEntry', () => {
  it('summarizes a break with and without a condition', () => {
    expect(summarizeEntry({ type: 'Break', id: 'b', stepId: 'b' }, lookup)).toEqual({ kind: 'break', icon: 'stop', title: 'Break', detail: 'Always' });
    expect(summarizeEntry({ type: 'Break', id: 'b', stepId: 'b', breakCondition: { type: 'imageVisible', imageId: 'x' } }, lookup).detail)
      .toBe('If image x is visible');
  });

  it('summarizes a command child', () => {
    const entry: StepEntry = { type: 'Action', id: 'a', stepId: 'a', commandId: 'cmd-1', conditionType: 'none', imageId: '', minSimilarity: '', outcomeStepRef: '', expectedState: 'success' };
    expect(summarizeEntry(entry, lookup)).toMatchObject({ kind: 'action', icon: 'play', title: 'Open mail' });
  });

  it('names a child with no command', () => {
    const entry: StepEntry = { type: 'Action', id: 'a', stepId: 'a', commandId: '', conditionType: 'none', imageId: '', minSimilarity: '', outcomeStepRef: '', expectedState: 'success' };
    expect(summarizeEntry(entry, lookup).title).toBe('Select a command');
  });

  it('summarizes an inline action child', () => {
    const entry: StepEntry = { type: 'Action', id: 'a', stepId: 'a', commandId: '', primitiveAction: { type: 'tap', payload: { x: 1, y: 2 } }, conditionType: 'none', imageId: '', minSimilarity: '', outcomeStepRef: '', expectedState: 'success' };
    expect(summarizeEntry(entry, lookup)).toMatchObject({ icon: 'tap', title: 'tap (x: 1, y: 2)' });
  });

  it('summarizes an if child', () => {
    const entry: StepEntry = { type: 'If', id: 'i', stepId: 'i', condition: { type: 'imageVisible', imageId: 'y' }, body: [], elseBody: [] };
    expect(summarizeEntry(entry, lookup)).toEqual({ kind: 'if', icon: 'branch', title: 'If image y is visible', detail: 'Then 0 steps, else 0 steps' });
  });
});
