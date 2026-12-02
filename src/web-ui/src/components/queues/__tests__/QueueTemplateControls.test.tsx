import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { QueueTemplateControls } from '../QueueTemplateControls';
import { getQueueTemplate, listQueueTemplates } from '../../../services/queueTemplates';
import { ApiError } from '../../../lib/api';

jest.mock('../../../services/queueTemplates');

const listMock = listQueueTemplates as jest.MockedFunction<typeof listQueueTemplates>;

beforeEach(() => {
  jest.resetAllMocks();
  listMock.mockResolvedValue([] as any);
});

const renderControls = (overrides: Partial<React.ComponentProps<typeof QueueTemplateControls>> = {}) => {
  const onSaveTemplate = overrides.onSaveTemplate ?? jest.fn().mockResolvedValue(undefined);
  const onLoadTemplate = overrides.onLoadTemplate ?? jest.fn();
  render(
    <QueueTemplateControls
      associatedTemplateName={overrides.associatedTemplateName}
      status={overrides.status ?? 'Stopped'}
      onSaveTemplate={onSaveTemplate}
      onLoadTemplate={onLoadTemplate}
      saveResult={overrides.saveResult}
      pendingConfirm={overrides.pendingConfirm}
      templateOnly={overrides.templateOnly}
    />
  );
  return { onSaveTemplate, onLoadTemplate };
};

/** Opens the name form with the button "Save to template". */
const openSaveForm = () => {
  fireEvent.click(screen.getByRole('button', { name: 'Save to template' }));
  return screen.getByRole('form', { name: 'Save to template' });
};

