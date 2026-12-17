import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError, getAssistantProvider, setAssistantProvider, type AssistantProvider } from '../api/client';
import { Button } from '../components/ui/Button';
import { ErrorMessage, InlineSkeleton } from '../components/ui/Feedback';
import { uk } from '../i18n/uk';

export function AdminAssistantPanel({ apiKey, sessionVersion }: { apiKey: string; sessionVersion: number }) {
  const cache = useQueryClient();
  const queryKey = ['admin-assistant-provider', sessionVersion];
  const current = useQuery({
    queryKey,
    queryFn: ({ signal }) => getAssistantProvider(apiKey, signal),
    retry: false,
  });
  const change = useMutation({
    mutationFn: (provider: AssistantProvider) => setAssistantProvider(apiKey, provider),
    onMutate: () => cache.cancelQueries({ queryKey }),
    onSuccess: (status) => cache.setQueryData(queryKey, status),
  });

  if (current.isPending) return <InlineSkeleton />;
  if (current.isError) {
    const unavailable = current.error instanceof ApiError && current.error.status === 404;
    return <ErrorMessage message={unavailable ? uk.admin.assistantTestingUnavailable : uk.admin.assistantProviderLoadFailed}
      onRetry={unavailable ? undefined : () => void current.refetch()} />;
  }

  const status = current.data;
  const providers = [
    { value: 'Ollama', label: uk.admin.ollamaProvider, enabled: true },
    { value: 'Gemini', label: uk.admin.geminiProvider, enabled: status.canUseGemini },
  ] as const;

  return <section className="surface-card space-y-3 p-5" aria-labelledby="admin-assistant-provider">
    <h2 id="admin-assistant-provider" className="text-lg font-bold">{uk.admin.assistantProvider}</h2>
    <div className="flex flex-wrap gap-2" role="group" aria-labelledby="admin-assistant-provider">
      {providers.map(({ value, label, enabled }) => <Button key={value} type="button"
        variant={status.provider === value ? 'primary' : 'secondary'}
        aria-pressed={status.provider === value}
        disabled={!enabled || change.isPending}
        loading={change.isPending && change.variables === value}
        onClick={() => { if (status.provider !== value) change.mutate(value); }}>
        {label}
      </Button>)}
    </div>
    <p className="text-sm text-muted">{uk.admin.assistantSwitchScope}</p>
    {!status.canUseGemini && <p className="text-sm text-muted">{uk.admin.assistantGeminiKeyMissing}</p>}
    {change.isError && <p className="text-sm text-danger" role="alert">{uk.admin.assistantProviderSaveFailed}</p>}
  </section>;
}
