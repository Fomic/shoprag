import { useState } from 'react';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { Button } from './Button';
import { Modal } from './Dialog';
import { uk } from '../../i18n/uk';

function ModalHarness() {
  const [open, setOpen] = useState(false);
  return <><Button onClick={() => setOpen(true)}>Відкрити</Button><Modal open={open} onOpenChange={setOpen} title={uk.styleguide.dialogTitle}><button type="button">Перша дія</button><button type="button">Остання дія</button></Modal></>;
}

describe('Modal', () => {
  it('traps keyboard focus and closes with Escape', async () => {
    const user = userEvent.setup();
    render(<ModalHarness />);
    await user.click(screen.getByRole('button', { name: 'Відкрити' }));
    const closeButton = screen.getByRole('button', { name: uk.ui.close });
    const lastAction = screen.getByRole('button', { name: 'Остання дія' });
    await waitFor(() => expect(closeButton).toHaveFocus());
    lastAction.focus();
    await user.tab();
    expect(closeButton).toHaveFocus();
    await user.keyboard('{Escape}');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole('button', { name: 'Відкрити' })).toHaveFocus());
  });
});
