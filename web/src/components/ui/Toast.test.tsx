import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { describe, expect, it } from 'vitest';
import { Button } from './Button';
import { ToastProvider } from './Toast';
import { useToast } from './ToastContext';

function ToastHarness() {
  const showToast = useToast();
  return <Button onClick={() => showToast('Налаштування збережено.', 'success')}>Показати</Button>;
}

function ToastActionHarness() {
  const showToast = useToast();
  return <Button onClick={() => showToast('Товар додано.', 'success', { label: 'До кошика', to: '/cart' })}>Додати товар</Button>;
}

describe('Toast', () => {
  it('announces and dismisses a notification', async () => {
    const user = userEvent.setup();
    render(<ToastProvider><ToastHarness /></ToastProvider>);
    await user.click(screen.getByRole('button', { name: 'Показати' }));
    expect(screen.getByRole('status')).toHaveTextContent('Налаштування збережено.');
    await user.click(screen.getByRole('button', { name: 'Закрити сповіщення' }));
    expect(screen.queryByText('Налаштування збережено.')).not.toBeInTheDocument();
  });

  it('renders a router link action in the notification', async () => {
    const user = userEvent.setup();
    render(<MemoryRouter><ToastProvider><ToastActionHarness /></ToastProvider></MemoryRouter>);
    await user.click(screen.getByRole('button', { name: 'Додати товар' }));
    expect(screen.getByRole('link', { name: 'До кошика' })).toHaveAttribute('href', '/cart');
  });
});
