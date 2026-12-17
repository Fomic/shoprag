import { ErrorMessage } from './Feedback';
export function ErrorState({ message, onRetry }: { message?: string; onRetry?: () => void }) {
  return <ErrorMessage message={message} onRetry={onRetry} />;
}
