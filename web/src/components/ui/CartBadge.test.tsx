import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { CartBadge } from './CartBadge';

describe('CartBadge', () => {
  it('announces the number of cart items accessibly', () => {
    render(<CartBadge count={3} />);
    expect(screen.getByLabelText('Кошик: 3')).toHaveTextContent('3');
  });
});
