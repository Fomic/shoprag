import { Fragment } from 'react';

// Render the small text/markdown subset used by the assistant. React escapes all content.
export function AssistantAnswerText({ text }: { text: string }) {
  const inline = (value: string) => value.split(/(\*\*[^*]+\*\*)/g).map((part, index) =>
    part.startsWith('**') && part.endsWith('**') ? <strong key={index}>{part.slice(2, -2)}</strong> : <Fragment key={index}>{part}</Fragment>);
  return <div className="space-y-4 break-words leading-7">{text.split(/\n\s*\n/).filter(Boolean).map((block, index) => {
    const lines = block.trim().split('\n');
    if (lines.every((line) => /^\s*[-*•]\s+/.test(line)))
      return <ul key={index} className="list-disc space-y-2 pl-5">{lines.map((line, lineIndex) => <li key={lineIndex}>{inline(line.replace(/^\s*[-*•]\s+/, ''))}</li>)}</ul>;
    return <p key={index} className="whitespace-pre-wrap">{inline(block.replace(/^#{1,6}\s+/gm, ''))}</p>;
  })}</div>;
}
