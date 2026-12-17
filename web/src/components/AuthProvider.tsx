import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { ApiError, getCurrentAccount, getCustomerId, loginAccount, logoutAccount, mergeAnonymousCart, mergeAnonymousWishlist, registerAccount, setCustomerId, updateAccountProfile, type AccountProfile } from '../api/client';
import { AuthContext } from './AuthContext';
import { uk } from '../i18n/uk';

type Props = { children: ReactNode };

export function AuthProvider({ children }: Props) {
  const queryClient = useQueryClient();
  const [profile, setProfile] = useState<AccountProfile | null>(null);
  const [loading, setLoading] = useState(true);
  const [cartMergeNotice, setCartMergeNotice] = useState<string | null>(null);

  const finishSignIn = useCallback(async (account: AccountProfile) => {
    const anonymousId = getCustomerId();
    if (anonymousId !== account.customerId) {
      try {
        await mergeAnonymousCart(anonymousId);
        setCartMergeNotice(null);
      } catch {
        setCartMergeNotice(uk.account.cartMergeFailed);
      }
      try { await mergeAnonymousWishlist(anonymousId); } catch { /* Keep wishlist available from its guest browser session if the merge request fails. */ }
    }
    setCustomerId(account.customerId);
    setProfile(account);
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['cart'] }),
      queryClient.invalidateQueries({ queryKey: ['wishlist'] }),
      queryClient.invalidateQueries({ queryKey: ['my-orders'] }),
    ]);
  }, [queryClient]);

  useEffect(() => {
    let active = true;
    getCurrentAccount().then(async (account) => {
      if (active) await finishSignIn(account);
    }).catch((error: unknown) => {
      if (active && (!(error instanceof ApiError) || error.status !== 401)) setCartMergeNotice(uk.account.sessionCheckFailed);
    }).finally(() => { if (active) setLoading(false); });
    return () => { active = false; };
  }, [finishSignIn]);

  const register = useCallback(async (input: { name: string; email: string; password: string }) => {
    await finishSignIn(await registerAccount(input));
  }, [finishSignIn]);
  const login = useCallback(async (input: { email: string; password: string }) => {
    await finishSignIn(await loginAccount(input));
  }, [finishSignIn]);
  const logout = useCallback(async () => {
    await logoutAccount();
    setProfile(null);
    setCartMergeNotice(null);
    setCustomerId(crypto.randomUUID());
    await Promise.all([queryClient.invalidateQueries({ queryKey: ['cart'] }), queryClient.invalidateQueries({ queryKey: ['wishlist'] })]);
  }, [queryClient]);

  const updateProfile = useCallback(async (input: { currentPassword: string; name: string; newPassword?: string }) => {
    setProfile(await updateAccountProfile(input));
  }, []);

  const value = useMemo(() => ({ profile, loading, cartMergeNotice, register, login, logout, updateProfile }), [profile, loading, cartMergeNotice, register, login, logout, updateProfile]);
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}
