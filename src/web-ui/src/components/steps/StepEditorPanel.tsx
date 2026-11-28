import React from 'react';
import { Button, FooterBar, SidePanel } from '../ui';

export type StepEditorPanelProps = {
  open: boolean;
  /** For example "Edit step" or "Edit loop". */
  title: string;
  /** True while the draft differs from the step. */
  draftChanged: boolean;
  disabled?: boolean;
  onApply: () => void;
  /** Cancel, the close icon, and Escape call this. The draft is dropped. */
  onCancel: () => void;
  /** The fields. They change the draft. */
  children: React.ReactNode;
};

/** The side panel of one step (feature 208): the fields of a draft copy, Cancel, and Apply (last). */
export const StepEditorPanel: React.FC<StepEditorPanelProps> = ({ open, title, draftChanged, disabled, onApply, onCancel, children }) => (
  <SidePanel open={open} title={title} onClose={onCancel} testId="step-editor-panel">
    <div className="ui-side-panel__form-content step-editor-panel__fields" data-draft-changed={draftChanged ? 'true' : 'false'}>
      {children}
    </div>
    <FooterBar
      right={(
        <>
          <Button variant="secondary" onClick={onCancel}>Cancel</Button>
          <Button variant="primary" disabled={disabled} onClick={onApply}>Apply</Button>
        </>
      )}
    />
  </SidePanel>
);
