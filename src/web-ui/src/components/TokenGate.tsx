import React, { useEffect, useState } from 'react';
import { baseUrl$, getBaseUrl, setBaseUrl } from '../lib/config';
import { setToken } from '../lib/token';
import { Toggle } from './ui/Toggle';

/** The "Connection" fields: the service address, the access token, and the switch that keeps the token on this device. */
export const TokenGate: React.FC<{
  token: string;
  onTokenChange: (t: string) => void;
  onRememberChange: (remember: boolean) => void;
  onBaseUrlChange: (url: string) => void;
}> = ({ token, onTokenChange, onRememberChange, onBaseUrlChange }) => {
  const [remember, setRemember] = useState<boolean>(false);
  const [baseUrl, setLocalBaseUrl] = useState<string>(getBaseUrl());

  useEffect(() => {
    const unsub = baseUrl$.subscribe((u) => setLocalBaseUrl(u));
    return () => unsub();
  }, []);

  useEffect(() => {
    try {
      const r = localStorage.getItem('gamebot.rememberToken') === 'true';
      setRemember(r);
    } catch { /* no-op */ }
  }, []);

  const changeRemember = (checked: boolean) => {
    setRemember(checked);
    onRememberChange(checked);
    // If enabling remember and we already have a token, persist it now
    if (checked && token) {
      setToken(token);
    }
  };

  return (
    <section className="token-gate config-connection">
      <div className="ui-field">
        <label className="ui-field__label" htmlFor="baseUrl">Service address</label>
        <input
          id="baseUrl"
          className="ui-field__input"
          type="text"
          placeholder="http://localhost:5081"
          value={baseUrl}
          onChange={(e) => {
            setLocalBaseUrl(e.target.value);
            setBaseUrl(e.target.value);
            onBaseUrlChange(e.target.value);
          }}
        />
      </div>
      <div className="ui-field">
        <label className="ui-field__label" htmlFor="token">Access token</label>
        <input
          id="token"
          className="ui-field__input"
          type="password"
          placeholder="Paste the token"
          aria-describedby="access-token-help"
          value={token}
          onChange={(e) => onTokenChange(e.target.value)}
        />
        {/* The long hint is a help text, not the placeholder, so it is not cut on a phone. */}
        <div id="access-token-help" className="ui-field__help">Not necessary when the service accepts calls without a token.</div>
      </div>
      <div className="ui-field config-connection__remember">
        <Toggle checked={remember} onChange={changeRemember} label="Remember the token" describedBy="remember-token-help" />
        <div id="remember-token-help" className="ui-field__help">On this device only.</div>
      </div>
    </section>
  );
};
