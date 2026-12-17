import { useState } from 'react';
import { zodResolver } from '@hookform/resolvers/zod';
import { useForm } from 'react-hook-form';
import { Link, Navigate, useNavigate } from 'react-router-dom';
import { z } from 'zod';
import { ApiError } from '../api/client';
import { useAuth } from '../components/AuthContext';
import { Button } from '../components/ui/Button';
import { uk } from '../i18n/uk';

const loginSchema = z.object({ email: z.string().trim().email(uk.validation.emailInvalid), password: z.string().min(1, uk.account.password) });
const registerSchema = z.object({
  name: z.string().trim().min(2, uk.validation.nameRequired),
  email: z.string().trim().email(uk.validation.emailInvalid),
  password: z.string().min(10, uk.account.passwordHint).max(128),
});
type LoginValues = z.infer<typeof loginSchema>;
type RegisterValues = z.infer<typeof registerSchema>;

export function LoginPage() {
  const auth = useAuth();
  const navigate = useNavigate();
  const [error, setError] = useState('');
  const { register, handleSubmit, formState: { errors, isSubmitting } } = useForm<LoginValues>({ resolver: zodResolver(loginSchema) });
  if (auth.profile) return <Navigate to="/account" replace />;
  const submit = handleSubmit(async (values) => {
    setError('');
    try { await auth.login(values); navigate('/account'); }
    catch { setError(uk.account.loginFailed); }
  });
  return <section className="surface-card mx-auto max-w-lg p-6 md:p-8">
    <h1 className="section-title mb-6">{uk.account.loginTitle}</h1>
    {error && <p className="mb-4 text-sm font-medium text-danger" role="alert">{error}</p>}
    <form className="space-y-5" noValidate onSubmit={(event) => void submit(event)}>
      <Field id="login-email" label={uk.account.email} error={errors.email?.message}><input id="login-email" className="field" type="email" autoComplete="email" {...register('email')} /></Field>
      <Field id="login-password" label={uk.account.password} error={errors.password?.message}><input id="login-password" className="field" type="password" autoComplete="current-password" {...register('password')} /></Field>
      <Button className="w-full" type="submit" loading={isSubmitting}>{uk.account.login}</Button>
    </form>
    <p className="mt-6 text-center text-sm text-muted">{uk.account.noAccount} <Link className="font-semibold text-brand-strong underline" to="/account/register">{uk.account.createAccount}</Link></p>
  </section>;
}

export function RegisterPage() {
  const auth = useAuth();
  const navigate = useNavigate();
  const [error, setError] = useState('');
  const { register, handleSubmit, formState: { errors, isSubmitting } } = useForm<RegisterValues>({ resolver: zodResolver(registerSchema) });
  if (auth.profile) return <Navigate to="/account" replace />;
  const submit = handleSubmit(async (values) => {
    setError('');
    try { await auth.register(values); navigate('/account'); }
    catch (cause) { setError(cause instanceof ApiError && cause.status === 409 ? uk.account.emailTaken : uk.account.registerFailed); }
  });
  return <section className="surface-card mx-auto max-w-lg p-6 md:p-8">
    <h1 className="section-title mb-6">{uk.account.registerTitle}</h1>
    {error && <p className="mb-4 text-sm font-medium text-danger" role="alert">{error}</p>}
    <form className="space-y-5" noValidate onSubmit={(event) => void submit(event)}>
      <Field id="register-name" label={uk.account.name} error={errors.name?.message}><input id="register-name" className="field" autoComplete="name" {...register('name')} /></Field>
      <Field id="register-email" label={uk.account.email} error={errors.email?.message}><input id="register-email" className="field" type="email" autoComplete="email" {...register('email')} /></Field>
      <Field id="register-password" label={uk.account.password} error={errors.password?.message}><input id="register-password" className="field" type="password" autoComplete="new-password" aria-describedby="password-hint" {...register('password')} /><span id="password-hint" className="text-xs text-muted">{uk.account.passwordHint}</span></Field>
      <Button className="w-full" type="submit" loading={isSubmitting}>{uk.account.register}</Button>
    </form>
    <p className="mt-6 text-center text-sm text-muted">{uk.account.hasAccount} <Link className="font-semibold text-brand-strong underline" to="/account/login">{uk.account.signIn}</Link></p>
  </section>;
}

function Field({ id, label, error, children }: { id: string; label: string; error?: string; children: React.ReactNode }) {
  return <div className="space-y-2"><label htmlFor={id} className="form-label">{label}</label>{children}{error && <p className="text-sm font-medium text-danger" role="alert">{error}</p>}</div>;
}
