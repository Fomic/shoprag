import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { PriceTag } from './PriceTag';

describe('PriceTag', () => {
  it('formats amounts as Ukrainian hryvnia', () => {
    const formatted = new Intl.NumberFormat('uk-UA', { style: 'currency', currency: 'UAH' }).format(1250.5);
    render(<PriceTag price={1250.5} />);
    expect(screen.getByText((text) => text.replaceAll('\u00a0', ' ') === formatted.replaceAll('\u00a0', ' '))).toBeInTheDocument();
  });
});
