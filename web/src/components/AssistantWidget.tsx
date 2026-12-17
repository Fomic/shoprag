import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Maximize2, Minimize2, Send, Sparkles, Trash2, X } from 'lucide-react';
import { ApiError, askAssistant, deleteAssistantConversation, getAssistantHistory, openAssistantConversation, type AssistantHistory } from '../api/client';
import { uk } from '../i18n/uk';
import { assistantDeletionEventKey, loadAssistantGuestCache, notifyAssistantDeletion, recentMessageLimit, saveAssistantGuestCache } from './assistantCache';
import { Modal } from './ui/Dialog';
import { IconButton } from './ui/IconButton';

type Draft = { id: string; text: string };

export function AssistantWidget({ viewer = 'guest' }: { viewer?: string }) {
  const [isOpen, setIsOpen] = useState(false);
  const [isExpanded, setIsExpanded] = useState(false);
  const [input, setInput] = useState('');
  const [draft, setDraft] = useState<Draft | null>(null);
  const [asking, setAsking] = useState(false);
  const [sendError, setSendError] = useState('');
  const [deleteOpen, setDeleteOpen] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const [deleteError, setDeleteError] = useState(false);
  const activeAsk = useRef<AbortController | null>(null);
  const messageList = useRef<HTMLDivElement>(null);
  const panel = useRef<HTMLElement>(null);
  const launcher = useRef<HTMLButtonElement>(null);
  const wasOpen = useRef(false);
  const queryClient = useQueryClient();
  const queryKey = ['assistant-history', viewer] as const;
  const isGuest = viewer === 'guest';

  const history = useQuery({
    queryKey,
    queryFn: async ({ signal }) => {
      const chat = await getAssistantHistory(signal);
      if (chat.isGuest !== isGuest) throw new Error('Assistant session changed');
      return chat;
    },
    enabled: isOpen,
    initialData: isGuest ? loadAssistantGuestCache : undefined,
    initialDataUpdatedAt: 0,
    retry: false,
    staleTime: 30_000,
  });

  useEffect(() => {
    return () => {
      activeAsk.current?.abort();
      activeAsk.current = null;
      if (viewer !== 'guest') queryClient.removeQueries({ queryKey: ['assistant-history', viewer], exact: true });
    };
  }, [queryClient, viewer]);

  useEffect(() => {
    if (isGuest && history.isFetched && history.isSuccess) saveAssistantGuestCache(history.data);
  }, [history.data, history.isFetched, history.isSuccess, isGuest]);

  useEffect(() => {
    const syncDeletion = (event: StorageEvent) => {
      const key = ['assistant-history', viewer] as const;
      if (event.key !== assistantDeletionEventKey || !event.newValue ||
          queryClient.getQueryData<AssistantHistory>(key)?.conversationId !== event.newValue) return;
      activeAsk.current?.abort();
      activeAsk.current = null;
      setAsking(false);
      setDraft(null);
      setSendError('');
      queryClient.setQueryData<AssistantHistory>(key, { conversationId: null, messages: [], isGuest });
      void queryClient.invalidateQueries({ queryKey: key, exact: true });
    };
    window.addEventListener('storage', syncDeletion);
    return () => window.removeEventListener('storage', syncDeletion);
  }, [isGuest, queryClient, viewer]);

  useEffect(() => {
    if (!isOpen || deleteOpen) return;
    const closeOnEscape = (event: KeyboardEvent) => {
      if (event.key === 'Escape') setIsOpen(false);
    };
    window.addEventListener('keydown', closeOnEscape);
    return () => window.removeEventListener('keydown', closeOnEscape);
  }, [deleteOpen, isOpen]);

  useEffect(() => {
    if (messageList.current) messageList.current.scrollTop = messageList.current.scrollHeight;
  }, [asking, draft, history.data, isOpen]);

  useEffect(() => {
    if (isOpen) panel.current?.focus({ preventScroll: true });
    else if (wasOpen.current) launcher.current?.focus({ preventScroll: true });
    wasOpen.current = isOpen;
  }, [isOpen]);

  const ready = history.isFetched && history.isSuccess;
  const messages = history.data?.messages ?? [];
  const chatId = history.data?.conversationId;

  async function send(question: Draft) {
    if (activeAsk.current || deleting || !ready) return;
    const request = new AbortController();
    activeAsk.current = request;
    setDraft(question);
    setAsking(true);
    setSendError('');
    try {
      await queryClient.cancelQueries({ queryKey, exact: true });
      let current = queryClient.getQueryData<AssistantHistory>(queryKey);
      if (!current?.conversationId) {
        current = await openAssistantConversation(request.signal);
        if (activeAsk.current !== request) return;
        if (!current.conversationId || current.isGuest !== isGuest) throw new Error('Assistant session changed');
        queryClient.setQueryData(queryKey, current);
      }

      const { exchange } = await askAssistant({
        conversationId: current.conversationId,
        requestId: question.id,
        userMessage: question.text,
      }, request.signal);
      if (activeAsk.current !== request) return;

      queryClient.setQueryData<AssistantHistory>(queryKey, (stored) => {
        if (!stored || stored.conversationId !== current.conversationId) return stored;
        const ids = new Set(stored.messages.map((message) => message.id));
        const newMessages = [exchange.question, exchange.reply].filter((message) => !ids.has(message.id));
        return { ...stored, messages: [...stored.messages, ...newMessages].slice(-recentMessageLimit) };
      });
      setDraft(null);
    } catch (error) {
      if (activeAsk.current !== request) return;
      if (error instanceof ApiError && (error.status === 404 || error.status === 401)) {
        setSendError(uk.assistant.chatChanged);
        await history.refetch();
      } else if (error instanceof ApiError && error.status === 429) {
        setSendError(uk.assistant.serviceBusy);
      } else {
        setSendError(error instanceof ApiError && error.status === 409 ? uk.assistant.chatBusy : uk.assistant.error);
      }
    } finally {
      if (activeAsk.current === request) {
        activeAsk.current = null;
        setAsking(false);
      }
    }
  }

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const text = input.trim();
    if (!text || !ready || asking || deleting) return;
    setInput('');
    void send({ id: crypto.randomUUID(), text });
  }

  async function removeChat() {
    if (!chatId || deleting) return;
    setDeleting(true);
    setDeleteError(false);
    try {
      await deleteAssistantConversation(chatId);
      activeAsk.current?.abort();
      activeAsk.current = null;
      await queryClient.cancelQueries({ queryKey, exact: true });
      queryClient.setQueryData<AssistantHistory>(queryKey, { conversationId: null, messages: [], isGuest });
      if (isGuest) saveAssistantGuestCache({ conversationId: null, messages: [], isGuest });
      notifyAssistantDeletion(chatId);
      setAsking(false);
      setDraft(null);
      setInput('');
      setSendError('');
      setDeleteOpen(false);
    } catch {
      setDeleteError(true);
    } finally {
      setDeleting(false);
    }
  }

  const canSend = ready && !asking && !deleting;
  const isDocked = isOpen && isExpanded;
  const resizeLabel = isExpanded ? uk.assistant.compact : uk.assistant.expand;

  return <div className={`assistant-widget-position${isDocked ? ' assistant-widget-position--expanded' : ''}`}>
    {isOpen && <section ref={panel} id="assistant-panel" aria-labelledby="assistant-panel-title" aria-modal="false" className="assistant-panel" role="dialog" tabIndex={-1}>
      <div className="flex shrink-0 items-center justify-between gap-3 border-b border-border-soft px-4 py-3">
        <h2 id="assistant-panel-title" className="font-semibold">{uk.assistant.title}</h2>
        <div className="flex shrink-0 items-center gap-1">
          {chatId && ready && <IconButton label={uk.assistant.deleteChat} title={uk.assistant.deleteChat}
            onClick={() => { setDeleteError(false); setDeleteOpen(true); }}><Trash2 aria-hidden="true" size={18} /></IconButton>}
          <IconButton label={resizeLabel} title={resizeLabel} onClick={() => setIsExpanded((expanded) => !expanded)}>
            {isExpanded ? <Minimize2 aria-hidden="true" size={18} /> : <Maximize2 aria-hidden="true" size={18} />}
          </IconButton>
          <IconButton label={uk.assistant.close} title={uk.assistant.close} onClick={() => setIsOpen(false)}><X aria-hidden="true" size={20} /></IconButton>
        </div>
      </div>

      <div ref={messageList} className="min-h-0 flex-1 space-y-3 overflow-y-auto p-4" aria-live="polite" role="log">
        {messages.length === 0 && !draft && (ready
          ? <p className="assistant-message assistant-message-incoming rounded-2xl rounded-tl-sm bg-slate-100 p-3 text-sm leading-6 text-slate-700">{uk.assistant.greeting}</p>
          : history.isPending && <p className="text-sm text-muted" role="status">{uk.common.loading}</p>)}
        {messages.map((message) => <article key={message.id}
          className={'assistant-message rounded-2xl p-3 text-sm leading-6 ' + (message.role === 'user' ? 'assistant-message-outgoing rounded-tr-sm bg-teal-800 text-white' : 'assistant-message-incoming rounded-tl-sm bg-slate-100 text-slate-800')}>
          <p className="whitespace-pre-wrap break-words">{message.content}</p>
          {message.products.length > 0 && <ul aria-label={uk.assistant.references} className="mt-2 space-y-1 border-t border-border-soft pt-2">
            {message.products.map((product) => <li key={product.productId}>
              <Link className="focus-ring rounded text-sm font-semibold text-brand-strong underline underline-offset-2" to={'/product/' + product.productId}>
                {uk.assistant.productLink}{product.name}
              </Link>
            </li>)}
          </ul>}
        </article>)}
        {draft && <article className="assistant-message assistant-message-outgoing rounded-2xl rounded-tr-sm bg-teal-800 p-3 text-sm leading-6 text-white">
          <p className="whitespace-pre-wrap break-words">{draft.text}</p>
        </article>}
        {asking && <p className="assistant-message assistant-message-incoming rounded-2xl rounded-tl-sm bg-slate-100 p-3 text-sm text-slate-600" role="status">{uk.assistant.thinking}</p>}
        {history.isError && <div className="rounded-xl bg-danger-soft p-3 text-sm text-danger" role="alert">
          <p>{uk.assistant.historyError}</p>
          <button type="button" className="mt-2 font-semibold underline underline-offset-2" onClick={() => void history.refetch()}>{uk.common.retry}</button>
        </div>}
        {sendError && draft && <div className="rounded-xl bg-danger-soft p-3 text-sm text-danger" role="alert">
          <p>{sendError}</p><button type="button" className="mt-2 font-semibold underline underline-offset-2" disabled={!canSend}
            onClick={() => void send(draft)}>{uk.common.retry}</button>
        </div>}
      </div>

      <form className="shrink-0 border-t border-border-soft p-3" onSubmit={submit}>
        <label className="sr-only" htmlFor="assistant-message">{uk.assistant.placeholder}</label>
        <textarea id="assistant-message" className="field min-h-20 resize-y text-sm" maxLength={4000} value={input}
          placeholder={uk.assistant.placeholder} onChange={(event) => setInput(event.target.value)} onKeyDown={(event) => {
            if (event.key === 'Enter' && !event.shiftKey && !event.nativeEvent.isComposing) {
              event.preventDefault();
              event.currentTarget.form?.requestSubmit();
            }
          }} />
        <button className="button-primary mt-2 w-full" type="submit" disabled={!input.trim() || !canSend}>
          <Send aria-hidden="true" size={18} />{uk.assistant.send}
        </button>
      </form>
    </section>}

    <Modal open={deleteOpen} onOpenChange={(open) => { if (!deleting) setDeleteOpen(open); }}
      title={uk.assistant.deleteChat} description={uk.assistant.deleteDescription}>
      {deleteError && <p className="mb-4 text-sm text-danger" role="alert">{uk.assistant.deleteError}</p>}
      <div className="flex flex-wrap justify-end gap-2">
        <button type="button" className="button-secondary" disabled={deleting} onClick={() => setDeleteOpen(false)}>{uk.assistant.cancelDelete}</button>
        <button type="button" className="button-primary" disabled={deleting} onClick={() => void removeChat()}>
          {deleting ? uk.assistant.deleting : uk.assistant.deleteChat}
        </button>
      </div>
    </Modal>

    {!isDocked && <button ref={launcher} type="button" className="button-primary ml-auto min-h-14 rounded-full px-5 shadow-panel" onClick={() => setIsOpen((open) => !open)} aria-expanded={isOpen} aria-controls={isOpen ? 'assistant-panel' : undefined} aria-label={isOpen ? uk.assistant.close : uk.assistant.open}>
      <Sparkles aria-hidden="true" size={18} /><span>{uk.assistant.title}</span>
    </button>}
  </div>;
}
