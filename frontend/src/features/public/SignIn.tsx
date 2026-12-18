import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { Link } from 'react-router-dom';
import { useAuth } from '../../auth/AuthContext';
import { Button, Field, FormError } from '../../components/ui';
import { AuthPage } from './AuthPage';

interface Form { email: string; password: string }

export function SignIn() {
  const { signIn } = useAuth();
  const [error, setError] = useState<unknown>(null);
  const { register, handleSubmit, formState: { errors, isSubmitting } } = useForm<Form>();

  const submit = handleSubmit(async ({ email, password }) => {
    setError(null);
    // On success PublicOnly (in App.tsx) sends the user to their own home page.
    try { await signIn(email, password); } catch (e) { setError(e); }
  });

  return (
    <AuthPage title="Sign in" line="Every step of every application, on record.">
      <form className="stack" onSubmit={submit} noValidate>
        <FormError error={error} />
        <Field label="Email" error={errors.email?.message}>
          {(p) => <input {...p} type="email" autoComplete="username" {...register('email', { required: 'Enter your email.' })} />}
        </Field>
        <Field label="Password" error={errors.password?.message}>
          {(p) => <input {...p} type="password" autoComplete="current-password" {...register('password', { required: 'Enter your password.' })} />}
        </Field>
        <Button type="submit" busy={isSubmitting}>Sign in</Button>
      </form>
      <p className="muted">New here? <Link to="/register">Open an account</Link></p>
    </AuthPage>
  );
}
