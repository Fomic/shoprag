import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { uk } from '../i18n/uk';
import { CheckoutForm } from './CheckoutForm';

describe('CheckoutForm', () => {
  it('shows Ukrainian validation messages for an empty submission', async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn();
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(<QueryClientProvider client={client}><CheckoutForm onSubmit={onSubmit} submitting={false} /></QueryClientProvider>);
    await user.click(screen.getByRole('button', { name: uk.checkout.submit }));
    expect(await screen.findByText(uk.validation.nameRequired)).toBeInTheDocument();
    expect(screen.getByText(uk.validation.emailInvalid)).toBeInTheDocument();
    expect(onSubmit).not.toHaveBeenCalled();
  });
});
