import { createContext, useContext } from 'react';
import type { Theme } from './ThemeProvider';

export type ThemeContextValue = { theme: Theme; toggleTheme: () => void };
export const ThemeContext = createContext<ThemeContextValue | null>(null);

export function useTheme() {
  const value = useContext(ThemeContext);
  if (!value) throw new Error('useTheme must be used inside ThemeProvider.');
  return value;
}
