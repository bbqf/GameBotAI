import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { SequencesPage } from '../SequencesPage';
import { getSequence, listSequences, updateSequence } from '../../services/sequences';
import { listCommands } from '../../services/commands';
import { applyStepEditor, cancelStepEditor, openStepEditor, stepEditorPanel } from '../../testUtils/stepEditor';

jest.mock('../../services/sequences');
jest.mock('../../services/commands');

jest.mock('../../components/stepthrough/StepThroughPanel', () => ({
  StepThroughPanel: () => <div data-testid="step-through-panel" />,
}));

jest.mock('../../components/images/ImageSelectorDropdown', () => ({
  ImageSelectorDropdown: ({ id, label, value, onChange, disabled, 'data-testid': testId }: {
    id?: string; label?: string; value: string; onChange: (v: string) => void; disabled?: boolean; 'data-testid'?: string;
  }) => (
    <>
      {label && <label htmlFor={id}>{label}</label>}
      <input id={id} data-testid={testId} value={value} disabled={disabled} onChange={(e) => onChange(e.target.value)} />
    </>
  ),
}));

const listSequencesMock = listSequences as jest.MockedFunction<typeof listSequences>;
const getSequenceMock = getSequence as jest.MockedFunction<typeof getSequence>;
const updateSequenceMock = updateSequence as jest.MockedFunction<typeof updateSequence>;
const listCommandsMock = listCommands as jest.MockedFunction<typeof listCommands>;

const command = (stepId: string, commandId: string, condition: unknown = null) => ({
  stepId,
  stepType: 'Action',
  primitiveAction: { type: 'command', schemaVersion: 'v1', payload: { commandId } },
  condition,
});

const openSequence = async (steps: unknown[], parameters: unknown[] = []) => {
  getSequenceMock.mockResolvedValue({ id: 'seq-1', name: 'Daily', version: 3, steps, parameters } as any);
  render(<SequencesPage />);
  fireEvent.click(await screen.findByRole('button', { name: 'Daily' }));
  await screen.findByRole('button', { name: 'Back' });
};

const savedSteps = () => (updateSequenceMock.mock.calls[0][1] as { steps: any[] }).steps;

