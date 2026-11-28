import React from 'react';
import { fireEvent, render, screen, within } from '@testing-library/react';
import { StepEditorPanel } from '../StepEditorPanel';

const renderPanel = (overrides: Partial<React.ComponentProps<typeof StepEditorPanel>> = {}) => {
  const props = { open: true, title: 'Edit step', draftChanged: false, onApply: jest.fn(), onCancel: jest.fn(), ...overrides };
  render(
    <StepEditorPanel {...props}>
      <input aria-label="Field" />
    </StepEditorPanel>
  );
  return props;
};

describe('StepEditorPanel', () => {
  it('shows the title, the fields, Cancel, and Apply (last)', () => {
    renderPanel();
    const panel = screen.getByRole('dialog', { name: 'Edit step' });
    expect(within(panel).getByLabelText('Field')).toBeInTheDocument();
    const footerButtons = within(panel).getAllByRole('button').map((b) => b.textContent);
    expect(footerButtons.slice(-2)).toEqual(['Cancel', 'Apply']);
  });

  it('calls onApply for Apply', () => {
    const props = renderPanel();
    fireEvent.click(screen.getByRole('button', { name: 'Apply' }));
    expect(props.onApply).toHaveBeenCalledTimes(1);
    expect(props.onCancel).not.toHaveBeenCalled();
  });

  it('calls onCancel for Cancel, the close icon, and Escape', () => {
    const props = renderPanel();
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    fireEvent.click(screen.getByRole('button', { name: 'Close' }));
    fireEvent.keyDown(screen.getByRole('dialog'), { key: 'Escape' });
    expect(props.onCancel).toHaveBeenCalledTimes(3);
    expect(props.onApply).not.toHaveBeenCalled();
  });

  it('shows nothing when it is not open', () => {
    renderPanel({ open: false });
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('turns Apply off when disabled', () => {
    renderPanel({ disabled: true });
    expect(screen.getByRole('button', { name: 'Apply' })).toBeDisabled();
  });
});
