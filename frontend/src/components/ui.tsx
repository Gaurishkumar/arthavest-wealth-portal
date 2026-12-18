import {
  AlertTriangle, Ban, CheckCircle2, CircleDashed, Clock3, Frown, Inbox, Meh, MessageCircleQuestion,
  PencilLine, Send, Smile, XCircle, type LucideIcon,
} from 'lucide-react';
import { useEffect, useId, useRef, type ButtonHTMLAttributes, type InputHTMLAttributes, type ReactNode } from 'react';
import { ApiError } from '../api/client';
import type { ApplicationStatus, DocumentStatus, Sentiment, TicketPriority, TicketStatus } from '../api/types';
import { humanize, statusLabel } from '../lib/format';

// ---------- Button ----------

interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: 'primary' | 'secondary' | 'quiet' | 'danger';
  busy?: boolean;
  small?: boolean;
}

export function Button({ variant = 'primary', busy, small, className = '', children, disabled, type = 'button', ...rest }: ButtonProps) {
  return (
    <button type={type} className={`btn btn-${variant} ${small ? 'btn-small' : ''} ${className}`}
      disabled={disabled || busy} aria-busy={busy || undefined} {...rest}>
      {busy && <span className="spinner" aria-hidden="true" />}
      {children}
    </button>
  );
}

// ---------- Form fields ----------

/** Connects label, hint and error to the control for screen readers. */
export function Field({ label, error, hint, children }: {
  label: string; error?: string; hint?: ReactNode;
  children: (props: { id: string; 'aria-invalid'?: true; 'aria-describedby'?: string }) => ReactNode;
}) {
  const id = useId();
  const note = error ?? hint;
  return (
    <div className={`field ${error ? 'field-error' : ''}`}>
      <label htmlFor={id}>{label}</label>
      {children({ id, 'aria-invalid': error ? true : undefined, 'aria-describedby': note ? `${id}-note` : undefined })}
      {note && <p id={`${id}-note`} className="field-note" role={error ? 'alert' : undefined}>{note}</p>}
    </div>
  );
}

export function SearchInput(props: InputHTMLAttributes<HTMLInputElement>) {
  return <input type="search" className="input input-search" {...props} />;
}

// ---------- Badges: always icon + text, never colour alone ----------

type Tone = 'neutral' | 'info' | 'good' | 'warn' | 'bad';

export function Badge({ tone, icon: Icon, children }: { tone: Tone; icon?: LucideIcon; children: ReactNode }) {
  return <span className={`badge badge-${tone}`}>{Icon && <Icon size={14} aria-hidden="true" />}{children}</span>;
}

const applicationBadge: Record<ApplicationStatus, [Tone, LucideIcon]> = {
  Draft: ['neutral', PencilLine],
  Submitted: ['info', Send],
  UnderReview: ['info', Clock3],
  InfoRequired: ['warn', MessageCircleQuestion],
  Approved: ['good', CheckCircle2],
  Rejected: ['bad', XCircle],
  Withdrawn: ['neutral', Ban],
};

export function ApplicationBadge({ status }: { status: ApplicationStatus }) {
  const [tone, icon] = applicationBadge[status];
  return <Badge tone={tone} icon={icon}>{statusLabel[status]}</Badge>;
}

const documentBadge: Record<DocumentStatus, [Tone, LucideIcon, string]> = {
  Pending: ['info', Clock3, 'Being checked'],
  Verified: ['good', CheckCircle2, 'Verified'],
  Rejected: ['bad', XCircle, 'Replace this file'],
};

export function DocumentBadge({ status }: { status: DocumentStatus | null }) {
  if (!status) return <Badge tone="neutral" icon={CircleDashed}>Not uploaded</Badge>;
  const [tone, icon, text] = documentBadge[status];
  return <Badge tone={tone} icon={icon}>{text}</Badge>;
}

const ticketBadge: Record<TicketStatus, [Tone, LucideIcon]> = {
  Open: ['warn', Inbox],
  InProgress: ['info', Clock3],
  AwaitingCustomer: ['neutral', MessageCircleQuestion],
  Resolved: ['good', CheckCircle2],
  Closed: ['neutral', Ban],
};

