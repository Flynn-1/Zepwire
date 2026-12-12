import { useEffect, useRef, useState } from 'react';
import { Send, X } from 'lucide-react';

export interface ViewerChatMessage {
  /** 'me' = technician (right), 'them' = end user (left), 'system' = centered notice. */
  from: 'me' | 'them' | 'system';
  text: string;
  senderName?: string;
  time: string;
}

interface ViewerChatPanelProps {
  messages: ViewerChatMessage[];
  onSend: (text: string) => void;
  onClose: () => void;
}

/**
 * Slide-over chat panel for the remote-control session shell. Rendered by
 * RemoteControlView next to the viewer iframe; messages arrive from the
 * end user via the viewer engine's ChatReceived bridge.
 */
export default function ViewerChatPanel({ messages, onSend, onClose }: ViewerChatPanelProps) {
  const [input, setInput] = useState('');
  const endRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    endRef.current?.scrollIntoView({ behavior: 'smooth' });
  }, [messages]);

  const handleSend = () => {
    const text = input.trim();
    if (!text) return;
    onSend(text);
    setInput('');
  };

  return (
    <div
      className="absolute top-10 right-0 bottom-0 w-[340px] max-w-[85vw] flex flex-col border-l z-40 shadow-2xl"
      style={{ backgroundColor: '#0d1117', borderColor: '#1e293b', color: '#e2e8f0' }}
    >
      <div
        className="h-11 px-4 flex items-center justify-between border-b shrink-0"
        style={{ borderColor: '#1e293b' }}
      >
        <span className="text-xs font-semibold">Chat with user</span>
        <button
          type="button"
          onClick={onClose}
          className="text-slate-400 hover:text-white transition-colors cursor-pointer"
          title="Close chat"
        >
          <X size={15} />
        </button>
      </div>

      <div className="flex-1 overflow-y-auto px-3 py-3 space-y-2">
        {messages.length === 0 && (
          <p className="text-[11px] text-slate-500 text-center pt-6">
            No messages yet. Send a message to start chatting with the user.
          </p>
        )}
        {messages.map((msg, i) =>
          msg.from === 'system' ? (
            <div key={i} className="flex justify-center py-1">
              <span
                className="text-[10px] italic px-3 py-1 rounded-full border"
                style={{ borderColor: '#1e293b', color: '#94a3b8', backgroundColor: '#111827' }}
              >
                {msg.text}
              </span>
            </div>
          ) : (
            <div key={i} className={`flex flex-col ${msg.from === 'me' ? 'items-end' : 'items-start'}`}>
              {msg.from === 'them' && msg.senderName && (
                <span className="text-[10px] text-slate-400 mb-0.5 px-1">{msg.senderName}</span>
              )}
              <div
                className="max-w-[80%] px-3 py-2 rounded-2xl text-xs leading-snug break-words"
                style={
                  msg.from === 'me'
                    ? { backgroundColor: '#4f46e5', color: '#ffffff', borderBottomRightRadius: 4 }
                    : { backgroundColor: '#1e293b', color: '#e2e8f0', borderBottomLeftRadius: 4 }
                }
              >
                {msg.text}
              </div>
              <span className="text-[9px] text-slate-500 mt-0.5 px-1">{msg.time}</span>
            </div>
          ),
        )}
        <div ref={endRef} />
      </div>

      <div className="p-3 border-t shrink-0 flex items-center gap-2" style={{ borderColor: '#1e293b' }}>
        <input
          type="text"
          value={input}
          onChange={(e) => setInput(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === 'Enter') handleSend();
          }}
          placeholder="Type a message..."
          className="flex-1 min-w-0 px-3 py-2 rounded-lg text-xs outline-none border"
          style={{ backgroundColor: '#111827', borderColor: '#1e293b', color: '#e2e8f0' }}
        />
        <button
          type="button"
          onClick={handleSend}
          disabled={!input.trim()}
          className="p-2 rounded-lg text-white transition-opacity cursor-pointer disabled:opacity-40 disabled:cursor-default shrink-0"
          style={{ backgroundColor: '#4f46e5' }}
          title="Send message"
        >
          <Send size={14} />
        </button>
      </div>
    </div>
  );
}
