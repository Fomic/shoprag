import type { AssistantHistory, AssistantMessage } from '../api/client';

const assistantGuestCacheKey = 'shoprag.assistant.guest.v1';
export const assistantDeletionEventKey = 'shoprag.assistant.deleted';
export const recentMessageLimit = 20;
const maxAge = 7 * 24 * 60 * 60 * 1000;
const maxLength = 100_000;

function isMessage(value: unknown): value is AssistantMessage {
  if (typeof value !== 'object' || value === null) return false;
  const msg = value as Partial<AssistantMessage>;
  return typeof msg.id === 'string' && (msg.role === 'assistant' || msg.role === 'user') &&
    typeof msg.content === 'string' && typeof msg.createdAt === 'string' && Array.isArray(msg.products) &&
    msg.products.every((product) => product && typeof product.productId === 'string' && typeof product.name === 'string');
}

export function loadAssistantGuestCache(): AssistantHistory | undefined {
  try {
    const raw = localStorage.getItem(assistantGuestCacheKey);
    if (!raw || raw.length > maxLength) return undefined;
    const value = JSON.parse(raw) as { expiresAt?: number; conversationId?: string; messages?: unknown[] } | null;
    if (value && typeof value.expiresAt === 'number' && value.expiresAt > Date.now() &&
      typeof value.conversationId === 'string' && Array.isArray(value.messages) &&
      value.messages.length <= recentMessageLimit && value.messages.every(isMessage)) {
      return { conversationId: value.conversationId, messages: value.messages, isGuest: true };
    }
    localStorage.removeItem(assistantGuestCacheKey);
  } catch {
    // History can still be loaded from the server when storage is disabled.
  }
}

export function saveAssistantGuestCache(history: AssistantHistory): void {
  if (!history.isGuest) return;
  try {
    if (!history.conversationId || history.messages.length === 0) {
      localStorage.removeItem(assistantGuestCacheKey);
      return;
    }

    const messages = history.messages.slice(-recentMessageLimit);
    const cache = { conversationId: history.conversationId, expiresAt: Date.now() + maxAge, messages };
    let serialized = JSON.stringify(cache);
    while (serialized.length > maxLength && messages.length > 0) {
      messages.splice(0, 2);
      serialized = JSON.stringify(cache);
    }
    if (messages.length) localStorage.setItem(assistantGuestCacheKey, serialized);
    else localStorage.removeItem(assistantGuestCacheKey);
  } catch {
    // Storage failures do not affect the active conversation.
  }
}

export function notifyAssistantDeletion(conversationId: string): void {
  try {
    localStorage.setItem(assistantDeletionEventKey, conversationId);
    localStorage.removeItem(assistantDeletionEventKey);
  } catch {
    // Other tabs will reconcile with the server when they next fetch history.
  }
}
