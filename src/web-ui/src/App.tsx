import React, { useEffect, useMemo, useRef, useState } from 'react';
import { setRememberToken, setToken, token$ } from './lib/token';
import { setBaseUrl } from './lib/config';
import { ErrorBoundary } from './components/ErrorBoundary';
import { CommandsPage } from './pages/CommandsPage';
import { GamesPage } from './pages/GamesPage';
import { SequencesPage } from './pages/SequencesPage';
import { ImagesListPage } from './pages/images/ImagesListPage';
import { BackupRestorePage } from './pages/BackupRestorePage';
import { QueuesPage } from './pages/QueuesPage';
import { normalizeTab } from './lib/navigation';
import { useLayoutMode } from './hooks/useLayoutMode';
import { useConnectionState } from './hooks/useConnectionState';
import { clearUnauthorized, useUnauthorized } from './lib/unauthorized';
import { AppBar } from './components/AppBar';
import { SubTabs } from './components/ui/SubTabs';
import { SideNav } from './components/ui/SideNav';
import { PhoneHeader } from './components/phone/PhoneShell';
import { PhoneTabBar } from './components/phone/PhoneTabBar';
import { ConnectionBanner } from './components/phone/ConnectionBanner';
import { DesktopOnlyNotice } from './components/phone/DesktopOnlyNotice';
import { MorePage } from './components/phone/MorePage';
import { PhoneQueuesView } from './components/queues/PhoneQueuesView';
import {
  AUTHORING_TABS,
  AuthoringTab,
  MainTabId,
  NavigationAreaId,
  SETTINGS_FIRST,
  SETTINGS_GROUPS,
  desktopArea,
  hasMoreBack,
  isPhoneVisible,
  mainTabOf,
  navigationAreas
} from './types/navigation';
import { initFirstEntry, isFirstEntry, parseAddress, pushScreen, replaceScreen } from './lib/phoneHistory';
import { shouldBlockLeave } from './lib/phoneLeaveGuard';
import { CONFIGURATION_AREA_PATH, ConfigurationPage } from './pages/Configuration';
import { EXECUTION_AREA_PATH, EXECUTION_LOGS_AREA_PATH, ExecutionPage } from './pages/Execution';
import { ExecutionLogsPage } from './pages/ExecutionLogs';
import { NOTIFICATIONS_AREA_PATH, NotificationsPage } from './pages/NotificationsPage';
import { ALERTS_AREA_PATH, AlertsPage } from './pages/AlertsPage';
import { UPDATE_AREA_PATH, UpdatePage } from './pages/UpdatePage';
import { GAMEPACKS_AREA_PATH, GamepacksPage } from './pages/GamepacksPage';
import { GAME_INSTALL_AREA_PATH, GameInstallPage } from './pages/GameInstallPage';
import { ACCOUNT_BACKUPS_AREA_PATH, AccountBackupsPage } from './pages/AccountBackupsPage';
import { EMULATORS_AREA_PATH, EmulatorsPage } from './pages/EmulatorsPage';
import { MONITORING_AREA_PATH, MonitoringPage } from './pages/MonitoringPage';

const legacyPathToTab = (pathname: string): { tab: AuthoringTab; create?: boolean; id?: string } | undefined => {
  const segments = pathname.split('/').filter(Boolean);
  if (segments.length === 0) return undefined;
  const [head, second, third] = segments;
  const tabMap: Record<string, AuthoringTab> = {
    commands: 'Commands',
    games: 'Games',
    sequences: 'Sequences',
    images: 'Images'
  };
  const mappedTab = tabMap[head.toLowerCase()];
  if (!mappedTab) return undefined;
  if (second === 'new') return { tab: mappedTab, create: true };
  if (second && third === 'edit') return { tab: mappedTab, id: second };
  return { tab: mappedTab };
};

