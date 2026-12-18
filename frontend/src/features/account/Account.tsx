import { useMutation } from '@tanstack/react-query';
import { useForm } from 'react-hook-form';
import { api, ApiError } from '../../api/client';
import { useAuth, useUser } from '../../auth/AuthContext';
import { useToast } from '../../components/Toast';
import { Button, Field, FormError, PageHeader } from '../../components/ui';
import { passwordRules } from '../../lib/password';

interface Form { currentPassword: string; newPassword: string; repeat: string }

export default function Account() {
  const user = useUser();
  const { signOut } = useAuth();
  const toast = useToast();
  const { register, handleSubmit, setError, getValues, formState: { errors } } = useForm<Form>({ defaultValues: { currentPassword: '', newPassword: '', repeat: '' } });
  const change = useMutation({
    mutationFn: ({ currentPassword, newPassword }: Form) => api.post('/auth/change-password', { currentPassword, newPassword }),
    onSuccess: async () => {
      toast.success('Password changed. Please sign in again.');
      await signOut();
    },
    onError: (e) => {
      if (e instanceof ApiError) for (const [name, message] of Object.entries(e.fieldErrors)) setError(name as keyof Form, { message });
    },
  });
  return (
    <>
      <PageHeader title="Account" lead={user.email} />
      <form className="sheet stack" style={{ maxWidth: 460 }} noValidate onSubmit={handleSubmit((f) => change.mutate(f))}>
        <h2>Change password</h2>
        <FormError error={change.error} />
        <Field label="Current password" error={errors.currentPassword?.message}>{(p) => <input {...p} type="password" autoComplete="current-password" {...register('currentPassword', { required: 'Enter your current password.' })} />}</Field>
        <Field label="New password" error={errors.newPassword?.message} hint="At least 12 characters with upper and lower case, a number and a symbol.">
          {(p) => <input {...p} type="password" autoComplete="new-password" {...register('newPassword', { validate: (v) => passwordRules.every((r) => r.test(v)) || 'Use at least 12 characters with upper and lower case, a number and a symbol.' })} />}
        </Field>
        <Field label="Repeat new password" error={errors.repeat?.message}>{(p) => <input {...p} type="password" autoComplete="new-password" {...register('repeat', { validate: (v) => v === getValues('newPassword') || 'The passwords do not match.' })} />}</Field>
        <p className="small muted">You will be signed out on every device.</p>
        <div><Button type="submit" busy={change.isPending}>Change password</Button></div>
      </form>
    </>
  );
}