export function TicketBadge({ status, forCustomer }: { status: TicketStatus; forCustomer?: boolean }) {
  const [tone, icon] = ticketBadge[status];
  const text = forCustomer && status === 'AwaitingCustomer' ? 'Reply received' : humanize(status);
  return <Badge tone={tone} icon={icon}>{text}</Badge>;
}

const sentimentBadge: Record<Sentiment, [Tone, LucideIcon]> = {
  Positive: ['good', Smile],
  Neutral: ['neutral', Meh],
  Negative: ['warn', Frown],
  VeryNegative: ['bad', AlertTriangle],
};

export function SentimentBadge({ sentiment }: { sentiment: Sentiment | null }) {
  if (!sentiment) return <span className="muted">Not analysed</span>;
  const [tone, icon] = sentimentBadge[sentiment];
  return <Badge tone={tone} icon={icon}>{humanize(sentiment)}</Badge>;
}

export function PriorityBadge({ priority }: { priority: TicketPriority }) {
  const tone: Tone = priority === 'Urgent' ? 'bad' : priority === 'High' ? 'warn' : 'neutral';
  return <Badge tone={tone}>{priority}</Badge>;
}

// ---------- Page states ----------

export function PageHeader({ title, lead, actions }: { title: string; lead?: ReactNode; actions?: ReactNode }) {
  useEffect(() => { document.title = `${title} · Arthavest`; }, [title]);
  return (
    <header className="page-header">
      <div>
        <h1>{title}</h1>
        {lead && <p className="lead">{lead}</p>}
      </div>
      {actions && <div className="page-actions">{actions}</div>}
    </header>
  );
}

export function Loading({ rows = 3 }: { rows?: number }) {
  return (
    <div className="stack" role="status" aria-label="Loading">
      {Array.from({ length: rows }, (_, i) => <div key={i} className="skeleton" />)}
    </div>
  );
}

export function ErrorState({ error, onRetry }: { error: unknown; onRetry?: () => void }) {
  return (
    <div className="state" role="alert">
      <AlertTriangle size={28} aria-hidden="true" />
      <p>{error instanceof ApiError ? error.message : 'Something went wrong. Please try again.'}</p>
      {onRetry && <Button variant="secondary" onClick={onRetry}>Try again</Button>}
    </div>
  );
}

export function EmptyState({ title, children, action }: { title: string; children?: ReactNode; action?: ReactNode }) {
  return (
    <div className="state">
      <Inbox size={28} aria-hidden="true" />
      <h2>{title}</h2>
      {children && <p>{children}</p>}
      {action}
    </div>
  );
}

export function FormError({ error }: { error: unknown }) {
  if (!error) return null;
  return (
    <p className="notice notice-bad" role="alert">
      <AlertTriangle size={18} aria-hidden="true" />
      {error instanceof ApiError ? error.message : 'Something went wrong. Please try again.'}
    </p>
  );
}

export function Pagination({ page, pageSize, total, onPage }: {
  page: number; pageSize: number; total: number; onPage: (page: number) => void;
}) {
  const pages = Math.max(1, Math.ceil(total / pageSize));
  if (pages === 1) return null;
  return (
    <nav className="pagination" aria-label="Pages">
      <Button variant="secondary" small disabled={page <= 1} onClick={() => onPage(page - 1)}>Previous</Button>
      <span>Page {page} of {pages}</span>
      <Button variant="secondary" small disabled={page >= pages} onClick={() => onPage(page + 1)}>Next</Button>
    </nav>
  );
}

// ---------- Modal: the native <dialog> gives focus trapping and Escape for free ----------

export function Modal({ title, onClose, children, wide }: { title: string; onClose: () => void; children: ReactNode; wide?: boolean }) {
  const ref = useRef<HTMLDialogElement>(null);
  const titleId = useId();
  useEffect(() => {
    const dialog = ref.current;
    if (dialog && !dialog.open) dialog.showModal();
    return () => dialog?.close();
  }, []);
  return (
    <dialog ref={ref} className={`modal ${wide ? 'modal-wide' : ''}`} aria-labelledby={titleId}
      onCancel={(e) => { e.preventDefault(); onClose(); }}
      onClick={(e) => { if (e.target === ref.current) onClose(); }}>
      <div className="modal-body">
        <h2 id={titleId}>{title}</h2>
        {children}
      </div>
    </dialog>
  );
}
