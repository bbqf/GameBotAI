import { useEffect } from 'react';
import { useLeaveGuard } from './useLeaveGuard';

const LEAVE_QUESTION = 'You have unsaved changes. Leave this page?';

export const useUnsavedChangesPrompt = (dirty: boolean) => {
  useEffect(() => {
    const handler = (e: BeforeUnloadEvent) => {
      if (!dirty) return;
      e.preventDefault();
      e.returnValue = '';
      return '';
    };
    window.addEventListener('beforeunload', handler);
    return () => {
      window.removeEventListener('beforeunload', handler);
    };
  }, [dirty]);

  // Feature 239: a navigation control of the app asks the same question as the back arrow of the editor.
  useLeaveGuard(dirty, (proceed) => {
    if (window.confirm(LEAVE_QUESTION)) proceed();
  });

  const confirmNavigate = () => {
    if (!dirty) return true;
    return window.confirm(LEAVE_QUESTION);
  };

  return { confirmNavigate };
};
