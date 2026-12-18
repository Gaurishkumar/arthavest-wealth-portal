import type { TicketMessage } from '../api/types';
import { formatDateTime } from '../lib/format';

/** React escapes message text, so a message containing HTML is shown as text and never runs. */
export function Conversation({ messages, own }: { messages: TicketMessage[]; own: 'Customer' | 'Agent' }) {
  return (
    <ol className="conversation">
      {messages.map((m) => (
        <li key={m.id} className={`message ${m.author === own ? 'message-own' : ''} ${m.isInternal ? 'message-internal' : ''}`}>
          <header><strong>{m.authorName}</strong>{m.isInternal && <span>Internal note</span>}<time dateTime={m.sentAt}>{formatDateTime(m.sentAt)}</time></header>
          <p className="prewrap">{m.body}</p>
        </li>
      ))}
    </ol>
  );
}
