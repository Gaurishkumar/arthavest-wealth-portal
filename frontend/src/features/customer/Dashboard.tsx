import { useQuery } from '@tanstack/react-query';
import { CheckCircle2, Circle } from 'lucide-react';
import { Link } from 'react-router-dom';
import { api } from '../../api/client';
import type { ApplicationListItem, AppNotification, KycDocument, Paged, Profile } from '../../api/types';
import { useUser } from '../../auth/AuthContext';
import { EmptyState, ErrorState, Loading, PageHeader } from '../../components/ui';
import { timeAgo } from '../../lib/format';
import { ApplicationRow } from './Applications';

function Step({ done, title, text, to, action }: { done: boolean; title: string; text: string; to: string; action: string }) {
  return (
    <div className={`step ${done ? 'step-done' : ''}`}>
      <strong>{done ? <CheckCircle2 size={18} aria-label="Done" /> : <Circle size={18} aria-label="To do" />}{title}</strong>
      <span className="small muted">{text}</span>
      {!done && <Link to={to}>{action}</Link>}
    </div>
  );
}

export function Dashboard() {
  const user = useUser();
  const profile = useQuery({ queryKey: ['profile'], queryFn: ({ signal }) => api.get<Profile | null>('/profile', signal) });
  const documents = useQuery({ queryKey: ['documents'], queryFn: ({ signal }) => api.get<KycDocument[]>('/documents', signal) });
  const applications = useQuery({ queryKey: ['applications', 1], queryFn: ({ signal }) => api.get<Paged<ApplicationListItem>>('/applications?page=1', signal) });
  const notifications = useQuery({ queryKey: ['notifications', 'list', 1], queryFn: ({ signal }) => api.get<Paged<AppNotification>>('/notifications?page=1', signal) });

  const hasDocuments = ['IdentityProof', 'AddressProof'].every((t) => documents.data?.some((d) => d.type === t && d.status !== 'Rejected'));
  const hasApplied = applications.data?.items.some((a) => a.status !== 'Draft') ?? false;
  const ready = profile.isSuccess && documents.isSuccess && applications.isSuccess;
  const gettingStarted = ready && !(profile.data && hasDocuments && hasApplied);

  return (
    <div className="stack-lg">
      <div>
        <PageHeader title="Home" lead={`Welcome, ${user.fullName.split(' ')[0]}.`}
          actions={<Link className="btn btn-primary" to="/products">Browse products</Link>} />
        {gettingStarted && (
          <section className="sheet" aria-labelledby="start">
            <h2 id="start">Getting started</h2>
            <div className="steps">
              <Step done={!!profile.data} title="Complete your profile" text="We need it to check what you are eligible for." to="/profile" action="Complete profile" />
              <Step done={hasDocuments} title="Upload identity and address proof" text="Used for every application you make." to="/documents" action="Upload documents" />
              <Step done={hasApplied} title="Submit your first application" text="Choose a product and tell us the amount." to="/products" action="Choose a product" />
            </div>
          </section>
        )}
      </div>
      <section>
        <div className="section-title"><h2>Your applications</h2><Link to="/applications">See all</Link></div>
        {applications.isPending && <Loading />}
        {applications.isError && <ErrorState error={applications.error} onRetry={() => applications.refetch()} />}
        {applications.data && (applications.data.items.length === 0
          ? <EmptyState title="No applications yet">Pick a product and your application will appear here.</EmptyState>
          : <div className="list">{applications.data.items.slice(0, 4).map((a) => <ApplicationRow key={a.id} item={a} />)}</div>)}
      </section>
      {!!notifications.data?.items.length && (
        <section>
          <div className="section-title"><h2>Latest updates</h2><Link to="/notifications">See all</Link></div>
          <div className="list">
            {notifications.data.items.slice(0, 4).map((n) => (
              <Link key={n.id} to={n.link ?? '/notifications'} className={`list-item ${n.isRead ? '' : 'unread'}`}>
                <span><strong>{n.title}</strong><span className="small muted">{n.body}</span></span>
                <span className="small muted">{timeAgo(n.createdAt)}</span>
              </Link>
            ))}
          </div>
        </section>
      )}
    </div>
  );
}
