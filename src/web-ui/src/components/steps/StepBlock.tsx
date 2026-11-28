import React from 'react';
import './steps.css';

export type StepBlockProps = {
  kind: 'loop' | 'if';
  /** The block row (a StepRow). */
  header: React.ReactNode;
  /** The lists of child steps and the add rows. */
  children?: React.ReactNode;
  testId?: string;
};

/** A loop or an if: a colored left border, the block row, and the indented children. */
export const StepBlock: React.FC<StepBlockProps> = ({ kind, header, children, testId }) => (
  <div className={`step-block step-block--${kind}`} data-testid={testId}>
    {header}
    <div className="step-block__children">{children}</div>
  </div>
);

export type StepAddRowProps = {
  label: string;
  children: React.ReactNode;
};

/** The last row of a child list: a label and small buttons that add a step. */
export const StepAddRow: React.FC<StepAddRowProps> = ({ label, children }) => (
  <div className="step-block__add">
    <span className="step-block__add-label">{label}</span>
    {children}
  </div>
);
