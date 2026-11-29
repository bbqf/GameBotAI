import React, { useEffect, useId, useRef } from 'react';
import { Button } from './Button';

export type InfoDialogProps = {
  open: boolean;
  title: string;
  /** The text of the dialog. */
  children: React.ReactNode;
  closeText?: string;
  onClose: () => void;
};

/** A dialog that only shows text and has one "Close" button (feature 212). It uses the style of ConfirmDialog. */
export const InfoDialog: React.FC<InfoDialogProps> = ({ open, title, children, closeText = 'Close', onClose }) => {
  const titleId = useId();
  const closeRef = useRef<HTMLButtonElement>(null);
  const onCloseRef = useRef(onClose);
  onCloseRef.current = onClose;

  useEffect(() => {
    if (!open) return;
    const previous = document.activeElement as HTMLElement | null;
    closeRef.current?.focus();
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onCloseRef.current();
    };
    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('keydown', onKeyDown);
      previous?.focus?.();
    };
  }, [open]);

  if (!open) return null;

  return (
    <div className="ui-dialog__backdrop">
      <div className="ui-dialog ui-dialog--info" role="dialog" aria-modal="true" aria-labelledby={titleId}>
        <h3 id={titleId} className="ui-dialog__title">{title}</h3>
        <div className="ui-dialog__details">{children}</div>
        <div className="ui-dialog__buttons">
          <Button ref={closeRef} variant="secondary" onClick={onClose}>{closeText}</Button>
        </div>
      </div>
    </div>
  );
};
