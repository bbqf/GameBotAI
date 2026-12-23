/**
 * The leave guard (feature 239). A page with unsaved edits registers a guard. Each navigation control calls
 * `requestLeave`, so that the operator gets one question before the page goes away.
 */
export type LeaveGuard = {
  /** True when the page has edits that the operator can lose. */
  isBlocking: () => boolean;
  /** Ask the operator. Call `proceed` when the operator agrees to leave. Do not call it when the operator stays. */
  ask: (proceed: () => void) => void;
};

const guards: LeaveGuard[] = [];

const remove = (guard: LeaveGuard): void => {
  const index = guards.indexOf(guard);
  if (index >= 0) guards.splice(index, 1);
};

/** The newest guard that blocks, or undefined. */
const blockingGuard = (): LeaveGuard | undefined =>
  [...guards].reverse().find((guard) => guard.isBlocking());

/** Add a guard. The return value removes this guard only. */
export const registerLeaveGuard = (guard: LeaveGuard): (() => void) => {
  guards.push(guard);
  return () => remove(guard);
};

/** True when a page has unsaved edits and a leave must wait for the operator. */
export const shouldBlockLeave = (): boolean => blockingGuard() !== undefined;

/**
 * Run `proceed` when no guard blocks. If not, ask the newest blocking guard one time. Before `proceed` runs after
 * the question, the guard is removed, so that the next step is not asked again.
 */
export const requestLeave = (proceed: () => void): void => {
  const guard = blockingGuard();
  if (!guard) {
    proceed();
    return;
  }
  guard.ask(() => {
    remove(guard);
    proceed();
  });
};