const getInitialArea = (phone: boolean): NavigationAreaId => {
  const params = new URLSearchParams(window.location.search);
  const requested = params.get('area');
  if (requested === 'configuration' || requested === 'execution' || requested === 'execution-logs' || requested === 'authoring' || requested === 'queues' || requested === 'alerts' || requested === 'notifications' || requested === 'update' || requested === 'gamepacks' || requested === 'game-install' || requested === 'account-backups' || requested === 'emulators' || requested === 'monitoring' || requested === 'more') return requested;
  const path = window.location.pathname.toLowerCase();
  if (path.startsWith('/more')) return 'more';
  if (path.startsWith(CONFIGURATION_AREA_PATH)) return 'configuration';
  if (path.startsWith(EXECUTION_LOGS_AREA_PATH)) return 'execution-logs';
  if (path.startsWith(ALERTS_AREA_PATH)) return 'alerts';
  if (path.startsWith(NOTIFICATIONS_AREA_PATH)) return 'notifications';
  if (path.startsWith(UPDATE_AREA_PATH)) return 'update';
  if (path.startsWith(GAMEPACKS_AREA_PATH)) return 'gamepacks';
  if (path.startsWith(GAME_INSTALL_AREA_PATH)) return 'game-install';
  if (path.startsWith(ACCOUNT_BACKUPS_AREA_PATH)) return 'account-backups';
  if (path.startsWith(EMULATORS_AREA_PATH)) return 'emulators';
  if (path.startsWith(MONITORING_AREA_PATH)) return 'monitoring';
  if (path.startsWith(EXECUTION_AREA_PATH)) return 'execution';
  if (path.startsWith('/queues')) return 'queues';
  // Phone mode opens Queues when the URL names no area (contract C-03).
  return phone ? 'queues' : 'authoring';
};

/** A phone request for a hidden area shows Queues (contract A-03). */
const phoneAreaOrQueues = (area: NavigationAreaId): NavigationAreaId => {
  const def = navigationAreas.find((a) => a.id === area);
  return def && isPhoneVisible(def) ? area : 'queues';
};

const getInitialQueueId = (): string | null => {
  const params = new URLSearchParams(window.location.search);
  const requested = params.get('area');
  const queue = params.get('queue');
  return (requested === null || requested === 'queues') && queue ? queue : null;
};

/** The entry of the address (feature 185). It counts only when the address names a queue of the Queues area. */
const getInitialEntryId = (): string | null => {
  const params = new URLSearchParams(window.location.search);
  return getInitialQueueId() ? params.get('entry') : null;
};

