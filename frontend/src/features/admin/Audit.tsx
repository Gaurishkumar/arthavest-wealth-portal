import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { api, query } from '../../api/client';
import type { AuditItem, Paged } from '../../api/types';
import { EmptyState, ErrorState, Loading, PageHeader, Pagination, SearchInput } from '../../components/ui';
import { formatDateTime } from '../../lib/format';
import { useDebounced } from '../../lib/useDebounced';

const areas = ['user', 'profile', 'document', 'application', 'ticket', 'product'];

export default function Audit() {
  const [area, setArea] = useState('');
  const [entity, setEntity] = useState('');
  const [page, setPage] = useState(1);
  const entityId = useDebounced(entity);
  const params = query({ action: area && `${area}.`, entityId, page });
  const list = useQuery({ queryKey: ['admin', 'audit', params], queryFn: ({ signal }) => api.get<Paged<AuditItem>>(`/admin/audit${params}`, signal), placeholderData: keepPreviousData });
  return (
    <>
      <PageHeader title="Audit log" lead="Who did what, newest first. Entries cannot be changed or deleted." />
      <div className="filters">
        <select aria-label="Area" value={area} onChange={(e) => { setArea(e.target.value); setPage(1); }}><option value="">All areas</option>{areas.map((a) => <option key={a}>{a}</option>)}</select>
        <SearchInput placeholder="Record id" aria-label="Record id" value={entity} onChange={(e) => { setEntity(e.target.value); setPage(1); }} />
      </div>
      {list.isPending && <Loading />}
      {list.isError && <ErrorState error={list.error} onRetry={() => list.refetch()} />}
      {list.data?.items.length === 0 && <EmptyState title="No entries match">Change the filters to see more.</EmptyState>}
      {!!list.data?.items.length && (
        <div className="table-wrap"><table>
          <thead><tr><th>Time</th><th>Person</th><th>Action</th><th>Details</th><th>Record</th><th>IP address</th></tr></thead>
          <tbody>{list.data.items.map((a) => (
            <tr key={a.id}>
              <td className="num" style={{ whiteSpace: 'nowrap' }}>{formatDateTime(a.occurredAt)}</td><td>{a.actor}</td>
              <td className="mono">{a.action}</td><td>{a.details}</td>
              <td className="mono small" title={a.entityId}>{a.entityType} {a.entityId.slice(0, 8)}</td><td className="mono small">{a.ipAddress}</td>
            </tr>
          ))}</tbody>
        </table></div>
      )}
      {list.data && <Pagination page={page} pageSize={list.data.pageSize} total={list.data.totalCount} onPage={setPage} />}
    </>
  );
}
