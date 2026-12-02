import type { ChipState } from '../components/ui';
import type { AlertEventStatus } from '../services/alertEventsApi';

/** The chip state of a status key. The colors are the circles of the Telegram messages (feature 215, research R-008). */
export const chipStateOf = (status: AlertEventStatus): ChipState => {
  switch (status) {
    case 'success':
    case 'recovered':
    case 'liveAgain':
      return 'done';
    case 'failure':
    case 'notLive':
    case 'recoveryFailed':
      return 'failed';
    case 'cancelled':
      return 'paused';
    case 'goalReached':
      return 'goal';
    default:
      return 'unknown';
  }
};
