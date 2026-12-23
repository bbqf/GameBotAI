import type { IconName } from '../components/ui/icons';

export type NavigationAreaId = 'authoring' | 'queues' | 'monitoring' | 'configuration' | 'execution' | 'execution-logs' | 'alerts' | 'notifications' | 'update' | 'gamepacks' | 'game-install' | 'account-backups' | 'emulators' | 'more';

/**
 * How much of an area works on a phone.
 * - `full`: same functions as on the desktop, in a phone layout.
 * - `reduced`: a subset of the functions.
 * - `desktop-only`: the area shows a notice and a way back.
 * - `hidden`: the area is not part of the phone UI. No list shows it.
 */
export type PhoneSupportLevel = 'full' | 'reduced' | 'desktop-only' | 'hidden';

export type NavigationArea = {
  id: NavigationAreaId;
  label: string;
  path: string;
  order: number;
  phone: PhoneSupportLevel;
  icon: IconName;
  /** `main`: a top tab. `settings`: a page under the Settings tab (desktop) or the More page (phone). */
  group: 'main' | 'settings';
};

export type NavigationState = {
  activeAreaId: NavigationAreaId;
  isCollapsed: boolean;
  focusTarget: string | null;
};

export const navigationAreas: NavigationArea[] = [
  { id: 'queues', label: 'Queues', path: '/queues', order: 0, phone: 'reduced', icon: 'queue', group: 'main' },
  { id: 'monitoring', label: 'Monitor', path: '/monitoring', order: 1, phone: 'full', icon: 'monitor', group: 'main' },
  { id: 'alerts', label: 'Alerts', path: '/alerts', order: 2, phone: 'reduced', icon: 'alerts', group: 'main' },
  { id: 'authoring', label: 'Authoring', path: '/', order: 3, phone: 'desktop-only', icon: 'authoring', group: 'main' },
  { id: 'execution-logs', label: 'Execution logs', path: '/execution-logs', order: 0, phone: 'reduced', icon: 'logs', group: 'settings' },
  // Feature 215: the page of the alert targets. It keeps its ID and its address, so old links still work.
  { id: 'notifications', label: 'Alert settings', path: '/notifications', order: 1, phone: 'full', icon: 'alerts', group: 'settings' },
  { id: 'execution', label: 'Execution', path: '/execution', order: 2, phone: 'hidden', icon: 'execution', group: 'settings' },
  { id: 'configuration', label: 'Configuration', path: '/configuration', order: 3, phone: 'full', icon: 'settings', group: 'settings' },
  { id: 'gamepacks', label: 'Gamepacks', path: '/gamepacks', order: 4, phone: 'full', icon: 'gamepacks', group: 'settings' },
  // Feature 230: install the game in an emulator.
  { id: 'game-install', label: 'Game install', path: '/game-install', order: 5, phone: 'full', icon: 'download', group: 'settings' },
  // Feature 231: back up and restore the game accounts.
  { id: 'account-backups', label: 'Account backups', path: '/account-backups', order: 6, phone: 'full', icon: 'save', group: 'settings' },
  { id: 'update', label: 'Update', path: '/update', order: 7, phone: 'full', icon: 'update', group: 'settings' },
  // Feature 234: the list of the emulator instances, their settings, and the create and delete actions.
  { id: 'emulators', label: 'Emulators', path: '/emulators', order: 8, phone: 'full', icon: 'emulator', group: 'settings' },
  // The More page exists on the phone only. The desktop shows the top tabs and the sub-tabs instead.
  { id: 'more', label: 'More', path: '/more', order: 9, phone: 'full', icon: 'more', group: 'settings' }
];

/** True when the phone UI lists the area. */
export const isPhoneVisible = (area: Pick<NavigationArea, 'phone'>): boolean => area.phone !== 'hidden';


/** The 5 top tabs of the desktop app bar. */
export type MainTabId = 'queues' | 'monitoring' | 'alerts' | 'authoring' | 'settings';

