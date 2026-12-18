import { useQuery } from '@tanstack/react-query';
import { api } from '../../api/client';
import type { AdminDashboard, ApplicationStatus, NamedCount } from '../../api/types';
import { ErrorState, Loading, PageHeader } from '../../components/ui';
import { humanize, statusLabel } from '../../lib/format';

/** One measure, so one colour. Every bar carries its name and value as text. */
function Bars({ title, data, label }: { title: string; data: NamedCount[]; label: (name: string) => string }) {
  const max = Math.max(1, ...data.map((d) => d.count));
  return (
    <section className="sheet">
      <h2>{title}</h2>
      <ul className="bars">
        {data.map((d) => (
          <li className="bar" key={d.name} title={`${label(d.name)}: ${d.count}`}>
            <span>{label(d.name)}</span>
            <span className="bar-track"><span className="bar-fill" data-zero={d.count === 0} style={{ width: `${(d.count / max) * 100}%` }} /></span>
            <b>{d.count}</b>
          </li>
        ))}
      </ul>
    </section>
  );
}

const outcomeLabel: Record<string, string> = { Pending: 'Not used', SentUnchanged: 'Sent as written', SentEdited: 'Sent after editing' };

export default function Overview() {
  const query = useQuery({ queryKey: ['admin', 'dashboard'], queryFn: ({ signal }) => api.get<AdminDashboard>('/admin/dashboard', signal), refetchInterval: 30_000 });
  return (
    <>
      <PageHeader title="Overview" lead="Current state of the portal. Refreshes every 30 seconds." />
      {query.isPending && <Loading />}
      {query.isError && <ErrorState error={query.error} onRetry={() => query.refetch()} />}
      {query.data && (
        <>
          <dl className="stats">
            <div className="stat"><dt>Customers with a profile</dt><dd>{query.data.customers}</dd></div>
            <div className="stat"><dt>Open applications</dt><dd>{query.data.openApplications}</dd></div>
            <div className="stat"><dt>Documents to check</dt><dd>{query.data.pendingDocuments}</dd></div>
            <div className="stat"><dt>Tickets to answer</dt><dd>{query.data.activeTickets}</dd></div>
          </dl>
          <div className="panels">
            <Bars title="Applications by status" data={query.data.applicationsByStatus} label={(n) => statusLabel[n as ApplicationStatus]} />
            <Bars title="Open tickets by sentiment" data={query.data.ticketsBySentiment} label={humanize} />
            <Bars title="What agents did with suggested replies" data={query.data.suggestionOutcomes} label={(n) => outcomeLabel[n] ?? n} />
            <section className="sheet">
              <h2>System health</h2>
              <dl className="facts">
                <div><dt>AI analyses</dt><dd>{query.data.totalAnalyses}</dd></div>
                <div><dt>Answered by fallback</dt><dd>{query.data.fallbackAnalyses}</dd></div>
                <div><dt>Background jobs waiting</dt><dd>{query.data.pendingOutbox}</dd></div>
                <div><dt>Background jobs failed</dt><dd>{query.data.failedOutbox}</dd></div>
              </dl>
            </section>
          </div>
        </>
      )}
    </>
  );
}
