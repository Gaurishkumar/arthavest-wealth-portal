import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import type { Product } from '../../api/types';
import { useToast } from '../../components/Toast';
import { Badge, Button, ErrorState, Loading, PageHeader } from '../../components/ui';
import { categoryLabel, shortMoney } from '../../lib/format';

export default function AdminProducts() {
  const toast = useToast();
  const queryClient = useQueryClient();
  const list = useQuery({ queryKey: ['admin', 'products'], queryFn: ({ signal }) => api.get<Product[]>('/admin/products', signal) });
  const setActive = useMutation({
    mutationFn: (p: Product) => api.put(`/admin/products/${p.id}/active`, { active: !p.isActive }),
    onSuccess: (_, p) => {
      queryClient.invalidateQueries({ queryKey: ['admin', 'products'] });
      toast.success(`${p.name} ${p.isActive ? 'closed for' : 'opened for'} applications`);
    },
    onError: toast.error,
  });
  return (
    <>
      <PageHeader title="Products" lead="Closing a product hides it from customers. Applications already submitted continue." />
      {list.isPending && <Loading />}
      {list.isError && <ErrorState error={list.error} onRetry={() => list.refetch()} />}
      {list.data && (
        <div className="table-wrap"><table>
          <thead><tr><th>Code</th><th>Name</th><th>Category</th><th className="right">Rate</th><th>Amount</th><th>Status</th><th><span className="visually-hidden">Actions</span></th></tr></thead>
          <tbody>{list.data.map((p) => (
            <tr key={p.id}>
              <td className="mono">{p.code}</td><td>{p.name}</td><td>{categoryLabel[p.category]}</td>
              <td className="right num">{p.indicativeRate.toFixed(2)}%</td>
              <td>{shortMoney(p.minAmount)} to {shortMoney(p.maxAmount)}</td>
              <td><Badge tone={p.isActive ? 'good' : 'neutral'}>{p.isActive ? 'Open' : 'Closed'}</Badge></td>
              <td className="right"><Button small variant="quiet" busy={setActive.isPending && setActive.variables?.id === p.id} onClick={() => setActive.mutate(p)}>{p.isActive ? 'Close' : 'Open'}</Button></td>
            </tr>
          ))}</tbody>
        </table></div>
      )}
    </>
  );
}
