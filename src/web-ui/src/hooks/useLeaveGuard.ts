import { useEffect, useRef } from 'react';
import { registerLeaveGuard } from '../lib/leaveGuard';

/**
 * Register a leave guard while the page is mounted and `blocking` is true (feature 239).
 * `ask` asks the operator and calls `proceed` when the operator agrees to leave.
 */
export const useLeaveGuard = (blocking: boolean, ask: (proceed: () => void) => void): void => {
  const askRef = useRef(ask);
  askRef.current = ask;
  // The guard reads the ref, so that it stops to block at the render that ends the edits, before the cleanup runs.
  const blockingRef = useRef(blocking);
  blockingRef.current = blocking;

  useEffect(() => {
    if (!blocking) return undefined;
    return registerLeaveGuard({ isBlocking: () => blockingRef.current, ask: (proceed) => askRef.current(proceed) });
  }, [blocking]);
};
