import { useMutation } from '@tanstack/react-query';
import { RefreshCw } from 'lucide-react';
import { useState } from 'react';
import { api } from '../../api/client';
import type { ReplyTone, TicketAnalysis } from '../../api/types';
import { Guilloche } from '../../components/Guilloche';
import { useToast } from '../../components/Toast';
import { Button, Loading, SentimentBadge } from '../../components/ui';
import { timeAgo } from '../../lib/format';

const tones: ReplyTone[] = ['Professional', 'Empathetic', 'Concise'];

export function AssistantPanel({ ticketId, analysis: a, isStale, onAnalysed, onUseReply }: {
  ticketId: string;
  analysis: TicketAnalysis | null;
  isStale: boolean;
  onAnalysed: (analysis: TicketAnalysis) => void;
  onUseReply?: (analysis: TicketAnalysis) => void;
}) {
  const toast = useToast();
  const [picked, setTone] = useState<ReplyTone | null>(null);
  // While a new tone is being written show that tone as selected, otherwise the tone of the text on screen.
  const run = useMutation({
    mutationFn: (v: { tone: ReplyTone; regenerate: boolean }) => api.post<TicketAnalysis>(`/support/tickets/${ticketId}/analysis`, v),
    onSuccess: onAnalysed,
    onError: toast.error,
  });
  const tone = (run.isPending ? picked : a?.tone) ?? a?.tone ?? 'Professional';
  const changeTone = (next: ReplyTone) => { setTone(next); run.mutate({ tone: next, regenerate: false }); };

  return (
    <aside className="assistant" aria-label="Assistant">
      <div className="assistant-head">
        <Guilloche pattern="MutualFund" strokeWidth={0.6} />
        <h2>Assistant</h2>
        <p>{a ? `${a.provider}, ${timeAgo(a.createdAt)}` : 'Summary, sentiment, reply and next actions'}</p>
      </div>
      <div className="assistant-body">
        {a?.isFallback && <p className="notice notice-warn small">The AI service did not answer. This is the simpler local analysis. Try again for a better one.</p>}
        {isStale && <p className="notice small">The conversation has moved on since this analysis.</p>}
        {run.isPending && <Loading rows={3} />}
        {!run.isPending && a && (
          <>
            <section>
              <h3>Summary</h3>
              <p>{a.summary}</p>
              {a.keyPoints.length > 0 && <ul className="points">{a.keyPoints.map((k) => <li key={k}>{k}</li>)}</ul>}
            </section>
            <section>
              <div className="row between"><h3 style={{ margin: 0 }}>Sentiment</h3><SentimentBadge sentiment={a.sentiment} /></div>
              <div className="meter" role="img" aria-label={`Score ${a.sentimentScore} on a scale from -1 to 1`}><span style={{ left: `${(a.sentimentScore + 1) * 50}%` }} /></div>
              <p className="small muted">{a.sentimentReason}</p>
            </section>
            <section>
              <h3>Next best actions</h3>
              <ol className="actions-list">{a.nextActions.map((x) => <li key={x.type}><strong>{x.title}</strong><small>{x.reason}</small></li>)}</ol>
            </section>
            <section className="stack" style={{ gap: 10 }}>
              <h3 style={{ margin: 0 }}>Suggested reply</h3>
              <div className="segmented" role="group" aria-label="Tone" style={{ justifySelf: 'start' }}>
                {tones.map((x) => <button key={x} type="button" aria-pressed={x === tone} onClick={() => changeTone(x)}>{x}</button>)}
              </div>
              <div className="draft" tabIndex={0} aria-label="Suggested reply text">{a.suggestedResponse}</div>
              {onUseReply && <div><Button variant="secondary" small onClick={() => onUseReply(a)}>Use this reply</Button></div>}
            </section>
          </>
        )}
        {!run.isPending && (
          <Button variant={a ? 'quiet' : 'primary'} onClick={() => run.mutate({ tone, regenerate: !!a && !isStale })}>
            <RefreshCw size={16} aria-hidden="true" />{a ? 'Analyse again' : 'Analyse ticket'}
          </Button>
        )}
      </div>
    </aside>
  );
}
