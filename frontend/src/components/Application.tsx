import { Check, X } from 'lucide-react';
import type { ApplicationDetail, ApplicationStatus, TimelineEntry } from '../api/types';
import { categoryLabel, formatDate, formatDateTime, money, statusLabel, tenureText } from '../lib/format';
import { Guilloche } from './Guilloche';

/** Header of one application, drawn as a certificate and stamped once decided. */
export function Certificate({ application: a }: { application: ApplicationDetail }) {
  return (
    <section className="certificate" data-category={a.category}>
      <Guilloche pattern={a.category} />
      <div className="row between">
        <span className="note-category">{categoryLabel[a.category]}</span>
      </div>
      <span className="certificate-amount">{money(a.amount)}</span>
      <dl className="facts" style={{ maxWidth: 520 }}>
        <div><dt>Reference</dt><dd className="mono">{a.referenceNumber}</dd></div>
        <div><dt>Term</dt><dd>{tenureText(a.tenureMonths)}</dd></div>
        <div><dt>Submitted</dt><dd>{a.submittedAt ? formatDate(a.submittedAt) : 'Not yet'}</dd></div>
        {a.purpose && <div><dt>Purpose</dt><dd>{a.purpose}</dd></div>}
      </dl>
      {(a.status === 'Approved' || a.status === 'Rejected') && <span className={`stamp stamp-${a.status}`}>{statusLabel[a.status]}</span>}
    </section>
  );
}

/** The four stages a customer thinks in. Side states are shown as the stage they interrupt. */
export function ProgressTrack({ status }: { status: ApplicationStatus }) {
  const stageOf: Record<ApplicationStatus, number> = {
    Draft: 0, Submitted: 1, UnderReview: 2, InfoRequired: 2, Approved: 3, Rejected: 3, Withdrawn: -1,
  };
  const current = stageOf[status];
  if (current < 0) return <p className="notice">This application was withdrawn.</p>;
  const labels = ['Draft', 'Submitted', status === 'InfoRequired' ? 'Action needed' : 'Under review', status === 'Rejected' ? 'Not approved' : status === 'Approved' ? 'Approved' : 'Decision'];
  return (
    <ol className="track" aria-label="Progress">
      {labels.map((label, i) => {
        const finished = i < current || (i === current && status === 'Approved');
        const failed = i === current && status === 'Rejected';
        return (
          <li key={label} className={failed ? 'current failed' : finished ? 'done' : i === current ? 'current' : ''} aria-current={i === current ? 'step' : undefined}>
            <span className="dot" aria-hidden="true">{failed ? <X size={16} /> : finished ? <Check size={16} /> : null}</span>
            {label}
          </li>
        );
      })}
    </ol>
  );
}

export function Timeline({ entries }: { entries: TimelineEntry[] }) {
  return (
    <ol className="timeline">
      {[...entries].reverse().map((e, i) => (
        <li key={i}>
          <strong>{e.from === e.to ? 'Reassigned' : statusLabel[e.to]}</strong>
          <div className="small muted">{e.changedBy}, {formatDateTime(e.at)}</div>
          {e.note && e.from !== e.to && <p className="note-text prewrap">{e.note}</p>}
        </li>
      ))}
    </ol>
  );
}
