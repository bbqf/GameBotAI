import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { SequencesPage } from '../SequencesPage';
import { getSequence, listSequences, updateSequence } from '../../services/sequences';
import { listCommands } from '../../services/commands';
import {
  answerStepDialog, applyStepEditor, cancelStepEditor, chooseStepMenuItem, confirmDialogElement, deleteStepRow, openStepEditor, stepEditorPanel,
} from '../../testUtils/stepEditor';

jest.mock('../../services/sequences');
jest.mock('../../services/commands');

jest.mock('../../components/stepthrough/StepThroughPanel', () => ({
  StepThroughPanel: ({ onClose }: { onClose: () => void }) => (
    <div data-testid="step-through-panel">
      <button type="button" onClick={onClose}>Close panel</button>
    </div>
  ),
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

const sequenceWith = (steps: unknown[]) => ({ id: 'seq-1', name: 'Daily', version: 3, steps });

const openSequence = async (steps: unknown[]) => {
  getSequenceMock.mockResolvedValue(sequenceWith(steps) as any);
  render(<SequencesPage />);
  fireEvent.click(await screen.findByRole('button', { name: 'Daily' }));
  await screen.findByRole('button', { name: 'Back' });
};

const savedSteps = () => (updateSequenceMock.mock.calls[0][1] as { steps: any[] }).steps;

const rowTitles = () => screen.getAllByTestId('step-row').map((row) => row.querySelector('.step-row__title')?.textContent);

describe('SequencesPage step editor (feature 208)', () => {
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

  describe('rows', () => {
    it('shows one row for each step with a number, the title, and the detail', async () => {
      await openSequence([command('step-1', 'cmd-1'), command('step-2', 'cmd-2', { type: 'imageVisible', imageId: 'logo', minSimilarity: null })]);
      const rows = screen.getAllByTestId('step-row');
      expect(rows).toHaveLength(2);
      expect(rows[0]).toHaveTextContent('1');
      expect(rows[0]).toHaveTextContent('Command One');
      expect(rows[0]).toHaveTextContent('No condition');
      expect(rows[1]).toHaveTextContent('2');
      expect(rows[1]).toHaveTextContent('If image logo is visible');
    });

    it('shows a loop block with the title, the detail, numbered children, and the add row', async () => {
      await openSequence([
        command('step-1', 'cmd-1'),
        {
          stepId: 'loop-1', stepType: 'Loop', loop: { loopType: 'count', count: 5 },
          body: [command('b1', 'cmd-1'), command('b2', 'cmd-2'), command('b3', 'cmd-3')],
        },
      ]);
      expect(screen.getByText('Repeat 5 times')).toBeInTheDocument();
      expect(screen.getByText('3 steps')).toBeInTheDocument();
      const block = screen.getByTestId('loop-block');
      expect(within(block).getByText('2.1')).toBeInTheDocument();
      expect(within(block).getByText('2.3')).toBeInTheDocument();
      expect(within(block).getByText('Add step to loop')).toBeInTheDocument();
      expect(within(block).getByTestId('add-if-step')).toHaveTextContent('Add if');
    });

    it('shows an if block with the then and else labels and the else numbers after the then numbers', async () => {
      await openSequence([{
        stepId: 'if-1', stepType: 'If', if: { condition: { type: 'imageVisible', imageId: 'x', minSimilarity: null } },
        body: [command('t1', 'cmd-1')], elseBody: [command('e1', 'cmd-2')],
      }]);
      const block = screen.getByTestId('if-block');
      expect(within(block).getByText('Then')).toBeInTheDocument();
      expect(within(block).getByText('Else')).toBeInTheDocument();
      expect(within(screen.getByTestId('if-then-branch')).getByText('1.1')).toBeInTheDocument();
      expect(within(screen.getByTestId('if-else-branch')).getByText('1.2')).toBeInTheDocument();
      expect(within(block).getByText('Add step to then')).toBeInTheDocument();
      expect(within(block).getByText('Add step to else')).toBeInTheDocument();
    });

    it('has no text buttons Edit, Delete, Remove Loop, or Remove If in the rows', async () => {
      await openSequence([{ stepId: 'loop-1', stepType: 'Loop', loop: { loopType: 'count', count: 2 }, body: [command('b1', 'cmd-1')] }]);
      expect(screen.queryByRole('button', { name: 'Edit' })).toBeNull();
      expect(screen.queryByText('Remove Loop')).toBeNull();
      expect(screen.queryByText('Remove If')).toBeNull();
      expect(screen.queryByText('Delete', { selector: '.step-row *' })).toBeNull();
    });
  });

  describe('panel', () => {
    it('opens the panel "Edit step" with the fields, Cancel, Apply, and marks the row', async () => {
      await openSequence([command('step-1', 'cmd-1')]);
      openStepEditor('Command One');
      const panel = stepEditorPanel();
      expect(screen.getByRole('dialog', { name: 'Edit step' })).toBe(panel);
      expect(within(panel).getByLabelText('Condition')).toBeInTheDocument();
      expect(within(panel).getByRole('button', { name: 'Cancel' })).toBeInTheDocument();
      expect(within(panel).getByRole('button', { name: 'Apply' })).toBeInTheDocument();
      expect(screen.getByTestId('step-row')).toHaveClass('step-row--selected');
    });

    it('Apply changes the step, shows the new summary, and sets the unsaved state', async () => {
      await openSequence([command('step-1', 'cmd-1')]);
      expect(screen.getByTestId('step-through-button')).toBeEnabled();
      openStepEditor('Command One');
      fireEvent.change(screen.getByLabelText('Condition'), { target: { value: 'imageVisible' } });
      fireEvent.change(screen.getByLabelText('Image'), { target: { value: 'logo' } });
      applyStepEditor();

      expect(screen.queryByRole('dialog', { name: 'Edit step' })).toBeNull();
      expect(screen.getByText('If image logo is visible')).toBeInTheDocument();
      // The unsaved state turns the step-through entry off.
      expect(screen.getByTestId('step-through-button')).toBeDisabled();

      fireEvent.click(screen.getByText('Save'));
      await waitFor(() => expect(updateSequenceMock).toHaveBeenCalled());
      expect(savedSteps()[0].condition).toMatchObject({ type: 'imageVisible', imageId: 'logo' });
    });

    it('Cancel keeps the step', async () => {
      await openSequence([command('step-1', 'cmd-1')]);
      openStepEditor('Command One');
      fireEvent.change(screen.getByLabelText('Condition'), { target: { value: 'imageVisible' } });
      cancelStepEditor();
      expect(screen.queryByRole('dialog', { name: 'Edit step' })).toBeNull();
      expect(screen.getByText('No condition')).toBeInTheDocument();
      expect(screen.getByTestId('step-through-button')).toBeEnabled();
    });

    it('Escape and the close icon drop the draft', async () => {
      await openSequence([command('step-1', 'cmd-1')]);
      openStepEditor('Command One');
      fireEvent.change(screen.getByLabelText('Condition'), { target: { value: 'imageVisible' } });
      fireEvent.keyDown(stepEditorPanel(), { key: 'Escape' });
      expect(screen.queryByRole('dialog', { name: 'Edit step' })).toBeNull();

      openStepEditor('Command One');
      fireEvent.change(screen.getByLabelText('Condition'), { target: { value: 'imageVisible' } });
      fireEvent.click(within(stepEditorPanel()).getByRole('button', { name: 'Close' }));
      expect(screen.queryByRole('dialog', { name: 'Edit step' })).toBeNull();
      expect(screen.getByText('No condition')).toBeInTheDocument();
    });

    it('opens "Edit loop" and Apply keeps the child steps', async () => {
      await openSequence([{ stepId: 'loop-1', stepType: 'Loop', loop: { loopType: 'count', count: 5 }, body: [command('b1', 'cmd-1'), command('b2', 'cmd-2')] }]);
      openStepEditor('Repeat 5 times');
      expect(screen.getByRole('dialog', { name: 'Edit loop' })).toBeInTheDocument();
      fireEvent.change(screen.getByTestId('loop-count-input'), { target: { value: '9' } });
      applyStepEditor();

      expect(screen.getByText('Repeat 9 times')).toBeInTheDocument();
      expect(screen.getByText('2 steps')).toBeInTheDocument();
      fireEvent.click(screen.getByText('Save'));
      await waitFor(() => expect(updateSequenceMock).toHaveBeenCalled());
      const loop = savedSteps()[0];
      expect(loop.loop.count).toBe(9);
      expect(loop.body).toHaveLength(2);
    });

    it('Apply of a loop keeps the children that changed while the panel was open', async () => {
      await openSequence([{ stepId: 'loop-1', stepType: 'Loop', loop: { loopType: 'count', count: 5 }, body: [command('b1', 'cmd-1')] }]);
      openStepEditor('Repeat 5 times');
      fireEvent.click(screen.getByTestId('add-body-step'));
      fireEvent.change(screen.getByTestId('loop-count-input'), { target: { value: '7' } });
      applyStepEditor();
      expect(screen.getByText('Repeat 7 times')).toBeInTheDocument();
      expect(screen.getByText('2 steps')).toBeInTheDocument();
    });

    it('opens "Edit if" and "Edit break" for those rows', async () => {
      await openSequence([{
        stepId: 'loop-1', stepType: 'Loop', loop: { loopType: 'count', count: 2 },
        body: [
          { stepId: 'brk', stepType: 'Break', breakCondition: null },
          { stepId: 'if-1', stepType: 'If', if: { condition: { type: 'imageVisible', imageId: 'x', minSimilarity: null } }, body: [] },
        ],
      }]);
      openStepEditor('Break');
      expect(screen.getByRole('dialog', { name: 'Edit break' })).toBeInTheDocument();
      expect(screen.getByRole('radio', { name: 'Always' })).toHaveAttribute('aria-checked', 'true');
      cancelStepEditor();

      openStepEditor('If image x is visible');
      expect(screen.getByRole('dialog', { name: 'Edit if' })).toBeInTheDocument();
      fireEvent.change(screen.getByTestId('if-condition-imageId'), { target: { value: 'y' } });
      applyStepEditor();
      expect(screen.getByText('If image y is visible')).toBeInTheDocument();
    });

    it('edits a break condition inside a loop and applies it', async () => {
      await openSequence([{ stepId: 'loop-1', stepType: 'Loop', loop: { loopType: 'count', count: 2 }, body: [{ stepId: 'brk', stepType: 'Break', breakCondition: null }] }]);
      openStepEditor('Break');
      fireEvent.click(screen.getByRole('radio', { name: 'When a condition is true' }));
      fireEvent.change(screen.getByTestId('break-imageId'), { target: { value: 'stop-sign' } });
      applyStepEditor();
      expect(screen.getByText('If image stop-sign is visible')).toBeInTheDocument();
    });

    it('asks "Drop the changes to this step?" when another row opens with a changed draft', async () => {
      await openSequence([command('step-1', 'cmd-1'), command('step-2', 'cmd-2')]);
      openStepEditor('Command One');
      fireEvent.change(screen.getByLabelText('Condition'), { target: { value: 'imageVisible' } });
      fireEvent.click(screen.getByRole('button', { name: 'Edit Command Two' }));

      expect(within(confirmDialogElement()).getByText('Drop the changes to this step?')).toBeInTheDocument();
      // Cancel keeps the current panel.
      answerStepDialog('Cancel');
      expect(screen.getByTestId('step-editor-panel')).toBeInTheDocument();
      expect(screen.getAllByTestId('step-row')[0]).toHaveClass('step-row--selected');

      fireEvent.click(screen.getByRole('button', { name: 'Edit Command Two' }));
      answerStepDialog('Drop changes');
      expect(screen.getAllByTestId('step-row')[1]).toHaveClass('step-row--selected');
      expect(screen.getAllByTestId('step-row')[0]).not.toHaveClass('step-row--selected');
      // The dropped draft did not change the first step.
      expect(screen.getAllByText('No condition')).toHaveLength(2);
    });

    it('opens the other row at once when the draft has no change', async () => {
      await openSequence([command('step-1', 'cmd-1'), command('step-2', 'cmd-2')]);
      openStepEditor('Command One');
      fireEvent.click(screen.getByRole('button', { name: 'Edit Command Two' }));
      expect(document.querySelector('.ui-dialog')).toBeNull();
      expect(screen.getAllByTestId('step-row')[1]).toHaveClass('step-row--selected');
    });

    it('shows a hint in the message area while the draft differs from the step', async () => {
      await openSequence([command('step-1', 'cmd-1')]);
      const hint = 'The open step has changes that are not applied.';
      openStepEditor('Command One');
      expect(screen.queryByText(hint)).toBeNull();
      fireEvent.change(screen.getByLabelText('Condition'), { target: { value: 'imageVisible' } });
      expect(screen.getByText(hint)).toBeInTheDocument();
      // The hint goes away when the panel closes.
      cancelStepEditor();
      expect(screen.queryByText(hint)).toBeNull();
    });

    it('Save saves the form data without the unapplied draft', async () => {
      await openSequence([command('step-1', 'cmd-1')]);
      openStepEditor('Command One');
      fireEvent.change(screen.getByLabelText('Condition'), { target: { value: 'imageVisible' } });
      fireEvent.change(screen.getByLabelText('Name *'), { target: { value: 'Daily 2' } });
      fireEvent.click(screen.getByText('Save'));
      await waitFor(() => expect(updateSequenceMock).toHaveBeenCalled());
      expect(savedSteps()[0].condition).toBeNull();
    });

    it('opening the step panel closes the step-through panel', async () => {
      await openSequence([command('step-1', 'cmd-1')]);
      fireEvent.click(screen.getByTestId('step-through-button'));
      expect(screen.getByTestId('step-through-panel')).toBeInTheDocument();
      openStepEditor('Command One');
      expect(screen.queryByTestId('step-through-panel')).toBeNull();
      expect(screen.getByTestId('step-editor-panel')).toBeInTheDocument();
    });

    it('opening the step-through panel closes the step panel', async () => {
      await openSequence([command('step-1', 'cmd-1')]);
      openStepEditor('Command One');
      fireEvent.click(screen.getByTestId('step-through-button'));
      expect(screen.queryByTestId('step-editor-panel')).toBeNull();
      expect(screen.getByTestId('step-through-panel')).toBeInTheDocument();
    });

    it('the back arrow closes the page and the draft is gone', async () => {
      await openSequence([command('step-1', 'cmd-1')]);
      openStepEditor('Command One');
      fireEvent.change(screen.getByLabelText('Condition'), { target: { value: 'imageVisible' } });
      fireEvent.click(screen.getByRole('button', { name: 'Back' }));
      await waitFor(() => expect(screen.queryByRole('button', { name: 'Back' })).toBeNull());
      expect(screen.queryByTestId('step-editor-panel')).toBeNull();
    });

    it('the panel closes when its step is deleted', async () => {
      await openSequence([command('step-1', 'cmd-1'), command('step-2', 'cmd-2')]);
      openStepEditor('Command One');
      deleteStepRow('Command One');
      expect(screen.queryByTestId('step-editor-panel')).toBeNull();
    });

    it('moves the form left while the panel is open', async () => {
      await openSequence([command('step-1', 'cmd-1')]);
      const form = document.querySelector('.ui-form') as HTMLElement;
      expect(form).not.toHaveClass('ui-form--with-panel');
      openStepEditor('Command One');
      expect(form).toHaveClass('ui-form--with-panel');
    });

    it('edits the command of a child step in the panel', async () => {
      await openSequence([{ stepId: 'loop-1', stepType: 'Loop', loop: { loopType: 'count', count: 2 }, body: [command('b1', 'cmd-1')] }]);
      openStepEditor('Command One');
      fireEvent.change(screen.getByTestId('loop-body-command-select'), { target: { value: 'cmd-3' } });
      applyStepEditor();
      expect(screen.getByRole('button', { name: 'Edit Command Three' })).toBeInTheDocument();
      fireEvent.click(screen.getByText('Save'));
      await waitFor(() => expect(updateSequenceMock).toHaveBeenCalled());
      expect(savedSteps()[0].body[0].primitiveAction.payload.commandId).toBe('cmd-3');
    });
  });

  describe('row actions', () => {
    it('Duplicate of a loop adds a copy with new ids; an edit of the copy does not change the original', async () => {
      await openSequence([{ stepId: 'step-1', stepType: 'Loop', loop: { loopType: 'count', count: 2 }, body: [command('b1', 'cmd-1'), command('b2', 'cmd-2')] }]);
      fireEvent.click(screen.getByRole('button', { name: 'Duplicate Repeat 2 times' }));
      expect(screen.getAllByTestId('loop-block')).toHaveLength(2);
      expect(screen.getAllByTestId('loop-body-step')).toHaveLength(4);

      fireEvent.click(screen.getAllByRole('button', { name: 'Edit Repeat 2 times' })[1]);
      fireEvent.change(screen.getByTestId('loop-count-input'), { target: { value: '9' } });
      applyStepEditor();
      expect(screen.getByText('Repeat 2 times')).toBeInTheDocument();
      expect(screen.getByText('Repeat 9 times')).toBeInTheDocument();

      fireEvent.click(screen.getByText('Save'));
      await waitFor(() => expect(updateSequenceMock).toHaveBeenCalled());
      const steps = savedSteps();
      expect(steps).toHaveLength(2);
      expect(steps[0].loop.count).toBe(2);
      expect(steps[1].loop.count).toBe(9);
      expect(steps[1].body).toHaveLength(2);
      // The copy gets new step ids, so a condition never refers to two steps.
      expect(steps[1].stepId).not.toBe(steps[0].stepId);
      expect(steps[1].body.map((s: any) => s.stepId)).not.toEqual(steps[0].body.map((s: any) => s.stepId));
    });

    it('Duplicate of a command step adds one more row with the same title after the step', async () => {
      await openSequence([command('step-1', 'cmd-1'), command('step-2', 'cmd-2')]);
      fireEvent.click(screen.getByRole('button', { name: 'Duplicate Command One' }));
      expect(rowTitles()).toEqual(['Command One', 'Command One', 'Command Two']);
    });

    it('Duplicate keeps the parameter bindings of the step', async () => {
      await openSequence([{ ...command('step-1', 'cmd-1'), parameterBindings: [{ name: 'p', value: 'v' }] }]);
      fireEvent.click(screen.getByRole('button', { name: 'Duplicate Command One' }));
      fireEvent.click(screen.getByText('Save'));
      await waitFor(() => expect(updateSequenceMock).toHaveBeenCalled());
      const steps = savedSteps();
      expect(steps).toHaveLength(2);
      expect(steps[1].parameterBindings).toEqual(steps[0].parameterBindings);
    });

    it('Move up is off for the first step and Move down moves it down in the order and in the payload', async () => {
      await openSequence([command('step-1', 'cmd-1'), command('step-2', 'cmd-2')]);
      fireEvent.click(screen.getByRole('button', { name: 'More actions for Command One' }));
      expect(screen.getByRole('menuitem', { name: 'Move up' })).toHaveAttribute('aria-disabled', 'true');
      fireEvent.click(screen.getByRole('menuitem', { name: 'Move down' }));
      expect(rowTitles()).toEqual(['Command Two', 'Command One']);

      fireEvent.click(screen.getByText('Save'));
      await waitFor(() => expect(updateSequenceMock).toHaveBeenCalled());
      expect(savedSteps().map((s) => s.primitiveAction.payload.commandId)).toEqual(['cmd-2', 'cmd-1']);
    });

    it('Move down is off for the last step', async () => {
      await openSequence([command('step-1', 'cmd-1'), command('step-2', 'cmd-2')]);
      fireEvent.click(screen.getByRole('button', { name: 'More actions for Command Two' }));
      expect(screen.getByRole('menuitem', { name: 'Move down' })).toHaveAttribute('aria-disabled', 'true');
    });

    it('moves a child inside its own scope only', async () => {
      await openSequence([{ stepId: 'loop-1', stepType: 'Loop', loop: { loopType: 'count', count: 2 }, body: [command('b1', 'cmd-1'), command('b2', 'cmd-2')] }]);
      chooseStepMenuItem('Command One', 'Move down');
      expect(rowTitles()).toEqual(['Repeat 2 times', 'Command Two', 'Command One']);
    });

    it('Delete asks first; Cancel keeps the step; Delete removes it', async () => {
      await openSequence([command('step-1', 'cmd-1'), command('step-2', 'cmd-2')]);
      chooseStepMenuItem('Command One', 'Delete');
      const dialog = confirmDialogElement();
      expect(within(dialog).getByText('Delete Command One?')).toBeInTheDocument();
      expect(within(dialog).getByText('The step goes away from this form. Save to keep the change.')).toBeInTheDocument();
      answerStepDialog('Cancel');
      expect(rowTitles()).toEqual(['Command One', 'Command Two']);

      chooseStepMenuItem('Command One', 'Delete');
      answerStepDialog('Delete');
      expect(rowTitles()).toEqual(['Command Two']);
    });

    it('Delete of a block names the number of child steps', async () => {
      await openSequence([{ stepId: 'loop-1', stepType: 'Loop', loop: { loopType: 'count', count: 2 }, body: [command('b1', 'cmd-1'), command('b2', 'cmd-2')] }]);
      chooseStepMenuItem('Repeat 2 times', 'Delete');
      expect(within(confirmDialogElement()).getByText('The block and its 2 steps go away from this form. Save to keep the change.')).toBeInTheDocument();
      answerStepDialog('Delete');
      expect(screen.queryByTestId('loop-block')).toBeNull();
    });

    it('the row menu of an if has Add else, then Remove else', async () => {
      await openSequence([{ stepId: 'if-1', stepType: 'If', if: { condition: { type: 'imageVisible', imageId: 'x', minSimilarity: null } }, body: [] }]);
      expect(screen.queryByTestId('if-else-branch')).toBeNull();
      chooseStepMenuItem('If image x is visible', 'Add else');
      expect(screen.getByTestId('if-else-branch')).toBeInTheDocument();

      // An empty else branch goes away with no question.
      chooseStepMenuItem('If image x is visible', 'Remove else');
      expect(document.querySelector('.ui-dialog')).toBeNull();
      expect(screen.queryByTestId('if-else-branch')).toBeNull();
    });

    it('Remove else with steps asks first', async () => {
      await openSequence([{
        stepId: 'if-1', stepType: 'If', if: { condition: { type: 'imageVisible', imageId: 'x', minSimilarity: null } },
        body: [], elseBody: [command('e1', 'cmd-1'), command('e2', 'cmd-2')],
      }]);
      chooseStepMenuItem('If image x is visible', 'Remove else');
      expect(within(confirmDialogElement()).getByText('Remove the else branch and its 2 steps?')).toBeInTheDocument();
      answerStepDialog('Cancel');
      expect(screen.getByTestId('if-else-branch')).toBeInTheDocument();

      chooseStepMenuItem('If image x is visible', 'Remove else');
      answerStepDialog('Remove else');
      expect(screen.queryByTestId('if-else-branch')).toBeNull();
    });

    it('add buttons add rows and set the unsaved state', async () => {
      await openSequence([{ stepId: 'loop-1', stepType: 'Loop', loop: { loopType: 'count', count: 2 }, body: [] }]);
      expect(screen.getByTestId('step-through-button')).toBeEnabled();
      fireEvent.click(screen.getByTestId('add-body-step'));
      fireEvent.click(screen.getByTestId('add-break-step'));
      fireEvent.click(screen.getByTestId('add-if-step'));
      expect(screen.getAllByTestId('loop-body-step')).toHaveLength(3);
      expect(screen.getByTestId('step-through-button')).toBeDisabled();
    });

    it('Delete of a child inside an if branch works', async () => {
      await openSequence([{
        stepId: 'if-1', stepType: 'If', if: { condition: { type: 'imageVisible', imageId: 'x', minSimilarity: null } },
        body: [command('t1', 'cmd-1'), command('t2', 'cmd-2')],
      }]);
      deleteStepRow('Command One');
      expect(screen.getAllByTestId('if-then-step')).toHaveLength(1);
      expect(screen.getByRole('button', { name: 'Edit Command Two' })).toBeInTheDocument();
    });
  });
});
