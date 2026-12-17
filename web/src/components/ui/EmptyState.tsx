import type { ReactNode } from 'react';
import { EmptyState as FeedbackEmptyState } from './Feedback';
export function EmptyState({ title, description, action }: { title: string; description?: string; action?: ReactNode }) {
  return <FeedbackEmptyState title={title} description={description} action={action} />;
}