export const App: React.FC = () => {
  const [token, setTokenState] = useState<string>(token$.get() ?? '');
  const layoutMode = useLayoutMode();
  const phone = layoutMode === 'phone';
  const [reloadSignal, setReloadSignal] = useState(0);
  const connectionState = useConnectionState(() => setReloadSignal((s) => s + 1), true);
  const unauthorized = useUnauthorized();
  const initialLocation = useMemo(() => {
    const searchParams = new URLSearchParams(window.location.search);
    const requestedTab = normalizeTab(searchParams.get('tab'));
    const creationTarget = searchParams.get('create')?.toLowerCase();
    const initialId = searchParams.get('id') ?? undefined;
    const legacy = legacyPathToTab(window.location.pathname);
    const initialTab = requestedTab ?? legacy?.tab ?? 'Commands';
    const initialCreate = creationTarget ?? (legacy?.create ? legacy.tab.toLowerCase() : undefined);
    const derivedId = initialId ?? legacy?.id;
    return {
      tab: initialTab,
      creationTarget: initialCreate,
      initialId: derivedId,
      legacy
    };
  }, []);

  const [activeArea, setActiveArea] = useState<NavigationAreaId>(() => {
    const area = getInitialArea(phone);
    return phone ? phoneAreaOrQueues(area) : desktopArea(area);
  });
  // The open queue of the phone Queues area. It lives here so the address and the history own it (plan D-7).
  const [selectedQueueId, setSelectedQueueId] = useState<string | null>(() => (
    getInitialArea(phone) === 'queues' ? getInitialQueueId() : null
  ));
  // The open entry page of the open queue (feature 185). Phone only. The desktop UI has no entry address.
  const [selectedEntryId, setSelectedEntryId] = useState<string | null>(() => (
    phone && getInitialArea(phone) === 'queues' ? getInitialEntryId() : null
  ));
  // Raised when the phone back step or a tab bar move met the leave guard of the entry page (feature 185).
  const [leaveRequest, setLeaveRequest] = useState(0);
  // The title that the phone queue view reports: the queue name, or the entry name on the entry page (feature 210).
  const [queuesPhoneTitle, setQueuesPhoneTitle] = useState<string | null>(null);
  const ignoreNextPopState = useRef(false);
  const [tab, setTab] = useState<AuthoringTab>(initialLocation.tab);
  // Bumped when the user re-clicks the already-active tab/area, signalling the
  // mounted page to return to its list view (honoring unsaved changes).
  const [authoringResetSignal, setAuthoringResetSignal] = useState(0);
  const [queuesResetSignal, setQueuesResetSignal] = useState(0);

  const handleTabChange = (next: AuthoringTab) => {
    if (next === tab) { setAuthoringResetSignal((s) => s + 1); return; }
    setTab(next);
  };

  const handleAreaChange = (next: NavigationAreaId) => {
    // The entry page has unsaved edits: it asks the operator first.
    if (phone && shouldBlockLeave()) {
      setLeaveRequest((count) => count + 1);
      return;
    }
    if (phone) pushScreen({ area: next, queueId: null });
    if (next === activeArea) {
      if (next === 'authoring') setAuthoringResetSignal((s) => s + 1);
      else if (next === 'queues') setQueuesResetSignal((s) => s + 1);
      setSelectedQueueId(null);
      setSelectedEntryId(null);
      return;
    }
    setActiveArea(next);
    setSelectedQueueId(null);
    setSelectedEntryId(null);
  };

  // A click on the Settings tab always opens its first page. Another tab opens the area of the same name.
  const handleMainTab = (next: MainTabId) => {
    handleAreaChange(next === 'settings' ? SETTINGS_FIRST : next);
  };

  const handleOpenQueue = (id: string | null) => {
    if (id !== null) pushScreen({ area: 'queues', queueId: id });
    setSelectedQueueId(id);
    setSelectedEntryId(null);
  };

  // Feature 185: the entry page is one step in the history. A null entry shows the queue detail again.
  const handleOpenEntry = (queueId: string, entryId: string | null) => {
    if (entryId !== null) pushScreen({ area: 'queues', queueId, entryId });
    setSelectedQueueId(queueId);
    setSelectedEntryId(entryId);
  };
  /**
   * The back arrow of the phone app bar on the queue detail and the entry page (feature 210). It asks the leave guard
   * first. Then it goes back in the history, or to the parent screen when this is the first entry.
   */
  const handlePhoneQueuesBack = () => {
    if (shouldBlockLeave()) {
      setLeaveRequest((count) => count + 1);
      return;
    }
    if (!isFirstEntry()) {
      window.history.back();
      return;
    }
    if (selectedQueueId && selectedEntryId) {
      replaceScreen({ area: 'queues', queueId: selectedQueueId, entryId: null });
      handleOpenEntry(selectedQueueId, null);
      return;
    }
    replaceScreen({ area: 'queues', queueId: null });
    handleOpenQueue(null);
  };
  const phoneQueueOpen = phone && activeArea === 'queues' && Boolean(selectedQueueId);
  const creationTarget = initialLocation.creationTarget;
  const requestedTab = initialLocation.tab;
  const initialId = initialLocation.initialId;
  const isLegacyTriggersPath = useMemo(() => window.location.pathname.toLowerCase().startsWith('/triggers'), []);

  useEffect(() => {
    const unsub = token$.subscribe((t) => {
      setTokenState(t ?? '');
      if (t) clearUnauthorized();
    });
    return () => unsub();
  }, []);

  // Phone mode: mark the first entry and restore the screen on back and forward (contract H-01 to H-06).
  useEffect(() => {
    if (!phone) return;
    initFirstEntry();
    const onPopState = () => {
      // The step forward that undoes a blocked back step also raises popstate. Ignore it (no loop).
      if (ignoreNextPopState.current) {
        ignoreNextPopState.current = false;
        return;
      }
      // A browser cannot cancel a back step. Go forward one step again and let the page ask the operator.
      if (shouldBlockLeave()) {
        ignoreNextPopState.current = true;
        window.history.go(1);
        setLeaveRequest((count) => count + 1);
        return;
      }
      const position = parseAddress(window.location, 'queues');
      const area = phoneAreaOrQueues(position.area);
      setActiveArea(area);
      setSelectedQueueId(area === position.area ? position.queueId : null);
      setSelectedEntryId(area === position.area ? position.entryId ?? null : null);
    };
    window.addEventListener('popstate', onPopState);
    return () => window.removeEventListener('popstate', onPopState);
  }, [phone]);

  // The desktop has no More page. A change from the phone layout while More is open shows the first Settings page.
  useEffect(() => {
    if (!phone && activeArea === 'more') setActiveArea(desktopArea(activeArea));
  }, [phone, activeArea]);

  // A hidden area never shows on a phone. The redirect replaces the entry (contract H-05).
  useEffect(() => {
    if (!phone) return;
    const target = phoneAreaOrQueues(activeArea);
    if (target !== activeArea) {
      setActiveArea(target);
      setSelectedQueueId(null);
      setSelectedEntryId(null);
      replaceScreen({ area: target, queueId: null });
    }
  }, [phone, activeArea]);

  useEffect(() => {
    const params = new URLSearchParams(window.location.search);
    params.set('tab', tab);
    params.set('area', activeArea);
    if (activeArea === 'queues' && selectedQueueId) params.set('queue', selectedQueueId);
    else params.delete('queue');
    // The entry is part of the address only on the phone entry page.
    if (phone && activeArea === 'queues' && selectedQueueId && selectedEntryId) params.set('entry', selectedEntryId);
    else params.delete('entry');
    if (params.has('create')) params.delete('create');
    if (params.has('id')) params.delete('id');
    const next = `${window.location.pathname}?${params.toString()}`;
    // Keep the current state, so the entry index stays after a sync (contract H-06). The desktop state is null.
    window.history.replaceState(window.history.state, '', next);
  }, [tab, activeArea, selectedQueueId, selectedEntryId, phone]);

  const renderAuthoring = () => (
    <section id="authoring-panel" className="authoring">
      <ErrorBoundary>
        {tab === 'Commands' && <CommandsPage initialCreate={creationTarget === 'commands'} initialEditId={requestedTab === 'Commands' ? initialId : undefined} navResetSignal={authoringResetSignal} />}
        {tab === 'Games' && <GamesPage initialCreate={creationTarget === 'games'} initialEditId={requestedTab === 'Games' ? initialId : undefined} navResetSignal={authoringResetSignal} />}
        {tab === 'Sequences' && <SequencesPage initialCreate={creationTarget === 'sequences'} initialEditId={requestedTab === 'Sequences' ? initialId : undefined} navResetSignal={authoringResetSignal} />}
        {tab === 'Images' && <ImagesListPage navResetSignal={authoringResetSignal} />}
        {tab === 'Backup & Restore' && <BackupRestorePage />}
      </ErrorBoundary>
    </section>
  );

  const renderQueues = () => (
    <section id="queues-panel" className="queues">
      <ErrorBoundary>
        {phone
          ? <PhoneQueuesView connectionState={connectionState} reloadSignal={reloadSignal} queueId={selectedQueueId} onOpenQueue={handleOpenQueue} entryId={selectedEntryId} onOpenEntry={handleOpenEntry} leaveRequest={leaveRequest} onTitleChange={setQueuesPhoneTitle} />
          : <QueuesPage navResetSignal={queuesResetSignal} />}
      </ErrorBoundary>
    </section>
  );

  const renderConfiguration = () => (
    <section id="configuration-panel" className="configuration">
      <ConfigurationPage
        token={token}
        onTokenChange={(t) => setToken(t)}
        onRememberChange={(remember) => setRememberToken(remember)}
        onBaseUrlChange={(u) => setBaseUrl(u)}
      />
    </section>
  );

  const renderExecution = () => (
    <section id="execution-panel" className="execution">
      <ErrorBoundary>
        <ExecutionPage />
      </ErrorBoundary>
    </section>
  );

  const renderExecutionLogs = () => (
    <section id="execution-logs-panel" className="execution-logs">
      <ErrorBoundary>
        <ExecutionLogsPage />
      </ErrorBoundary>
    </section>
  );

  const renderNotifications = () => (
    <section id="notifications-panel" className="notifications">
      <ErrorBoundary>
        <NotificationsPage />
      </ErrorBoundary>
    </section>
  );

  const renderAlerts = () => (
    <section id="alerts-panel" className="alerts">
      <ErrorBoundary>
        <AlertsPage />
      </ErrorBoundary>
    </section>
  );

  const renderUpdate = () => (
    <section id="update-panel" className="update">
      <ErrorBoundary>
        <UpdatePage />
      </ErrorBoundary>
    </section>
  );

  const renderGamepacks = () => (
    <section id="gamepacks-panel" className="gamepacks">
      <ErrorBoundary>
        <GamepacksPage />
      </ErrorBoundary>
    </section>
  );

  const renderGameInstall = () => (
    <section id="game-install-panel" className="game-install">
      <ErrorBoundary>
        <GameInstallPage />
      </ErrorBoundary>
    </section>
  );

  const renderAccountBackups = () => (
    <section id="account-backups-panel" className="account-backups">
      <ErrorBoundary>
        <AccountBackupsPage />
      </ErrorBoundary>
    </section>
  );

  const renderEmulators = () => (
    <section id="emulators-panel" className="emulators-area">
      <ErrorBoundary>
        <EmulatorsPage />
      </ErrorBoundary>
    </section>
  );

  const renderMonitoring = () => (
    <section id="monitoring-panel" className="monitoring">
      <ErrorBoundary>
        <MonitoringPage layout={phone ? 'phone' : 'desktop'} connectionState={connectionState} reloadSignal={reloadSignal} />
      </ErrorBoundary>
    </section>
  );

  const renderNotFound = () => (
    <section id="not-found-panel" className="not-found">
      <h1>Not Found</h1>
      <p>The requested page is not available. Use the navigation to continue.</p>
    </section>
  );

  const activeAreaDef = navigationAreas.find((a) => a.id === activeArea);

  const renderActiveArea = () => {
    if (isLegacyTriggersPath) return renderNotFound();
    // A desktop-only area never renders its content on a phone (contract C-04).
    if (phone && activeAreaDef?.phone === 'desktop-only') {
      return <DesktopOnlyNotice areaLabel={activeAreaDef.label} onBack={() => handleAreaChange('more')} />;
    }
    if (activeArea === 'more') return <MorePage onOpen={handleAreaChange} />;
    if (activeArea === 'authoring') return renderAuthoring();
    if (activeArea === 'queues') return renderQueues();
    if (activeArea === 'monitoring') return renderMonitoring();
    if (activeArea === 'configuration') return renderConfiguration();
    if (activeArea === 'alerts') return renderAlerts();
    if (activeArea === 'notifications') return renderNotifications();
    if (activeArea === 'update') return renderUpdate();
    if (activeArea === 'gamepacks') return renderGamepacks();
    if (activeArea === 'game-install') return renderGameInstall();
    if (activeArea === 'account-backups') return renderAccountBackups();
    if (activeArea === 'emulators') return renderEmulators();
    if (activeArea === 'execution-logs') return renderExecutionLogs();
    return renderExecution();
  };

  const activeMainTab = mainTabOf(activeArea);
  const settingsGroups = SETTINGS_GROUPS.map((group) => ({
    id: group.id,
    title: group.title,
    items: group.areas.map((id) => ({ id, label: navigationAreas.find((a) => a.id === id)?.label ?? id }))
  }));
  const authoringTabs = AUTHORING_TABS.map((id) => ({ id, label: id }));

  return (
    <div className={phone ? 'app app--phone' : activeMainTab === 'settings' ? 'app app--settings' : 'app'}>
      {/* The <main> element keeps its position in both modes, so area content does not remount on a mode change. */}
      {phone ? (
        <PhoneHeader
          title={phoneQueueOpen && queuesPhoneTitle ? queuesPhoneTitle : activeAreaDef?.label ?? ''}
          onBack={phoneQueueOpen ? handlePhoneQueuesBack : hasMoreBack(activeArea) ? () => handleAreaChange('more') : undefined}
        />
      ) : (
        <>
          <AppBar activeTab={activeMainTab} onSelect={handleMainTab} connectionState={connectionState} />
          {activeMainTab === 'authoring' && (
            <SubTabs ariaLabel="Authoring Navigation" tabs={authoringTabs} active={tab} onSelect={handleTabChange} />
          )}
          {activeMainTab === 'settings' && (
            <SideNav ariaLabel="Settings Navigation" groups={settingsGroups} active={activeArea} onSelect={handleAreaChange} />
          )}
        </>
      )}
      <main className="content">
        {phone && (
          <ConnectionBanner
            state={connectionState}
            unauthorized={unauthorized}
            onOpenConfiguration={() => handleAreaChange('configuration')}
          />
        )}
        {renderActiveArea()}
      </main>
      {phone && <PhoneTabBar areas={navigationAreas} activeArea={activeArea} onChange={handleAreaChange} />}
    </div>
  );
};
