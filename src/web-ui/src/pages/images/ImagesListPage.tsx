import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { ImageDetailPage } from './ImageDetailPage';
import { NewImagePage } from './NewImagePage';
import { listImages, deleteImage } from '../../services/images';
import { ImageThumbnail } from '../../components/images/ImageThumbnail';
import { Button, ConfirmDialog, ListView, PageHeader, type ListColumn, type ListState } from '../../components/ui';
import { useResetSignal } from '../../hooks/useResetSignal';

type ImagesListPageProps = {
  navResetSignal?: number;
};

type View = { kind: 'list' } | { kind: 'new' } | { kind: 'detail'; id: string };

type ImageRow = { id: string };

const imageColumns: ListColumn<ImageRow>[] = [
  {
    id: 'thumbnail',
    header: '',
    width: 64,
    render: (r) => <ImageThumbnail imageId={r.id} className="ui-thumb" alt="" />,
  },
  {
    id: 'id',
    header: 'Image ID',
    width: 'flex',
    render: (r) => <span className="ui-mono">{r.id}</span>,
    text: (r) => r.id,
  },
];

export const ImagesListPage: React.FC<ImagesListPageProps> = ({ navResetSignal }) => {
  const [ids, setIds] = useState<string[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | undefined>(undefined);
  const [message, setMessage] = useState<string | undefined>(undefined);
  const [view, setView] = useState<View>({ kind: 'list' });
  const [filter, setFilter] = useState('');
  const [deleteTarget, setDeleteTarget] = useState<string | null>(null);
  const [deleting, setDeleting] = useState(false);

  const load = useCallback(async () => {
    setLoading(true);
    setError(undefined);
    try {
      const data = await listImages();
      setIds(data);
    } catch (e: any) {
      setError(e?.message ?? 'Failed to load images');
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  const rows = useMemo<ImageRow[]>(() => {
    const query = filter.trim().toLowerCase();
    return [...ids]
      .filter((id) => !query || id.toLowerCase().includes(query))
      .sort((a, b) => a.localeCompare(b, undefined, { sensitivity: 'base' }))
      .map((id) => ({ id }));
  }, [ids, filter]);

  useResetSignal(navResetSignal, () => setView({ kind: 'list' }));

  const toList = () => setView({ kind: 'list' });
  const openDetail = (id: string) => { setMessage(undefined); setView({ kind: 'detail', id }); };

  const confirmDelete = async () => {
    if (!deleteTarget) return;
    setDeleting(true);
    try {
      await deleteImage(deleteTarget);
      setDeleteTarget(null);
      setError(undefined);
      setMessage('Image deleted.');
      await load();
    } catch (e: any) {
      setDeleteTarget(null);
      setMessage(undefined);
      setError(e?.message ?? 'Failed to delete image');
    } finally {
      setDeleting(false);
    }
  };

  if (view.kind === 'new') {
    return (
      <section>
        <NewImagePage
          onCancel={toList}
          onUploaded={(id) => {
            setMessage('Image uploaded.');
            setView({ kind: 'detail', id });
            void load();
          }}
        />
      </section>
    );
  }

  if (view.kind === 'detail') {
    return (
      <section>
        <ImageDetailPage
          imageId={view.id}
          initialMessage={message}
          onBack={toList}
          onUploaded={async () => { await load(); }}
          onDeleted={async () => {
            setMessage('Image deleted.');
            setView({ kind: 'list' });
            await load();
          }}
        />
      </section>
    );
  }

  const listState: ListState = loading && ids.length === 0
    ? { kind: 'loading' }
    : error && ids.length === 0
      ? { kind: 'error', text: error, onRetry: () => void load() }
      : rows.length === 0
        ? { kind: 'empty', text: 'No images.' }
        : 'ready';

  return (
    <section>
      <PageHeader
        title="Images"
        actions={(
          <>
            <Button variant="secondary" icon="reload" onClick={() => void load()} disabled={loading}>Refresh</Button>
            <Button variant="primary" icon="upload" onClick={() => { setMessage(undefined); setView({ kind: 'new' }); }}>Upload image</Button>
          </>
        )}
      />
      <div className="ui-message-area">
        {message && <div className="form-hint" role="status">{message}</div>}
        {error && ids.length > 0 && <div className="form-error" role="alert">{error}</div>}
      </div>
      <div className="ui-filter-bar">
        <input
          aria-label="Filter by ID"
          value={filter}
          onChange={(e) => setFilter(e.target.value)}
          placeholder="Filter by ID"
        />
      </div>
      <ListView<ImageRow>
        mode="desktop"
        ariaLabel="Images table"
        tableClassName="images-list"
        columns={imageColumns}
        rows={rows}
        getRowKey={(r) => r.id}
        rowTestId={(r) => `image-row-${r.id}`}
        onRowClick={(r) => openDetail(r.id)}
        openLabel={(r) => `Open image ${r.id}`}
        menuLabel={(r) => `More actions for ${r.id}`}
        rowActions={(r) => ({
          visible: [{ id: 'open', label: 'Open', ariaLabel: `Open ${r.id}`, icon: 'open', onSelect: () => openDetail(r.id) }],
          menu: [{ id: 'delete', label: 'Delete', ariaLabel: `Delete ${r.id}`, icon: 'delete', tone: 'danger', onSelect: () => setDeleteTarget(r.id) }],
        })}
        state={listState}
      />
      <ConfirmDialog
        open={deleteTarget !== null}
        title={`Delete image ${deleteTarget ?? ''}?`}
        message="You cannot undo this."
        confirmText="Delete"
        danger
        busy={deleting}
        onConfirm={() => void confirmDelete()}
        onCancel={() => setDeleteTarget(null)}
      />
    </section>
  );
};