describe('QueueTemplateControls', () => {
  it('shows the card Template with the linked name, or a dash when no template is linked', () => {
    renderControls();
    expect(screen.getByRole('heading', { name: 'Template' })).toBeInTheDocument();
    expect(screen.getByText('Linked to')).toBeInTheDocument();
    expect(screen.getByText('—')).toBeInTheDocument();
  });

  it('shows the associated template name', () => {
    renderControls({ associatedTemplateName: 'Daily Farm' });
    expect(screen.getByText('Daily Farm')).toBeInTheDocument();
  });

  it('keeps the name form and the load list closed by default', () => {
    renderControls();
    expect(screen.queryByRole('form', { name: 'Save to template' })).not.toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Load template' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Template name')).not.toBeInTheDocument();
  });

  it('opens the name form with the linked name filled in', () => {
    renderControls({ associatedTemplateName: 'Daily Farm' });
    const form = openSaveForm();
    expect(within(form).getByLabelText('Template name')).toHaveValue('Daily Farm');
  });

  it('saves under the linked name with overwrite = true, in one step', async () => {
    const { onSaveTemplate } = renderControls({ associatedTemplateName: 'Daily Farm' });
    const form = openSaveForm();
    fireEvent.click(within(form).getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(onSaveTemplate).toHaveBeenCalledWith('Daily Farm', true));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('saves a brand-new name with overwrite = false', async () => {
    const { onSaveTemplate } = renderControls();
    const form = openSaveForm();
    fireEvent.change(within(form).getByLabelText('Template name'), { target: { value: 'Fresh' } });
    fireEvent.click(within(form).getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(onSaveTemplate).toHaveBeenCalledWith('Fresh', false));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('applies a new typed name to a queue that has a template, with overwrite = false', async () => {
    const { onSaveTemplate } = renderControls({ associatedTemplateName: 'Daily Farm' });
    const form = openSaveForm();
    fireEvent.change(within(form).getByLabelText('Template name'), { target: { value: 'Weekly Farm' } });
    fireEvent.click(within(form).getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(onSaveTemplate).toHaveBeenCalledWith('Weekly Farm', false));
  });

  it('shows a name validation error when Save is clicked with an empty name', () => {
    const { onSaveTemplate } = renderControls();
    const form = openSaveForm();
    fireEvent.change(within(form).getByLabelText('Template name'), { target: { value: '   ' } });
    fireEvent.click(within(form).getByRole('button', { name: 'Save' }));
    expect(screen.getByRole('alert')).toHaveTextContent(/required/i);
    expect(onSaveTemplate).not.toHaveBeenCalled();
  });

  it('closes the name form with Cancel and saves nothing', () => {
    const { onSaveTemplate } = renderControls({ associatedTemplateName: 'Daily Farm' });
    const form = openSaveForm();
    fireEvent.click(within(form).getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('form', { name: 'Save to template' })).not.toBeInTheDocument();
    expect(onSaveTemplate).not.toHaveBeenCalled();
  });

  it('on a differing name that collides (409) asks to overwrite, then saves again with overwrite = true', async () => {
    const onSaveTemplate = jest
      .fn()
      .mockRejectedValueOnce(new ApiError(409, 'template_exists'))
      .mockResolvedValueOnce(undefined);
    renderControls({ onSaveTemplate, associatedTemplateName: 'Daily Farm' });

    const form = openSaveForm();
    fireEvent.change(within(form).getByLabelText('Template name'), { target: { value: 'Arena Grind' } });
    fireEvent.click(within(form).getByRole('button', { name: 'Save' }));

    const dialog = await screen.findByRole('dialog', { name: 'Overwrite template?' });
    expect(onSaveTemplate).toHaveBeenNthCalledWith(1, 'Arena Grind', false);
    fireEvent.click(within(dialog).getByRole('button', { name: 'Overwrite' }));
    await waitFor(() => expect(onSaveTemplate).toHaveBeenNthCalledWith(2, 'Arena Grind', true));
  });

  it('lists the templates with "Load…", loads the selected one, and closes the list', async () => {
    listMock.mockResolvedValue([{ id: 't1', name: 'Daily Farm', entryCount: 1, createdAt: null, updatedAt: null }] as any);
    const { onLoadTemplate } = renderControls();
    fireEvent.click(screen.getByRole('button', { name: 'Load…' }));
    const area = await screen.findByRole('region', { name: 'Load template' });
    fireEvent.click(await within(area).findByRole('button', { name: 'Load' }));
    expect(onLoadTemplate).toHaveBeenCalledWith('t1');
    await waitFor(() => expect(screen.queryByRole('region', { name: 'Load template' })).not.toBeInTheDocument());
  });

  it('turns "Load…" off while the queue runs', () => {
    renderControls({ associatedTemplateName: 'Daily Farm', status: 'Running' });
    expect(screen.getByRole('button', { name: 'Load…' })).toBeDisabled();
  });

  it('asks for the confirmation of the page in a dialog', () => {
    const onConfirm = jest.fn();
    const onCancel = jest.fn();
    renderControls({
      pendingConfirm: { title: 'Replace queue entries', message: 'Loading will replace the entries.', confirmText: 'Replace', onConfirm, onCancel },
    });
    const dialog = screen.getByRole('dialog', { name: 'Replace queue entries' });
    expect(dialog).toHaveTextContent('Loading will replace the entries.');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Replace' }));
    expect(onConfirm).toHaveBeenCalled();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }));
    expect(onCancel).toHaveBeenCalled();
  });

  it('in the template-only mode shows no save button, no name form, and no load button (feature 217)', () => {
    renderControls({ associatedTemplateName: 'Daily Farm', templateOnly: true, status: 'Running' });
    expect(screen.queryByRole('button', { name: 'Load…' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Save to template' })).not.toBeInTheDocument();
    expect(screen.queryByRole('form', { name: 'Save to template' })).not.toBeInTheDocument();
  });

  it('in the template-only mode shows the state of the automatic save', () => {
    const { rerender } = render(
      <QueueTemplateControls templateOnly status="Running" associatedTemplateName="Daily Farm" onSaveTemplate={jest.fn()} onLoadTemplate={jest.fn()} saveState={{ status: 'saving' }} />
    );
    expect(screen.getByRole('status')).toHaveTextContent('Saving…');

    rerender(<QueueTemplateControls templateOnly status="Running" associatedTemplateName="Daily Farm" onSaveTemplate={jest.fn()} onLoadTemplate={jest.fn()} saveState={{ status: 'saved' }} />);
    expect(screen.getByRole('status')).toHaveTextContent('All changes saved.');
  });

  it('in the template-only mode shows the error and a Try again button', () => {
    const onRetry = jest.fn();
    render(
      <QueueTemplateControls templateOnly status="Running" associatedTemplateName="Daily Farm" onSaveTemplate={jest.fn()} onLoadTemplate={jest.fn()} saveState={{ status: 'error', error: 'Template is locked.' }} onRetry={onRetry} />
    );
    expect(screen.getByRole('alert')).toHaveTextContent('Template is locked.');
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(onRetry).toHaveBeenCalledTimes(1);
  });

  it('renders a success save-result message in the card', () => {
    renderControls({ saveResult: { kind: 'success', message: 'Template "Daily Farm" saved successfully.' } });
    expect(screen.getByRole('status')).toHaveTextContent('Template "Daily Farm" saved successfully.');
  });

  it('renders an error save-result message in the card', () => {
    renderControls({ saveResult: { kind: 'error', message: 'Failed to save template' } });
    expect(screen.getByRole('alert')).toHaveTextContent('Failed to save template');
  });
});

describe('QueueTemplateControls: template that needs an upgrade (feature 171)', () => {
  it('shows the mark and the upgrade action for a template with no entry IDs', async () => {
    (getQueueTemplate as jest.MockedFunction<typeof getQueueTemplate>).mockResolvedValue({
      id: 't1', name: 'Daily', entryCount: 1, needsUpgrade: true, createdAt: null, updatedAt: null, entries: []
    });

    render(
      <QueueTemplateControls
        associatedTemplateName="Daily"
        associatedTemplateId="t1"
        status="Stopped"
        onSaveTemplate={jest.fn()}
        onLoadTemplate={jest.fn()}
      />
    );

    expect(await screen.findByTestId('needs-upgrade-mark')).toHaveTextContent('Needs upgrade');
    expect(screen.getByRole('button', { name: 'Upgrade template' })).toBeInTheDocument();
  });

  it('shows no mark when the queue gives no template ID', () => {
    render(
      <QueueTemplateControls
        associatedTemplateName="Daily"
        status="Stopped"
        onSaveTemplate={jest.fn()}
        onLoadTemplate={jest.fn()}
      />
    );

    expect(screen.queryByTestId('template-upgrade-notice')).not.toBeInTheDocument();
  });
});
