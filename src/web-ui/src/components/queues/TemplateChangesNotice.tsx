import React, { useCallback, useEffect, useRef, useState } from 'react';
import { usePolling } from '../../hooks/usePolling';
import { AutoApplyStatusDto, getTemplateDiff } from '../../services/queues';
import { Button } from '../ui';
import { ReviewTemplateChangesDialog } from './ReviewTemplateChangesDialog';
import './TemplateChangesNotice.css';

/** How often the notice reads the differences between the running queue and its template. */
const POLL_INTERVAL_MS = 5000;

export type TemplateChangesNoticeProps = {
  queueId: string;
  /** False when the queue has no linked template. The notice then shows nothing and reads nothing. */
  hasTemplate: boolean;
  /** True while the queue is "paused (between sequences)". The review applies changes only then. */
  paused: boolean;
  /** Change this value to read the differences again, for example after a template save. */
  refreshKey?: number;
  /** False stops the reads, for example while the connection is lost. Default true. */
  enabled?: boolean;
  /** Called after changes are applied, so that the parent can read its own data again. */
  onChanged?: () => void;
};

type DiffState = { count: number; needsUpgrade: boolean; autoApply?: AutoApplyStatusDto };

/** How long the text "changes applied" stays after an automatic apply (feature 217, FR-014). */
export const APPLIED_TEXT_MS = 10_000;

const changesText = (n: number): string => (n === 1 ? '1 change' : `${n} changes`);

/**
 * The notice of template changes for a running queue (features 173 and 217). The Edit page and the phone detail both show
 * it. The server applies saved changes by itself after the current sequence, so the notice says that the changes wait, that
 * they were applied (for 10 seconds), or that the apply could not run. Only an upgrade or a failed apply needs the review.
 * It shows nothing when no change waits.
 */
export const TemplateChangesNotice: React.FC<TemplateChangesNoticeProps> = ({
  queueId,
  hasTemplate,
  paused,
  refreshKey = 0,
  enabled = true,
  onChanged,
}) => {
  const [state, setState] = useState<DiffState | null>(null);
  const [reviewOpen, setReviewOpen] = useState(false);
  const active = hasTemplate && enabled;

  const read = useCallback(async () => {
    try {
      const diff = await getTemplateDiff(queueId);
      if (!diff) return;
      setState({ count: diff.differences?.length ?? 0, needsUpgrade: diff.needsUpgrade === true, autoApply: diff.autoApply });
    } catch {
      // A failed read keeps the last state. The next read tries again.
    }
  }, [queueId]);

  usePolling(() => { void read(); }, { intervalMs: POLL_INTERVAL_MS, enabled: active });

  // A new refresh key reads at once. The first value is read by the polling above.
  const firstKey = useRef(refreshKey);
  useEffect(() => {
    if (refreshKey === firstKey.current || !active) return;
    void read();
  }, [refreshKey, active, read]);

  // Feature 217: the text "changes applied" goes away 10 seconds after the apply.
  const [now, setNow] = useState(() => Date.now());
  const last = state?.autoApply?.lastResult ?? null;
  const appliedAt = last && last.state === 'applied' ? Date.parse(last.at) : Number.NaN;
  useEffect(() => {
    if (Number.isNaN(appliedAt)) return undefined;
    const remaining = appliedAt + APPLIED_TEXT_MS - Date.now();
    if (remaining <= 0) return undefined;
    setNow(Date.now());
    const timer = setTimeout(() => setNow(Date.now()), remaining + 1);
    return () => clearTimeout(timer);
  }, [appliedAt]);

  if (!hasTemplate) return null;
  const waiting = state !== null && (state.needsUpgrade || state.count > 0);
  const pending = state?.autoApply?.pending === true;
  const failed = waiting && !state?.needsUpgrade && !pending && last?.state === 'failed';
  const showApplied = !waiting && last?.state === 'applied' && last.appliedCount > 0
    && !Number.isNaN(appliedAt) && now - appliedAt < APPLIED_TEXT_MS;
  // The review stays open after an apply, so that the operator sees the result.
  if (!waiting && !showApplied && !reviewOpen) return null;

  let text: string;
  let canReview = true;
  if (state?.needsUpgrade) {
    text = 'The template needs an upgrade before its changes can apply.';
  } else if (pending && waiting) {
    text = state?.autoApply?.sequenceRunning ? 'Changes apply after the current sequence.' : 'Changes apply now.';
    canReview = false;
  } else if (failed) {
    const reason = last?.errors?.join(' ') ?? '';
    text = `The changes could not be applied${reason ? `: ${reason}` : '.'}`;
  } else {
    text = `${changesText(state?.count ?? 0)} ${state?.count === 1 ? 'waits' : 'wait'} in the template.`;
  }

  return (
    <div className="template-changes-notice" data-testid="template-changes-notice">
      {waiting && state && (
        <div className="template-changes-notice__row" role="status">
          <span>{text}</span>
          {canReview && !reviewOpen && <Button onClick={() => setReviewOpen(true)}>Review changes</Button>}
        </div>
      )}
      {showApplied && last && (
        <div className="template-changes-notice__row" role="status">
          <span>{`${changesText(last.appliedCount)} applied to the running queue.`}</span>
        </div>
      )}
      {reviewOpen && (
        <ReviewTemplateChangesDialog
          queueId={queueId}
          paused={paused}
          onClose={() => setReviewOpen(false)}
          onApplied={() => { void read(); onChanged?.(); }}
        />
      )}
    </div>
  );
};
