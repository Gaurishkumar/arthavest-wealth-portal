import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { MessageCircleQuestion } from 'lucide-react';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { Link, useParams } from 'react-router-dom';
import { api } from '../../api/client';
import type { ApplicationDetail } from '../../api/types';
import { Certificate, ProgressTrack, Timeline } from '../../components/Application';
import { useToast } from '../../components/Toast';
import { UploadButton } from '../../components/UploadButton';
import { ApplicationBadge, Button, DocumentBadge, ErrorState, Field, FormError, Loading, Modal, PageHeader } from '../../components/ui';
import { documentHint, documentLabel, money } from '../../lib/format';

export function ApplicationPage() {
  const { id } = useParams();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [dialog, setDialog] = useState<'edit' | 'withdraw' | null>(null);
  const key = ['applications', 'detail', id];
  const query = useQuery({ queryKey: key, queryFn: ({ signal }) => api.get<ApplicationDetail>(`/applications/${id}`, signal), refetchInterval: 30_000 });

  const done = (updated: ApplicationDetail, message: string) => {
    queryClient.setQueryData(key, updated);
    queryClient.invalidateQueries({ queryKey: ['applications'] });
    queryClient.invalidateQueries({ queryKey: ['notifications'] });
    setDialog(null);
    toast.success(message);
  };
  const submit = useMutation({
    mutationFn: () => api.post<ApplicationDetail>(`/applications/${id}/submit`),
    onSuccess: (a) => done(a, 'Application submitted'),
  });
  const withdraw = useMutation({
    mutationFn: () => api.post<ApplicationDetail>(`/applications/${id}/withdraw`),
    onSuccess: (a) => done(a, 'Application withdrawn'),
    onError: toast.error,
  });

  if (query.isPending) return <Loading />;
  if (query.isError) return <ErrorState error={query.error} onRetry={() => query.refetch()} />;
  const a = query.data;
  const canEdit = a.status === 'Draft' || a.status === 'InfoRequired';
  const isOpen = !['Approved', 'Rejected', 'Withdrawn'].includes(a.status);
  const ready = a.requiredDocuments.every((d) => d.document && d.document.status !== 'Rejected');
  const lastRequest = [...a.timeline].reverse().find((t) => t.to === 'InfoRequired');

  return (
    <>
      <PageHeader title={a.productName} lead={<ApplicationBadge status={a.status} />} actions={
        <>
          {canEdit && <Button variant="secondary" onClick={() => setDialog('edit')}>Edit details</Button>}
          {canEdit && <Button busy={submit.isPending} disabled={!ready} onClick={() => submit.mutate()}>{a.status === 'Draft' ? 'Submit application' : 'Resubmit'}</Button>}
        </>
      } />
      <div className="split">
        <div className="stack">
          <FormError error={submit.error} />
          {a.status === 'InfoRequired' && lastRequest?.note && (
            <div className="notice notice-warn"><MessageCircleQuestion size={18} aria-hidden="true" /><div><strong>The bank needs something from you</strong><p className="prewrap">{lastRequest.note}</p></div></div>
          )}
          {a.status === 'Rejected' && a.decisionReason && (
            <div className="notice notice-bad"><div><strong>Why it was not approved</strong><p className="prewrap">{a.decisionReason}</p></div></div>
          )}
          <Certificate application={a} />
          <section className="sheet"><ProgressTrack status={a.status} /></section>
          <section className="sheet">
            <h2>Documents for this application</h2>
            {a.requiredDocuments.map(({ type, document }) => (
              <div className="doc" key={type}>
                <div>
                  <strong>{documentLabel[type]}</strong>
                  <div className="small muted">{document ? document.fileName : documentHint[type]}</div>
                  {document?.rejectionReason && <div className="small" style={{ color: 'var(--bad)' }}>{document.rejectionReason}</div>}
                </div>
                <div className="doc-actions">
                  <DocumentBadge status={document?.status ?? null} />
                  {isOpen && document?.status !== 'Verified' && <UploadButton type={type} replace={!!document && document.status !== 'Rejected'} />}
                </div>
              </div>
            ))}
            {a.status === 'Draft' && !ready && <p className="small muted" style={{ marginTop: 16 }}>Upload every document to enable submission.</p>}
          </section>
        </div>
        <aside className="stack">
          <section className="sheet"><h2>History</h2><Timeline entries={a.timeline} /></section>
          <section className="sheet stack">
            <p className="small muted">Questions about this application?</p>
            <Link className="btn btn-secondary" to={`/support/new?application=${a.id}`}>Ask support</Link>
            {isOpen && <Button variant="quiet" onClick={() => setDialog('withdraw')}>Withdraw application</Button>}
          </section>
        </aside>
      </div>
      {dialog === 'edit' && <EditDialog application={a} onClose={() => setDialog(null)} onSaved={(u) => done(u, 'Details saved')} />}
      {dialog === 'withdraw' && (
        <Modal title="Withdraw this application?" onClose={() => setDialog(null)}>
          <p>The review stops and this cannot be undone. You can start a new application later.</p>
          <div className="row">
            <Button variant="danger" busy={withdraw.isPending} onClick={() => withdraw.mutate()}>Withdraw application</Button>
            <Button variant="secondary" onClick={() => setDialog(null)}>Keep it</Button>
          </div>
        </Modal>
      )}
    </>
  );
}

function EditDialog({ application: a, onClose, onSaved }: { application: ApplicationDetail; onClose: () => void; onSaved: (a: ApplicationDetail) => void }) {
  const { register, handleSubmit, formState: { errors } } = useForm({
    defaultValues: { amount: a.amount, tenureMonths: a.tenureMonths ?? 0, purpose: a.purpose ?? '' },
  });
  const save = useMutation({
    mutationFn: (f: { amount: number; tenureMonths: number; purpose: string }) =>
      api.put<ApplicationDetail>(`/applications/${a.id}`, { amount: f.amount, tenureMonths: a.minTenureMonths === null ? null : f.tenureMonths, purpose: f.purpose || null }),
    onSuccess: onSaved,
  });
  return (
    <Modal title="Edit details" onClose={onClose}>
      <form className="stack" noValidate onSubmit={handleSubmit((f) => save.mutate(f))}>
        <FormError error={save.error} />
        <Field label="Amount in rupees" error={errors.amount?.message} hint={`${money(a.minAmount)} to ${money(a.maxAmount)}`}>
          {(p) => <input {...p} type="number" {...register('amount', { valueAsNumber: true, validate: (v) => (v >= a.minAmount && v <= a.maxAmount) || `Enter between ${money(a.minAmount)} and ${money(a.maxAmount)}.` })} />}
        </Field>
        {a.minTenureMonths !== null && (
          <Field label="Term in months" error={errors.tenureMonths?.message} hint={`${a.minTenureMonths} to ${a.maxTenureMonths} months`}>
            {(p) => <input {...p} type="number" {...register('tenureMonths', { valueAsNumber: true, validate: (v) => (Number.isInteger(v) && v >= a.minTenureMonths! && v <= a.maxTenureMonths!) || `Enter between ${a.minTenureMonths} and ${a.maxTenureMonths} months.` })} />}
          </Field>
        )}
        <Field label="Purpose (optional)" error={errors.purpose?.message}>
          {(p) => <textarea {...p} {...register('purpose', { maxLength: { value: 300, message: 'Use at most 300 characters.' } })} />}
        </Field>
        <div className="row"><Button type="submit" busy={save.isPending}>Save details</Button><Button variant="secondary" onClick={onClose}>Cancel</Button></div>
      </form>
    </Modal>
  );
}