describe('SequencesPage step panel fields (feature 211)', () => {
  beforeEach(() => {
    jest.resetAllMocks();
    listCommandsMock.mockResolvedValue([
      { id: 'cmd-1', name: 'Command One' },
      { id: 'cmd-2', name: 'Command Two' },
      { id: 'cmd-3', name: 'Command Three' },
    ] as any);
    listSequencesMock.mockResolvedValue([{ id: 'seq-1', name: 'Daily', steps: [] }] as any);
    updateSequenceMock.mockResolvedValue({ id: 'seq-1', name: 'Daily', steps: [] } as any);
  });

  it('the command step panel shows readable condition texts and "None" first', async () => {
    await openSequence([command('step-1', 'cmd-1')]);
    openStepEditor('Command One');
    const select = within(stepEditorPanel()).getByLabelText('Condition') as HTMLSelectElement;
    expect(Array.from(select.options).map((o) => o.textContent)).toEqual([
      'None', 'Image shows', 'Result of a step', 'Result of a command step', 'Image that matched', 'Parameter value',
    ]);
    expect(Array.from(select.options).map((o) => o.value)).toEqual([
      'none', 'imageVisible', 'commandOutcome', 'commandStepOutcome', 'matchedImage', 'parameter',
    ]);
    expect(within(stepEditorPanel()).getByText('The step runs only when the condition is true.')).toBeInTheDocument();
    expect(within(stepEditorPanel()).queryByRole('switch')).toBeNull();
  });

  it('the command step panel shows the Step select with the earlier steps, a result segmented control, and NOT', async () => {
    await openSequence([command('step-1', 'cmd-1'), command('step-2', 'cmd-2', { type: 'commandOutcome', stepRef: 'step-1', expectedState: 'failed', negate: true })]);
    openStepEditor('Command Two');
    const panel = within(stepEditorPanel());
    const stepSelect = panel.getByLabelText('Step') as HTMLSelectElement;
    expect(Array.from(stepSelect.options).map((o) => o.textContent)).toEqual(['Select a step', 'Step 1 · Command One']);
    expect(stepSelect.value).toBe('step-1');
    expect(panel.getByRole('radiogroup', { name: 'Expected result' })).toBeInTheDocument();
    expect(panel.getByRole('radio', { name: 'Failed' })).toHaveAttribute('aria-checked', 'true');
    const negate = panel.getByRole('switch', { name: 'Invert the condition (NOT)' });
    expect(negate.getAttribute('data-testid')).toMatch(/^step-condition-negate-/);
    expect(negate).toHaveAttribute('aria-checked', 'true');
    expect(panel.getByText('The step runs when the condition is false.')).toBeInTheDocument();
  });

  it('the command step panel keeps a stored step reference that is not in the list', async () => {
    await openSequence([command('step-1', 'cmd-1', { type: 'commandOutcome', stepRef: 'ghost', expectedState: 'success' })]);
    openStepEditor('Command One');
    const stepSelect = within(stepEditorPanel()).getByLabelText('Step') as HTMLSelectElement;
    expect(stepSelect.value).toBe('ghost');
    expect(Array.from(stepSelect.options).map((o) => o.value)).toEqual(['', 'ghost']);
  });

  it('the command step panel shows Step and Command step and the four result segments', async () => {
    await openSequence([command('step-1', 'cmd-1'), command('step-2', 'cmd-2', { type: 'commandStepOutcome', stepRef: 'step-1', commandStepOrder: 2, expectedState: '' })]);
    openStepEditor('Command Two');
    const panel = within(stepEditorPanel());
    expect(panel.getByLabelText('Step')).toBeInTheDocument();
    expect(panel.getByLabelText('Command step')).toHaveValue(2);
    const group = panel.getByRole('radiogroup', { name: 'Expected result' });
    expect(within(group).getAllByRole('radio').map((r) => r.textContent)).toEqual(['Ran', 'Not found', 'Timed out', 'Found']);
    within(group).getAllByRole('radio').forEach((radio) => expect(radio).toHaveAttribute('aria-checked', 'false'));
    fireEvent.click(panel.getByRole('radio', { name: 'Timed out' }));
    applyStepEditor();
    expect(screen.getByText('If command step 2 is timed out')).toBeInTheDocument();
  });

  it('the command step panel shows the operator as a segmented control with names', async () => {
    await openSequence([command('step-1', 'cmd-1', { type: 'parameter', name: 'tier', operator: 'notEquals', value: 'gold' })]);
    openStepEditor('Command One');
    const panel = within(stepEditorPanel());
    expect(panel.getByLabelText('Parameter')).toHaveValue('tier');
    const operators = panel.getAllByRole('radio').filter((r) => r.getAttribute('aria-label'));
    expect(operators.map((r) => r.textContent)).toEqual(['=', '≠', '>', '<']);
    expect(panel.getByRole('radio', { name: 'not equals' })).toHaveAttribute('aria-checked', 'true');
    expect(panel.getByLabelText('Value')).toHaveValue('gold');
  });

  it('the wait step panel uses the new labels', async () => {
    await openSequence([{
      stepId: 'w1',
      stepType: 'Action',
      primitiveAction: { type: 'WaitForImage', schemaVersion: 'v1', payload: { timeoutMs: 5000, detectionTarget: { referenceImageId: 'toast', confidence: 0.9 } } },
      condition: null,
    }]);
    openStepEditor(/^Edit Wait for image/);
    const panel = within(stepEditorPanel());
    expect(panel.getByLabelText('Image')).toHaveValue('toast');
    expect(panel.getByLabelText('Minimum similarity')).toHaveValue('0.9');
    expect(panel.getByLabelText('Timeout (ms)')).toHaveValue('5000');
    expect(panel.getByLabelText('Wait until')).toBeInTheDocument();
    expect(panel.queryByLabelText('Wait timeout (ms)')).toBeNull();
    expect(panel.queryByLabelText('Wait image ID')).toBeNull();
  });

  it('the Edit if panel lists the earlier steps in the Step select', async () => {
    await openSequence([
      command('step-1', 'cmd-1'),
      { stepId: 'if-1', stepType: 'If', if: { condition: { type: 'commandOutcome', stepRef: 'step-1', expectedState: 'success' } }, body: [] },
    ]);
    openStepEditor('If step step-1 is success');
    const stepSelect = within(stepEditorPanel()).getByLabelText('Step') as HTMLSelectElement;
    expect(Array.from(stepSelect.options).map((o) => o.textContent)).toEqual(['Select a step', 'Step 1 · Command One']);
    expect(stepSelect.value).toBe('step-1');
  });

  it('the Edit break panel lists the earlier steps of the same loop and not the later ones', async () => {
    await openSequence([{
      stepId: 'loop-1', stepType: 'Loop', loop: { loopType: 'count', count: 2 },
      body: [
        command('c1', 'cmd-1'),
        { stepId: 'brk', stepType: 'Break', breakCondition: { type: 'commandOutcome', stepRef: 'c1', expectedState: 'failed' } },
        command('c2', 'cmd-2'),
      ],
    }]);
    openStepEditor('Break');
    const stepSelect = within(stepEditorPanel()).getByLabelText('Step') as HTMLSelectElement;
    const texts = Array.from(stepSelect.options).map((o) => o.textContent);
    expect(texts).toEqual(['Select a step', 'Step 1 · Repeat 2 times', 'Step 1.1 · Command One']);
    expect(stepSelect.value).toBe('c1');
  });

  it('the Edit break panel applies a changed mode and a chosen step', async () => {
    await openSequence([{
      stepId: 'loop-1', stepType: 'Loop', loop: { loopType: 'count', count: 2 },
      body: [command('c1', 'cmd-1'), { stepId: 'brk', stepType: 'Break', breakCondition: null }],
    }]);
    openStepEditor('Break');
    const panel = within(stepEditorPanel());
    fireEvent.click(panel.getByRole('radio', { name: 'When a condition is true' }));
    fireEvent.change(panel.getByLabelText('Condition'), { target: { value: 'commandOutcome' } });
    fireEvent.change(panel.getByLabelText('Step'), { target: { value: 'c1' } });
    fireEvent.click(panel.getByRole('radio', { name: 'Failed' }));
    applyStepEditor();
    expect(screen.getByText('If step c1 is failed')).toBeInTheDocument();
  });

  it('Apply with no change keeps every stored condition (round trip)', async () => {
    const steps: any[] = [
      command('s1', 'cmd-1', { type: 'parameter', name: 'tier', operator: 'notEquals', value: 'gold' }),
      command('s2', 'cmd-2', { type: 'commandOutcome', stepRef: 's1', expectedState: 'failed', negate: true }),
      { stepId: 'if-1', stepType: 'If', if: { condition: { type: 'imageVisible', imageId: 'x', minSimilarity: 0.9, negate: true } }, body: [], elseBody: null },
      {
        stepId: 'loop-1', stepType: 'Loop',
        loop: {
          loopType: 'while',
          condition: { type: 'commandStepOutcome', stepRef: 's1', commandStepOrder: 2, expectedState: 'image_detected' },
          maxIterations: 10,
          exitOnMaxIterations: true,
        },
        body: [{ stepId: 'brk', stepType: 'Break', breakCondition: { type: 'commandOutcome', stepRef: 's2', expectedState: 'skipped' } }],
      },
    ];
    await openSequence(steps, [{ name: 'tier', type: 'text', required: false }]);
    const editButtons = screen.getAllByRole('button', { name: /^Edit / });
    expect(editButtons).toHaveLength(5);
    for (let i = 0; i < editButtons.length; i += 1) {
      fireEvent.click(screen.getAllByRole('button', { name: /^Edit / })[i]);
      applyStepEditor();
    }
    fireEvent.click(screen.getByText('Save'));
    await waitFor(() => expect(updateSequenceMock).toHaveBeenCalled());

    const saved = savedSteps();
    expect(saved[0].condition).toEqual(steps[0].condition);
    expect(saved[1].condition).toEqual(steps[1].condition);
    expect(saved[2].if).toEqual(steps[2].if);
    expect(saved[3].loop).toEqual(steps[3].loop);
    expect(saved[3].body[0].breakCondition).toEqual(steps[3].body[0].breakCondition);
  });

  it('Cancel of the Edit loop panel keeps the maximum and the switch', async () => {
    await openSequence([{
      stepId: 'loop-1', stepType: 'Loop',
      loop: { loopType: 'repeatUntil', condition: { type: 'imageVisible', imageId: 'x', minSimilarity: null }, maxIterations: 4 },
      body: [],
    }]);
    openStepEditor(/^Edit Repeat until/);
    const panel = within(stepEditorPanel());
    expect(panel.getByLabelText('Maximum repeats')).toHaveValue(4);
    fireEvent.click(panel.getByRole('switch', { name: 'Continue at the maximum' }));
    cancelStepEditor();
    openStepEditor(/^Edit Repeat until/);
    expect(within(stepEditorPanel()).getByRole('switch', { name: 'Continue at the maximum' })).toHaveAttribute('aria-checked', 'false');
  });
});
