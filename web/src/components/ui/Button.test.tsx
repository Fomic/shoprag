import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { Button } from './Button';

describe('Button', () => {
  it('renders its label and variant class', () => {
    render(<Button variant="secondary">Зберегти</Button>);
    expect(screen.getByRole('button', { name: 'Зберегти' })).toHaveClass('ui-button-secondary');
  });

  it('disables while loading and announces busy state', () => {
    render(<Button loading>Надсилаємо</Button>);
    expect(screen.getByRole('button', { name: 'Надсилаємо' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Надсилаємо' })).toHaveAttribute('aria-busy', 'true');
  });
});
