import React, { useEffect, useRef, useState } from 'react';
import { getInstallScreenUrl, type InstallJob } from '../../services/gameInstallApi';
import { remainingText } from './countdown';

export const SIGN_IN_SCREEN_INTERVAL_MS = 1000;

export type SignInStepProps = { job: InstallJob };

/**
 * Feature 230 (US1): the step that waits for the Google sign-in. It shows the live emulator screen, a new picture each
 * second, and the time that is left. GameBot does not sign in: the user signs in in the emulator window.
 */
export const SignInStep: React.FC<SignInStepProps> = ({ job }) => {
  const [screenUrl, setScreenUrl] = useState<string | null>(null);
  const [now, setNow] = useState(() => Date.now());
  const urlRef = useRef<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    const tick = async () => {
      setNow(Date.now());
      try {
        const next = await getInstallScreenUrl(job.id);
        if (cancelled) {
          if (next) URL.revokeObjectURL(next);
          return;
        }
        if (urlRef.current) URL.revokeObjectURL(urlRef.current);
        urlRef.current = next;
        setScreenUrl(next);
      } catch {
        // Keep the last picture. The next tick tries again.
      }
    };
    void tick();
    const timer = setInterval(() => { void tick(); }, SIGN_IN_SCREEN_INTERVAL_MS);
    return () => {
      cancelled = true;
      clearInterval(timer);
      if (urlRef.current) URL.revokeObjectURL(urlRef.current);
      urlRef.current = null;
    };
  }, [job.id]);

  const left = remainingText(job.signInDeadlineUtc, now);

  return (
    <section className="ui-card-block game-install-signin" aria-label="Sign in to Google">
      <h2 className="game-install__title">Sign in to Google</h2>
      <p>Sign in with your Google account in the emulator window.</p>
      <p className="ui-muted">GameBot continues by itself when the account is there. GameBot does not see or keep your password.</p>
      {left && <p role="timer" aria-live="off">Time left: {left}</p>}
      <div className="game-install-signin__screen">
        {screenUrl
          ? <img src={screenUrl} alt={`Screen of ${job.instanceName ?? job.deviceSerial}`} />
          : <p className="ui-muted">Loading the emulator screen…</p>}
      </div>
    </section>
  );
};
