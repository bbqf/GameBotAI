import React from 'react';
import { StatusChip } from '../ui';

/**
 * The mark that says the device of a running queue is not live (feature 199). It is the shared status chip in the
 * failed color (rule S1), so it looks the same as the other chips on all pages.
 */
export const NotLiveBadge: React.FC = () => (
  <span className="not-live-badge">
    <StatusChip state="failed" text="Not live" testId="not-live-chip" />
  </span>
);
