import { useState } from 'react';
import { KeyRound, Pencil } from 'lucide-react';
import { Link, Navigate, useNavigate } from 'react-router-dom';
import { useMyOrders } from '../api/hooks';
import { useAuth } from '../components/AuthContext';
import { Button } from '../components/ui/Button';
import { EmptyState, ErrorMessage } from '../components/ui/Feedback';
import { PriceTag } from '../components/ui/PriceTag';
import { Skeleton } from '../components/ui/Skeleton';
import { useToast } from '../components/ui/ToastContext';
import { Modal } from '../components/ui/Dialog';
import { uk } from '../i18n/uk';

export function AccountPage() {
  const auth = useAuth();
  const orders = useMyOrders();
  const navigate = useNavigate();

  if (auth.loading) return <div className="surface-card mx-auto max-w-3xl space-y-4 p-6" role="status" aria-label={uk.common.loading}><Skeleton className="h-8 w-1/2" /><Skeleton className="h-24 w-full" /></div>;
  if (!auth.profile) return <Navigate to="/account/login" replace />;

  const logout = async () => { await auth.logout(); navigate('/'); };
  return <div className="mx-auto max-w-4xl space-y-8">
    <section className="surface-card flex flex-wrap items-center justify-between gap-4 p-6 md:p-8">
      <div><p className="section-eyebrow">{uk.account.title}</p><h1 className="section-title">{auth.profile.name}</h1><p className="mt-2 text-muted">{auth.profile.email}</p></div>
      <Button variant="secondary" onClick={() => void logout()}>{uk.account.logout}</Button>
    </section>
    {auth.cartMergeNotice && <p className="rounded-control border border-warning-soft bg-warning-soft p-4 text-sm text-warning" role="status">{auth.cartMergeNotice}</p>}
    <ProfileSettings />
    <section>
      <h2 className="mb-4 text-2xl font-bold">{uk.account.orders}</h2>
      {orders.isPending ? <div className="grid gap-3" role="status" aria-label={uk.common.loading}>{[1, 2].map((item) => <Skeleton key={item} className="h-28 w-full" />)}</div>
        : orders.isError ? <ErrorMessage onRetry={() => void orders.refetch()} />
          : orders.data.items.length === 0 ? <EmptyState title={uk.account.noOrders} />
            : <ul className="grid gap-3">{orders.data.items.map((order) => <li className="surface-card flex flex-wrap items-center justify-between gap-4 p-5" key={order.id}>
              <div className="min-w-0 flex-1"><Link className="break-all font-semibold text-brand-strong underline" to={`/orders/${order.id}`}>{uk.account.orderNumber} · {order.id}</Link><p className="mt-1 text-sm text-muted">{uk.account.orderDate}: {new Intl.DateTimeFormat('uk-UA', { dateStyle: 'medium' }).format(new Date(order.createdAt))}</p><p className="text-sm text-muted">{uk.account.orderStatus}: {uk.checkout.statuses[order.status as keyof typeof uk.checkout.statuses] ?? order.status}</p></div>
              <PriceTag price={order.total} className="text-lg font-bold" /><Link className="focus-ring min-h-11 rounded-control px-3 py-2 text-sm font-semibold text-brand-strong hover:bg-page" to={`/orders/${order.id}`}>{uk.account.viewOrder}</Link>
            </li>)}</ul>}
    </section>
  </div>;
}

function ProfileSettings() {
  const auth = useAuth();
  const toast = useToast();
  const [editing, setEditing] = useState<'name' | 'password' | null>(null);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');
  const passwordMode = editing === 'password';
  const close = () => { if (!saving) { setEditing(null); setError(''); } };
  const save = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!auth.profile || saving) return;
    const form = new FormData(event.currentTarget);
    const name = passwordMode ? auth.profile.name : String(form.get('name') ?? '').trim();
    const currentPassword = String(form.get('currentPassword') ?? '');
    const newPassword = String(form.get('newPassword') ?? '');
    setError('');
    if (name.length < 2 || name.length > 200 || !currentPassword || currentPassword.length > 128 ||
      (passwordMode && (newPassword.length < 10 || newPassword.length > 128))) {
      setError(uk.account.profileValidationError);
      return;
    }
    if (passwordMode && newPassword !== String(form.get('confirmPassword') ?? '')) {
      setError(uk.account.passwordMismatch);
      return;
    }
    setSaving(true);
    try {
      await auth.updateProfile({ name, currentPassword, ...(passwordMode ? { newPassword } : {}) });
      setEditing(null);
      toast(passwordMode ? uk.account.passwordSaved : uk.account.profileSaved, 'success');
    } catch {
      setError(uk.account.profileSaveFailed);
    } finally { setSaving(false); }
  };
  return <section className="surface-card flex flex-wrap items-center justify-between gap-5 p-6 md:p-8" aria-labelledby="profile-settings-title">
    <div><h2 id="profile-settings-title" className="text-xl font-bold">{uk.account.profileSettings}</h2><p className="mt-2 text-sm text-muted">{uk.account.profileSettingsHint}</p></div>
    <div className="flex flex-wrap gap-3"><Button variant="secondary" onClick={() => { setError(''); setEditing('name'); }} aria-haspopup="dialog"><Pencil size={16} aria-hidden="true" />{uk.account.editName}</Button><Button variant="secondary" onClick={() => { setError(''); setEditing('password'); }} aria-haspopup="dialog"><KeyRound size={16} aria-hidden="true" />{uk.account.changePassword}</Button></div>
    <Modal open={editing !== null} onOpenChange={(open) => { if (!open) close(); }} title={passwordMode ? uk.account.changePassword : uk.account.editName} description={passwordMode ? uk.account.changePasswordHint : uk.account.editNameHint}>
      {editing && <form key={editing} className="space-y-4" noValidate onSubmit={(event) => void save(event)}>
        <fieldset className="space-y-4" disabled={saving}>
          {!passwordMode && <label className="grid gap-2"><span className="form-label">{uk.account.name}</span><input className="field" name="name" autoComplete="name" defaultValue={auth.profile?.name} required minLength={2} maxLength={200} /></label>}
          <label className="grid gap-2"><span className="form-label">{uk.account.currentPassword}</span><input className="field" name="currentPassword" type="password" autoComplete="current-password" required maxLength={128} /></label>
          {passwordMode && <><label className="grid gap-2"><span className="form-label">{uk.account.newPassword}</span><input className="field" name="newPassword" type="password" autoComplete="new-password" required minLength={10} maxLength={128} /><span className="text-xs text-muted">{uk.account.passwordHint}</span></label><label className="grid gap-2"><span className="form-label">{uk.account.confirmPassword}</span><input className="field" name="confirmPassword" type="password" autoComplete="new-password" required minLength={10} maxLength={128} /></label></>}
        </fieldset>
        {error && <p className="text-sm font-medium text-danger" role="alert">{error}</p>}
        <div className="flex flex-wrap gap-3 pt-2"><Button type="submit" loading={saving}>{passwordMode ? uk.account.changePassword : uk.account.saveProfile}</Button><Button type="button" variant="secondary" disabled={saving} onClick={close}>{uk.account.cancelEditing}</Button></div>
      </form>}
    </Modal>
  </section>;
}
