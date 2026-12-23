import React from 'react';
import './DeviceMonitorLink.css';

export type DeviceMonitorLinkProps = {
  /** The text of the Device value. */
  value: string;
  sessionId: string;
  queueId: string;
  /** Opens the monitor of the session in the page. */
  onOpen: (sessionId: string) => void;
  /** What shows in the link. The default is the value. */
  children?: React.ReactNode;
};

/**
 * The Device value of a running queue as a link to the monitor of its emulator (feature 239). A normal click stays in
 * the page. A click with a modifier key opens the address in a new browser tab.
 */
export const DeviceMonitorLink: React.FC<DeviceMonitorLinkProps> = ({ value, sessionId, queueId, onOpen, children }) => (
  <a
    className="device-monitor-link"
    href={`?${new URLSearchParams({ area: 'monitoring', session: sessionId, fromQueue: queueId }).toString()}`}
    aria-label={`${value}, open the monitor of this emulator`}
    onClick={(event) => {
      if (event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
      event.preventDefault();
      onOpen(sessionId);
    }}
  >
    {children ?? value}
  </a>
);