/** The 4 tabs of the phone bottom bar. */
export type PhoneTabId = 'queues' | 'monitoring' | 'alerts' | 'more';

export type AuthoringTab = 'Commands' | 'Games' | 'Sequences' | 'Images' | 'Backup & Restore';

export const AUTHORING_TABS: AuthoringTab[] = ['Sequences', 'Commands', 'Games', 'Images', 'Backup & Restore'];

/** A click on the Authoring tab opens this sub-tab (feature 239). */
export const AUTHORING_FIRST: AuthoringTab = 'Sequences';

export const MAIN_TABS: { id: MainTabId; label: string; icon: IconName }[] = [
  { id: 'queues', label: 'Queues', icon: 'queue' },
  { id: 'monitoring', label: 'Monitor', icon: 'monitor' },
  { id: 'alerts', label: 'Alerts', icon: 'alerts' },
  { id: 'authoring', label: 'Authoring', icon: 'authoring' },
  { id: 'settings', label: 'Settings', icon: 'settings' }
];

export const PHONE_TABS: { id: PhoneTabId; label: string; icon: IconName }[] = [
  { id: 'queues', label: 'Queues', icon: 'queue' },
  { id: 'monitoring', label: 'Monitor', icon: 'monitor' },
  { id: 'alerts', label: 'Alerts', icon: 'alerts' },
  { id: 'more', label: 'More', icon: 'more' }
];

/** Feature 234: a group of pages under the Settings tab (desktop side navigation). */
export type SettingsGroup = { id: string; title: string; areas: NavigationAreaId[] };

/** The groups of the Settings pages, in order. */
export const SETTINGS_GROUPS: SettingsGroup[] = [
  { id: 'emulators-and-games', title: 'Emulators and games', areas: ['emulators', 'game-install', 'account-backups', 'gamepacks'] },
  { id: 'system', title: 'System', areas: ['execution-logs', 'notifications', 'execution', 'configuration', 'update'] }
];

/** The pages under the Settings tab, in order. */
export const SETTINGS_SUB_TABS: NavigationAreaId[] = SETTINGS_GROUPS.flatMap((g) => g.areas);

/** A click on the Settings tab opens this page. */
export const SETTINGS_FIRST: NavigationAreaId = 'emulators';

/** The groups of the More page (phone). The page Execution is not part of the phone UI. */
export const MORE_GROUPS: SettingsGroup[] = SETTINGS_GROUPS.map((g) => ({ ...g, areas: g.areas.filter((id) => id !== 'execution') }));

/** The rows of the More page that open a page. */
export const MORE_ROWS: NavigationAreaId[] = MORE_GROUPS.flatMap((g) => g.areas);

/** The dimmed rows of the More page (the areas that need a computer). */
export const MORE_DESKTOP_ONLY_ROWS: NavigationAreaId[] = ['authoring'];

/** The desktop top tab of an area. The Settings pages and the More page belong to Settings. */
export const mainTabOf = (area: NavigationAreaId): MainTabId => {
  const def = navigationAreas.find((a) => a.id === area);
  if (def?.group === 'settings') return 'settings';
  return area as MainTabId;
};

/** The phone bottom tab of an area. Each area that is not a bottom tab belongs to More. */
export const phoneTabOf = (area: NavigationAreaId): PhoneTabId => (
  area === 'queues' || area === 'monitoring' || area === 'alerts' ? area : 'more'
);

/** True when the phone page of the area shows a back arrow to the More page. */
export const hasMoreBack = (area: NavigationAreaId): boolean => (
  area === 'emulators' || area === 'configuration' || area === 'notifications' || area === 'gamepacks' || area === 'game-install' || area === 'account-backups' || area === 'update' || area === 'execution-logs' || area === 'authoring'
);

/** The area that the desktop shows for a requested area. The desktop has no More page. */
export const desktopArea = (area: NavigationAreaId): NavigationAreaId => (area === 'more' ? SETTINGS_FIRST : area);
