import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { AccountPage } from './AccountPage';
import { uk } from '../i18n/uk';

const mocks = vi.hoisted(() => ({ updateProfile: vi.fn(), toast: vi.fn() }));
vi.mock('../api/hooks', () => ({ useMyOrders: () => ({ isPending: false, isError: false, data: { items: [] } }) }));
vi.mock('../components/AuthContext', () => ({ useAuth: () => ({ profile: { name: 'Олена', email: 'olena@example.test', customerId: 'customer' }, loading: false, cartMergeNotice: null, updateProfile: mocks.updateProfile }) }));
vi.mock('../components/ui/ToastContext', () => ({ useToast: () => mocks.toast }));
beforeEach(() => { mocks.updateProfile.mockReset().mockResolvedValue(undefined); mocks.toast.mockClear(); });
const openPage = () => render(<MemoryRouter><AccountPage /></MemoryRouter>);

describe('account settings dialogs', () => {
  it('hides the form until requested and clears password fields on cancel', async () => {
    const user = userEvent.setup();
    openPage();
    expect(screen.queryByLabelText(uk.account.currentPassword)).not.toBeInTheDocument();
    const trigger = screen.getByRole('button', { name: uk.account.changePassword });
    await user.click(trigger);
    await user.type(screen.getByLabelText(uk.account.currentPassword), 'temporary-password');
    await user.click(screen.getByRole('button', { name: uk.account.cancelEditing }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(trigger).toHaveFocus();
    await user.click(trigger);
    expect(screen.getByLabelText(uk.account.currentPassword)).toHaveValue('');
    expect(mocks.updateProfile).not.toHaveBeenCalled();
  });

  it('checks confirmation and closes the dialog only after a successful save', async () => {
    const user = userEvent.setup();
    openPage();
    await user.click(screen.getByRole('button', { name: uk.account.changePassword }));
    const dialog = screen.getByRole('dialog');
    await user.type(within(dialog).getByLabelText(uk.account.currentPassword), 'current-password');
    await user.type(within(dialog).getByLabelText(/^Новий пароль/), 'new-password-123');
    const confirmation = within(dialog).getByLabelText(uk.account.confirmPassword);
    await user.type(confirmation, 'another-password');
    const submit = within(dialog).getByRole('button', { name: uk.account.changePassword });
    await user.click(submit);
    expect(screen.getByRole('alert')).toHaveTextContent(uk.account.passwordMismatch);
    expect(mocks.updateProfile).not.toHaveBeenCalled();
    await user.clear(confirmation);
    await user.type(confirmation, 'new-password-123');
    mocks.updateProfile.mockRejectedValueOnce(new Error('Wrong current password'));
    await user.click(submit);
    expect(await screen.findByRole('alert')).toHaveTextContent(uk.account.profileSaveFailed);
    expect(screen.getByRole('dialog')).toBeInTheDocument();
    await user.click(submit);
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(mocks.updateProfile).toHaveBeenLastCalledWith({ name: 'Олена', currentPassword: 'current-password', newPassword: 'new-password-123' });
    expect(mocks.toast).toHaveBeenCalledWith(uk.account.passwordSaved, 'success');
  });
});
