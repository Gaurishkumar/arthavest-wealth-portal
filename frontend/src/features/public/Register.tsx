import { Check, Circle } from 'lucide-react';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { Link } from 'react-router-dom';
import { ApiError } from '../../api/client';
import { useAuth } from '../../auth/AuthContext';
import { Button, Field, FormError } from '../../components/ui';
import { passwordRules } from '../../lib/password';
import { AuthPage } from './AuthPage';

interface Form { fullName: string; email: string; password: string }

export function Register() {
  const { register: createAccount } = useAuth();
  const [error, setError] = useState<unknown>(null);
  const { register, handleSubmit, watch, setError: setFieldError, formState: { errors, isSubmitting } } =
    useForm<Form>({ defaultValues: { fullName: '', email: '', password: '' } });
  const password = watch('password');

  const submit = handleSubmit(async (form) => {
    setError(null);
    try {
      await createAccount(form.fullName, form.email, form.password);
    } catch (e) {
      const fields = e instanceof ApiError ? Object.entries(e.fieldErrors) : [];
      for (const [name, message] of fields) setFieldError(name as keyof Form, { message });
      if (fields.length === 0) setError(e);
    }
  });

  return (
    <AuthPage title="Open an account" line="Your documents, uploaded once and used everywhere.">
      <form className="stack" onSubmit={submit} noValidate>
        <FormError error={error} />
        <Field label="Full name" error={errors.fullName?.message}>
          {(p) => <input {...p} autoComplete="name" {...register('fullName', { required: 'Enter your name.', minLength: { value: 2, message: 'Enter your full name.' } })} />}
        </Field>
        <Field label="Email" error={errors.email?.message}>
          {(p) => <input {...p} type="email" autoComplete="username" {...register('email', { required: 'Enter your email.', pattern: { value: /^\S+@\S+\.\S+$/, message: 'Enter a valid email, for example name@example.com.' } })} />}
        </Field>
        <Field label="Password" error={errors.password?.message}>
          {(p) => <input {...p} type="password" autoComplete="new-password"
            {...register('password', { validate: (v) => passwordRules.every((r) => r.test(v)) || 'The password does not meet every rule below.' })} />}
        </Field>
        <ul className="password-rules" aria-label="Password rules">
          {passwordRules.map((rule) => {
            const ok = rule.test(password);
            return <li key={rule.text} className={ok ? 'ok' : ''}>{ok ? <Check size={14} aria-label="met" /> : <Circle size={14} aria-label="not met" />}{rule.text}</li>;
          })}
        </ul>
        <Button type="submit" busy={isSubmitting}>Open account</Button>
      </form>
      <p className="muted">Already a customer? <Link to="/sign-in">Sign in</Link></p>
    </AuthPage>
  );
}
