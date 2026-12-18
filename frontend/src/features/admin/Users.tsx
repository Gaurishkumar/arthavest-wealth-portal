import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { api, ApiError, query } from '../../api/client';
import type { Paged, Role, UserListItem } from '../../api/types';
import { useUser } from '../../auth/AuthContext';
import { useToast } from '../../components/Toast';
import { Badge, Button, EmptyState, ErrorState, Field, FormError, Loading, Modal, PageHeader, Pagination, SearchInput } from '../../components/ui';
import { formatDate, humanize } from '../../lib/format';
import { passwordRules } from '../../lib/password';
import { useDebounced } from '../../lib/useDebounced';

const roles: Role[] = ['Customer', 'KycOfficer', 'SupportAgent', 'Admin'];

export default function Users() {
  const me = useUser();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [role, setRole] = useState('');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const [confirm, setConfirm] = useState<UserListItem | null>(null);
  const term = useDebounced(search);
  const params = query({ role, search: term, page });
  const list = useQuery({ queryKey: ['admin', 'users', params], queryFn: ({ signal }) => api.get<Paged<UserListItem>>(`/admin/users${params}`, signal), placeholderData: keepPreviousData });
  const setActive = useMutation({
    mutationFn: (v: { user: UserListItem; active: boolean }) => api.put(`/admin/users/${v.user.id}/active`, { active: v.active }),
    onSuccess: (_, v) => {
      queryClient.invalidateQueries({ queryKey: ['admin', 'users'] });
      setConfirm(null);
      toast.success(`${v.user.fullName} ${v.active ? 'activated' : 'deactivated'}`);
    },
    onError: toast.error,
  });
  return (
    <>
      <PageHeader title="Users" lead="Customers register themselves. Staff accounts are created here." actions={<Button onClick={() => setCreating(true)}>Add staff member</Button>} />
      <div className="filters">
        <select aria-label="Role" value={role} onChange={(e) => { setRole(e.target.value); setPage(1); }}><option value="">All roles</option>{roles.map((r) => <option key={r} value={r}>{humanize(r)}</option>)}</select>
        <SearchInput placeholder="Name or email" aria-label="Search" value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
      </div>
      {list.isPending && <Loading />}
      {list.isError && <ErrorState error={list.error} onRetry={() => list.refetch()} />}
      {list.data?.items.length === 0 && <EmptyState title="No users match">Change the filters to see more.</EmptyState>}
      {!!list.data?.items.length && (
        <div className="table-wrap"><table>
          <thead><tr><th>Name</th><th>Email</th><th>Role</th><th>Status</th><th>Created</th><th><span className="visually-hidden">Actions</span></th></tr></thead>
          <tbody>{list.data.items.map((u) => (
            <tr key={u.id}>
              <td>{u.fullName}</td><td>{u.email}</td><td>{humanize(u.role)}</td>
              <td><Badge tone={u.isActive ? 'good' : 'neutral'}>{u.isActive ? 'Active' : 'Deactivated'}</Badge></td>
              <td className="muted">{formatDate(u.createdAt)}</td>
              <td className="right">{u.id !== me.id && (u.isActive
                ? <Button small variant="quiet" onClick={() => setConfirm(u)}>Deactivate</Button>
                : <Button small variant="quiet" onClick={() => setActive.mutate({ user: u, active: true })}>Activate</Button>)}</td>
            </tr>
          ))}</tbody>
        </table></div>
      )}
      {list.data && <Pagination page={page} pageSize={list.data.pageSize} total={list.data.totalCount} onPage={setPage} />}
      {creating && <CreateStaff onClose={() => setCreating(false)} onCreated={() => { setCreating(false); queryClient.invalidateQueries({ queryKey: ['admin', 'users'] }); toast.success('Staff member added'); }} />}
      {confirm && (
        <Modal title={`Deactivate ${confirm.fullName}?`} onClose={() => setConfirm(null)}>
          <p>They are signed out everywhere and cannot sign in until activated again.</p>
          <div className="row"><Button variant="danger" busy={setActive.isPending} onClick={() => setActive.mutate({ user: confirm, active: false })}>Deactivate</Button><Button variant="secondary" onClick={() => setConfirm(null)}>Cancel</Button></div>
        </Modal>
      )}
    </>
  );
}

interface Form { fullName: string; email: string; password: string; role: Role }

function CreateStaff({ onClose, onCreated }: { onClose: () => void; onCreated: () => void }) {
  const { register, handleSubmit, setError, formState: { errors } } = useForm<Form>({ defaultValues: { fullName: '', email: '', password: '', role: 'SupportAgent' } });
  const create = useMutation({
    mutationFn: (f: Form) => api.post('/admin/users', f),
    onSuccess: onCreated,
    onError: (e) => { if (e instanceof ApiError) for (const [name, message] of Object.entries(e.fieldErrors)) setError(name as keyof Form, { message }); },
  });
  return (
    <Modal title="Add staff member" onClose={onClose}>
      <form className="stack" noValidate onSubmit={handleSubmit((f) => create.mutate(f))}>
        <FormError error={create.error} />
        <Field label="Full name" error={errors.fullName?.message}>{(p) => <input {...p} autoComplete="off" {...register('fullName', { required: 'Enter a name.' })} />}</Field>
        <Field label="Email" error={errors.email?.message}>{(p) => <input {...p} type="email" autoComplete="off" {...register('email', { required: 'Enter an email.' })} />}</Field>
        <Field label="Role">{(p) => <select {...p} {...register('role')}>{roles.slice(1).map((r) => <option key={r} value={r}>{humanize(r)}</option>)}</select>}</Field>
        <Field label="Temporary password" error={errors.password?.message} hint="Ask them to change it after signing in.">
          {(p) => <input {...p} type="password" autoComplete="new-password" {...register('password', { validate: (v) => passwordRules.every((r) => r.test(v)) || 'Use at least 12 characters with upper and lower case, a number and a symbol.' })} />}
        </Field>
        <div className="row"><Button type="submit" busy={create.isPending}>Add staff member</Button><Button variant="secondary" onClick={onClose}>Cancel</Button></div>
      </form>
    </Modal>
  );
}
