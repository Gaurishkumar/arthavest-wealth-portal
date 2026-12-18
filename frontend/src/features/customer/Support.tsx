import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { api } from '../../api/client';
import type { ApplicationListItem, Paged, TicketCategory, TicketDetail, TicketListItem } from '../../api/types';
import { Conversation } from '../../components/Conversation';
import { useToast } from '../../components/Toast';
import { Button, EmptyState, ErrorState, Field, FormError, Loading, PageHeader, Pagination, TicketBadge } from '../../components/ui';
import { formatDate, humanize, timeAgo } from '../../lib/format';

const categories: { value: TicketCategory; label: string }[] = [
  { value: 'Application', label: 'An application' },
  { value: 'KycDocuments', label: 'KYC documents' },
  { value: 'Account', label: 'My account' },
  { value: 'Payments', label: 'Payments' },
  { value: 'Technical', label: 'A technical problem' },
  { value: 'Complaint', label: 'A complaint' },
  { value: 'Other', label: 'Something else' },
];

export function Support() {
  const [page, setPage] = useState(1);
  const list = useQuery({ queryKey: ['tickets', page], queryFn: ({ signal }) => api.get<Paged<TicketListItem>>(`/tickets?page=${page}`, signal) });
  return (
    <>
      <PageHeader title="Support" lead="Your questions and our answers." actions={<Link className="btn btn-primary" to="/support/new">New ticket</Link>} />
      {list.isPending && <Loading />}
      {list.isError && <ErrorState error={list.error} onRetry={() => list.refetch()} />}
      {list.data?.items.length === 0 && <EmptyState title="No tickets">Open a ticket when something is unclear or not working.</EmptyState>}
      {!!list.data?.items.length && (
        <div className="list">
          {list.data.items.map((t) => (
            <Link key={t.id} to={`/support/${t.id}`} className="list-item">
              <span><strong>{t.subject}</strong><span className="small muted"><span className="mono">{t.referenceNumber}</span>, {humanize(t.category).toLowerCase()}</span></span>
              <span className="stack" style={{ gap: 4, justifyItems: 'end' }}><TicketBadge status={t.status} forCustomer /><span className="small muted">{timeAgo(t.updatedAt)}</span></span>
            </Link>
          ))}
        </div>
      )}
      {list.data && <Pagination page={page} pageSize={list.data.pageSize} total={list.data.totalCount} onPage={setPage} />}
    </>
  );
}

interface Form { subject: string; category: TicketCategory; description: string; applicationId: string }

export function NewTicket() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [params] = useSearchParams();
  const linked = params.get('application') ?? '';
  const applications = useQuery({ queryKey: ['applications', 1], queryFn: ({ signal }) => api.get<Paged<ApplicationListItem>>('/applications?page=1', signal) });
  const create = useMutation({
    mutationFn: (f: Form) => api.post<TicketDetail>('/tickets', { ...f, applicationId: f.applicationId || null }),
    onSuccess: (t) => {
      queryClient.invalidateQueries({ queryKey: ['tickets'] });
      navigate(`/support/${t.id}`, { replace: true });
    },
  });
  // The select needs its options before a default value can be shown, so the form waits for them.
  if (applications.isPending) return <Loading />;
  return <NewTicketForm linked={linked} applications={applications.data?.items ?? []} busy={create.isPending} error={create.error} onSubmit={(f) => create.mutate(f)} />;
}

