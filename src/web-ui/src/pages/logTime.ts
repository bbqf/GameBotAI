/** The time texts of the execution logs. The Standard tab and the Verbose tab use the same functions. */

export type TimestampMode = 'exact' | 'relative';

export const formatRelativeTime = (timestampUtc: string): string => {
  const timestamp = new Date(timestampUtc);
  const deltaMs = Date.now() - timestamp.getTime();
  const minute = 60 * 1000;
  const hour = 60 * minute;
  const day = 24 * hour;

  if (Math.abs(deltaMs) < minute) return 'just now';
  if (Math.abs(deltaMs) < hour) return `${Math.round(deltaMs / minute)}m ago`;
  if (Math.abs(deltaMs) < day) return `${Math.round(deltaMs / hour)}h ago`;
  return `${Math.round(deltaMs / day)}d ago`;
};

export const formatExactTime = (timestampUtc: string): string => new Date(timestampUtc).toLocaleString();
