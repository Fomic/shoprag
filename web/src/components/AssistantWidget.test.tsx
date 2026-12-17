import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { AssistantHistory, AssistantMessage } from '../api/client';
import { uk } from '../i18n/uk';
import { loadAssistantGuestCache, saveAssistantGuestCache } from './assistantCache';
import { AssistantWidget } from './AssistantWidget';

const conversationId = '00000000-0000-4000-8000-000000000001';
const requestId = '00000000-0000-4000-8000-000000000002';
const productId = '00000000-0000-4000-8000-000000000003';
const question: AssistantMessage = {
  id: 'question', role: 'user', content: 'Яка ціна чашки?', createdAt: '2026-12-08T12:00:00Z', products: [],
};
const reply: AssistantMessage = {
  id: 'reply', role: 'assistant', content: 'Керамічна чашка коштує 329 грн.', createdAt: '2026-12-08T12:00:01Z',
  products: [{ productId, name: 'Керамічна чашка' }],
};
const empty: AssistantHistory = { conversationId: null, messages: [], isGuest: true };
const saved: AssistantHistory = { conversationId, messages: [question, reply], isGuest: true };
const json = (value: unknown) => new Response(JSON.stringify(value), { headers: { 'Content-Type': 'application/json' } });

function renderWidget(viewer?: string) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={queryClient}><MemoryRouter>
    <AssistantWidget viewer={viewer} />
  </MemoryRouter></QueryClientProvider>);
}

function openWidget() {
  fireEvent.click(screen.getByRole('button', { name: uk.assistant.open }));
}

async function sendQuestion() {
  fireEvent.change(screen.getByRole('textbox', { name: uk.assistant.placeholder }), { target: { value: question.content } });
  const send = screen.getByRole('button', { name: uk.assistant.send });
  await waitFor(() => expect(send).toBeEnabled());
  fireEvent.click(send);
}

afterEach(() => {
  localStorage.clear();
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
});

describe('AssistantWidget', () => {
  it('switches panel size without reloading the conversation or clearing the draft', async () => {
    const fetchMock = vi.fn(async () => json(saved));
    vi.stubGlobal('fetch', fetchMock);
    renderWidget();
    openWidget();

    const panel = screen.getByRole('dialog', { name: uk.assistant.title });
    await within(panel).findByText(reply.content);
    const draft = within(panel).getByRole('textbox', { name: uk.assistant.placeholder });
    fireEvent.change(draft, { target: { value: 'Яка різниця між ними?' } });
    fireEvent.click(within(panel).getByRole('button', { name: uk.assistant.expand }));
    expect(panel.parentElement).toHaveClass('assistant-widget-position--expanded');
    expect(draft).toHaveValue('Яка різниця між ними?');
    expect(within(panel).getByText(reply.content)).toBeInTheDocument();

    fireEvent.click(within(panel).getByRole('button', { name: uk.assistant.compact }));
    expect(panel.parentElement).not.toHaveClass('assistant-widget-position--expanded');
    expect(draft).toHaveValue('Яка різниця між ними?');
    expect(fetchMock).toHaveBeenCalledTimes(1);

    fireEvent.click(within(panel).getByRole('button', { name: uk.assistant.expand }));
    fireEvent.keyDown(window, { key: 'Escape' });
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: uk.assistant.open })).toHaveFocus();
  });

  it('saves and restores the conversation with product links and deletes it on confirmation', async () => {
    let history = empty;
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      if (url.endsWith('/ask')) {
        history = saved;
        return json({ conversationId, exchange: { question, reply } });
      }
      if (init?.method === 'POST') {
        history = { ...empty, conversationId };
        return json(history);
      }
      if (init?.method === 'DELETE') {
        history = empty;
        return new Response(null, { status: 204 });
      }
      return json(history);
    });
    vi.stubGlobal('fetch', fetchMock);
    vi.spyOn(crypto, 'randomUUID').mockReturnValue(requestId);

    const first = renderWidget();
    openWidget();
    await sendQuestion();
    expect(await screen.findByText(reply.content)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: uk.assistant.productLink + 'Керамічна чашка' }))
      .toHaveAttribute('href', '/product/' + productId);
    await waitFor(() => expect(loadAssistantGuestCache()?.messages).toHaveLength(2));
    expect(fetchMock).toHaveBeenCalledWith('http://localhost:5067/api/assistant/ask', expect.objectContaining({
      method: 'POST', body: JSON.stringify({ conversationId, requestId, userMessage: question.content }),
    }));

    first.unmount();
    fetchMock.mockClear();
    renderWidget();
    openWidget();
    expect(screen.getByText(reply.content)).toBeInTheDocument();
    const deleteButton = await screen.findByRole('button', { name: uk.assistant.deleteChat });
    expect(fetchMock.mock.calls.map(([url]) => url)).toEqual(['http://localhost:5067/api/assistant/conversation']);

    fireEvent.click(deleteButton);
    const confirmation = screen.getByRole('dialog', { name: uk.assistant.deleteChat });
    expect(screen.getByText(reply.content)).toBeInTheDocument();
    fireEvent.click(within(confirmation).getByRole('button', { name: uk.assistant.deleteChat }));
    await waitFor(() => expect(screen.queryByText(reply.content)).not.toBeInTheDocument());
    expect(loadAssistantGuestCache()).toBeUndefined();
    expect(fetchMock).toHaveBeenCalledWith('http://localhost:5067/api/assistant/conversation/' + conversationId,
      expect.objectContaining({ method: 'DELETE' }));
  });

  it('drops an answer that arrives after deleting the conversation', async () => {
    let finish!: (response: Response) => void;
    const pending = new Promise<Response>((resolve) => { finish = resolve; });
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      if (url.endsWith('/ask')) return pending;
      if (init?.method === 'DELETE') return new Response(null, { status: 204 });
      return json({ ...empty, conversationId });
    });
    vi.stubGlobal('fetch', fetchMock);
    vi.spyOn(crypto, 'randomUUID').mockReturnValue(requestId);

    renderWidget();
    openWidget();
    await sendQuestion();
    await waitFor(() => expect(fetchMock.mock.calls.some(([url]) => url.endsWith('/ask'))).toBe(true));
    fireEvent.click(screen.getByRole('button', { name: uk.assistant.deleteChat }));
    fireEvent.click(within(screen.getByRole('dialog', { name: uk.assistant.deleteChat }))
      .getByRole('button', { name: uk.assistant.deleteChat }));
    await screen.findByText(uk.assistant.greeting);

    await act(async () => finish(json({ conversationId, exchange: { question, reply } })));
    expect(screen.queryByText(reply.content)).not.toBeInTheDocument();
    expect(loadAssistantGuestCache()).toBeUndefined();
  });

  it('restores account history separately from the browser guest cache', async () => {
    saveAssistantGuestCache(saved);
    const accountReply = { ...reply, content: 'Відповідь з акаунта' };
    vi.stubGlobal('fetch', vi.fn(async () => json({
      ...saved, conversationId: 'account-conversation', isGuest: false, messages: [accountReply],
    })));
    renderWidget('customer-account');
    openWidget();
    expect(await screen.findByText(accountReply.content)).toBeInTheDocument();
    expect(screen.queryByText(reply.content)).not.toBeInTheDocument();
    expect(loadAssistantGuestCache()).toEqual(saved);
  });
});