function NewTicketForm({ linked, applications, busy, error, onSubmit }: {
  linked: string; applications: ApplicationListItem[]; busy: boolean; error: unknown; onSubmit: (f: Form) => void;
}) {
  const { register, handleSubmit, formState: { errors } } = useForm<Form>({
    defaultValues: { subject: '', description: '', category: 'Application', applicationId: linked },
  });
  // The cached list may be older than the linked application. Its option must exist on the first
  // render, or the browser would reset the select to None.
  const options = linked && !applications.some((a) => a.id === linked)
    ? [{ id: linked, referenceNumber: 'Selected', productName: 'application' }, ...applications]
    : applications;
  return (
    <>
      <PageHeader title="New ticket" lead="Describe the issue. Never include your password, PIN, OTP or full card number." />
      <form className="sheet stack" style={{ maxWidth: 720 }} noValidate onSubmit={handleSubmit(onSubmit)}>
        <FormError error={error} />
        <Field label="Subject" error={errors.subject?.message}>
          {(p) => <input {...p} {...register('subject', { required: 'Enter a subject.', minLength: { value: 5, message: 'Use at least 5 characters.' }, maxLength: { value: 150, message: 'Use at most 150 characters.' } })} />}
        </Field>
        <div className="form-grid">
          <Field label="What is it about?">{(p) => <select {...p} {...register('category')}>{categories.map((c) => <option key={c.value} value={c.value}>{c.label}</option>)}</select>}</Field>
          <Field label="Related application (optional)">
            {(p) => <select {...p} {...register('applicationId')}><option value="">None</option>{options.map((a) => <option key={a.id} value={a.id}>{a.referenceNumber} {a.productName}</option>)}</select>}
          </Field>
        </div>
        <Field label="Description" error={errors.description?.message}>
          {(p) => <textarea {...p} rows={7} {...register('description', { required: 'Describe the issue.', minLength: { value: 10, message: 'Use at least 10 characters.' }, maxLength: { value: 4000, message: 'Use at most 4000 characters.' } })} />}
        </Field>
        <div className="row"><Button type="submit" busy={busy}>Send ticket</Button><Link className="btn btn-quiet" to="/support">Cancel</Link></div>
      </form>
    </>
  );
}

export function TicketPage() {
  const { id } = useParams();
  const toast = useToast();
  const queryClient = useQueryClient();
  const key = ['tickets', 'detail', id];
  const query = useQuery({ queryKey: key, queryFn: ({ signal }) => api.get<TicketDetail>(`/tickets/${id}`, signal), refetchInterval: 20_000 });
  const { register, handleSubmit, reset, formState: { errors } } = useForm<{ body: string }>({ defaultValues: { body: '' } });
  const update = (t: TicketDetail) => {
    queryClient.setQueryData(key, t);
    queryClient.invalidateQueries({ queryKey: ['tickets'] });
  };
  const reply = useMutation({
    mutationFn: (body: string) => api.post<TicketDetail>(`/tickets/${id}/messages`, { body }),
    onSuccess: (t) => { update(t); reset(); },
    onError: toast.error,
  });
  const close = useMutation({
    mutationFn: () => api.post<TicketDetail>(`/tickets/${id}/close`),
    onSuccess: (t) => { update(t); toast.success('Ticket closed'); },
    onError: toast.error,
  });
  if (query.isPending) return <Loading />;
  if (query.isError) return <ErrorState error={query.error} onRetry={() => query.refetch()} />;
  const t = query.data;
  const closed = t.status === 'Closed';
  return (
    <>
      <PageHeader title={t.subject}
        lead={<span className="row"><TicketBadge status={t.status} forCustomer /><span className="mono">{t.referenceNumber}</span><span>Opened {formatDate(t.createdAt)}</span>{t.applicationId && <Link to={`/applications/${t.applicationId}`}>{t.applicationReference}</Link>}</span>}
        actions={!closed && <Button variant="secondary" busy={close.isPending} onClick={() => close.mutate()}>Close ticket</Button>} />
      <section className="sheet" style={{ maxWidth: 860 }}>
        <Conversation messages={t.messages} own="Customer" />
        {closed ? <p className="notice" style={{ marginTop: 24 }}>This ticket is closed. Open a new ticket if you need more help.</p> : (
          <form className="composer" noValidate onSubmit={handleSubmit((f) => reply.mutate(f.body))}>
            <Field label="Your reply" error={errors.body?.message}>{(p) => <textarea {...p} {...register('body', { required: 'Write a reply first.', maxLength: { value: 4000, message: 'Use at most 4000 characters.' } })} />}</Field>
            <div><Button type="submit" busy={reply.isPending}>Send reply</Button></div>
          </form>
        )}
      </section>
    </>
  );
}
