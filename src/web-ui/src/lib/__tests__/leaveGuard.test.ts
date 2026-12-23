import { registerLeaveGuard, requestLeave, shouldBlockLeave } from '../leaveGuard';

describe('leaveGuard (feature 239)', () => {
  const removers: Array<() => void> = [];
  const register = (blocking: boolean, ask = jest.fn()) => {
    removers.push(registerLeaveGuard({ isBlocking: () => blocking, ask }));
    return ask;
  };

  afterEach(() => removers.splice(0).forEach((remove) => remove()));

  it('runs proceed at once when there is no guard', () => {
    const proceed = jest.fn();

    requestLeave(proceed);

    expect(proceed).toHaveBeenCalledTimes(1);
    expect(shouldBlockLeave()).toBe(false);
  });

  it('does not ask a guard that does not block', () => {
    const ask = register(false);
    const proceed = jest.fn();

    requestLeave(proceed);

    expect(ask).not.toHaveBeenCalled();
    expect(proceed).toHaveBeenCalledTimes(1);
    expect(shouldBlockLeave()).toBe(false);
  });

  it('asks only the newest blocking guard, one time', () => {
    const older = register(true);
    const newer = register(true);
    register(false);
    const proceed = jest.fn();

    requestLeave(proceed);

    expect(newer).toHaveBeenCalledTimes(1);
    expect(older).not.toHaveBeenCalled();
    expect(proceed).not.toHaveBeenCalled();
    expect(shouldBlockLeave()).toBe(true);
  });

  it('removes the guard before proceed runs after a question', () => {
    register(true, jest.fn((go: () => void) => go()));
    let blockedInProceed = true;

    requestLeave(() => { blockedInProceed = shouldBlockLeave(); });

    expect(blockedInProceed).toBe(false);
  });

  it('runs nothing when the operator gives no answer', () => {
    register(true);
    const proceed = jest.fn();

    requestLeave(proceed);

    expect(proceed).not.toHaveBeenCalled();
  });

  it('removes only its own guard', () => {
    register(true);
    const removeSecond = registerLeaveGuard({ isBlocking: () => true, ask: jest.fn() });

    removeSecond();
    removeSecond();

    expect(shouldBlockLeave()).toBe(true);
  });
});
