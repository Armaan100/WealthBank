import { useEffect, useState } from 'react'
import aiAssistantService from '../../api/aiAssistantService'

const SENTIMENT_STYLES = {
  Positive: 'bg-green-100 text-green-700',
  Neutral: 'bg-gray-100 text-gray-600',
  Negative: 'bg-amber-100 text-amber-700',
  VeryNegative: 'bg-red-100 text-red-700',
}

const URGENCY_STYLES = {
  Low: 'bg-gray-100 text-gray-600',
  Medium: 'bg-amber-100 text-amber-700',
  High: 'bg-orange-100 text-orange-700',
  Urgent: 'bg-red-100 text-red-700',
}

// AI-04's fixed catalog. Only actions with a WIRED one-click handler below
// actually run anything - every one of them calls an already-existing,
// already-authorized ticket endpoint (ticketsService), so the AI itself
// never gets a privileged write path. The rest are suggestion-only here
// because this app doesn't have a matching feature yet (callback tasks,
// help-article links, officer-escalation flagging) - AI-04 only promises
// "some actions can be run with one click," not all of them.
const ONE_CLICK_ACTIONS = new Set(['EscalateToSupervisor', 'ResolveTicket', 'SendStatusUpdate'])

const ACTION_LABELS = {
  RequestDocument: 'Request document',
  EscalateToOfficer: 'Escalate to officer',
  EscalateToSupervisor: 'Escalate to supervisor (set Urgent)',
  SendStatusUpdate: 'Insert status update into reply',
  OfferCallback: 'Offer a callback',
  ShareHelpArticle: 'Share a help article',
  ResolveTicket: 'Resolve ticket',
  ApologizeAndCompensate: 'Apologize + goodwill gesture',
}

const FeedbackButtons = ({ ticketId, insightId }) => {
  const [sent, setSent] = useState(null)

  const send = async (isHelpful) => {
    setSent(isHelpful)
    try {
      await aiAssistantService.submitFeedback(ticketId, insightId, isHelpful)
    } catch {
      setSent(null)
    }
  }

  if (sent !== null) {
    return <span className="text-xs text-gray-400">Thanks for the feedback.</span>
  }

  return (
    <div className="flex items-center gap-2 text-xs text-gray-400">
      <span>Helpful?</span>
      <button type="button" onClick={() => send(true)} className="hover:text-green-600" aria-label="Helpful">
        👍
      </button>
      <button type="button" onClick={() => send(false)} className="hover:text-red-600" aria-label="Not helpful">
        👎
      </button>
    </div>
  )
}

// AI-01..04/06/07/08: the agent-facing AI side panel. Never auto-sends
// anything (BR-09) - a draft reply only ever lands in the agent's own
// reply box via onUseDraft, for them to edit and send themselves.
const AiAssistantPanel = ({ ticketId, applicationStatusLine, onUseDraft, onEscalate, onResolve }) => {
  const [insights, setInsights] = useState(null)
  const [insightsError, setInsightsError] = useState('')
  const [loadingInsights, setLoadingInsights] = useState(true)

  const [tone, setTone] = useState('Empathetic')
  const [reply, setReply] = useState(null)
  const [replyError, setReplyError] = useState('')
  const [loadingReply, setLoadingReply] = useState(false)

  const loadInsights = async (refresh = false) => {
    setLoadingInsights(true)
    setInsightsError('')
    try {
      const { data } = await aiAssistantService.getInsights(ticketId, refresh)
      setInsights(data)
    } catch {
      setInsights(null)
      setInsightsError('AI unavailable right now. You can keep working normally.')
    } finally {
      setLoadingInsights(false)
    }
  }

  useEffect(() => {
    loadInsights()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [ticketId])

  const generateReply = async () => {
    setLoadingReply(true)
    setReplyError('')
    setReply(null)
    try {
      const { data } = await aiAssistantService.getSuggestedReply(ticketId, tone)
      setReply(data)
    } catch {
      setReplyError('AI unavailable right now. You can keep working normally.')
    } finally {
      setLoadingReply(false)
    }
  }

  const runAction = (type) => {
    if (type === 'EscalateToSupervisor') {
      onEscalate?.()
    } else if (type === 'ResolveTicket') {
      onResolve?.()
    } else if (type === 'SendStatusUpdate') {
      onUseDraft?.(applicationStatusLine ?? 'No linked application status available.')
    }
  }

  return (
    <div className="rounded-xl border border-brand-200 bg-brand-50/40 p-4">
      <div className="flex items-center justify-between">
        <h2 className="text-sm font-semibold text-gray-900">AI Assistant</h2>
        <button type="button" onClick={() => loadInsights(true)} disabled={loadingInsights} className="text-xs font-medium text-brand-600 hover:text-brand-700 disabled:opacity-60">
          Refresh
        </button>
      </div>

      {loadingInsights && <p className="mt-3 text-sm text-gray-500">Loading insights...</p>}
      {!loadingInsights && insightsError && <p className="mt-3 text-sm text-gray-500">{insightsError}</p>}

      {!loadingInsights && insights && (
        <div className="mt-3 space-y-4">
          <div className="flex items-center gap-2">
            <span className={`rounded-full px-2.5 py-0.5 text-xs font-semibold ${SENTIMENT_STYLES[insights.overallSentiment] ?? 'bg-gray-100 text-gray-600'}`}>
              {insights.overallSentiment}
            </span>
            <span className={`rounded-full px-2.5 py-0.5 text-xs font-semibold ${URGENCY_STYLES[insights.urgency] ?? 'bg-gray-100 text-gray-600'}`}>
              {insights.urgency} urgency
            </span>
            {insights.fromCache && <span className="text-xs text-gray-400">(cached)</span>}
          </div>

          <div>
            <p className="text-xs font-semibold uppercase text-gray-500">Summary</p>
            <ul className="mt-1 list-disc space-y-1 pl-4 text-sm text-gray-700">
              {insights.summary.map((line, i) => (
                <li key={i}>{line}</li>
              ))}
            </ul>
          </div>

          <div>
            <p className="text-xs font-semibold uppercase text-gray-500">Next-best actions</p>
            <div className="mt-1 space-y-2">
              {insights.nextBestActions.map((action, i) => (
                <div key={i} className="rounded-lg border border-gray-200 bg-white p-2 text-sm">
                  <div className="flex items-center justify-between">
                    <span className="font-medium text-gray-800">{ACTION_LABELS[action.type] ?? action.type}</span>
                    {ONE_CLICK_ACTIONS.has(action.type) ? (
                      <button
                        type="button"
                        onClick={() => runAction(action.type)}
                        className="rounded-md bg-brand-500 px-2 py-1 text-xs font-semibold text-white hover:bg-brand-600"
                      >
                        Run
                      </button>
                    ) : (
                      <span className="text-xs text-gray-400">Suggestion only</span>
                    )}
                  </div>
                  <p className="mt-1 text-gray-500">{action.rationale}</p>
                </div>
              ))}
            </div>
          </div>

          <FeedbackButtons ticketId={ticketId} insightId={insights.insightId} />
        </div>
      )}

      <div className="mt-5 border-t border-gray-200 pt-4">
        <p className="text-xs font-semibold uppercase text-gray-500">Suggested reply</p>
        <div className="mt-2 flex items-center gap-2">
          <select value={tone} onChange={(e) => setTone(e.target.value)} className="rounded-lg border border-gray-300 px-2 py-1 text-xs">
            <option value="Empathetic">Empathetic</option>
            <option value="Concise">Concise</option>
            <option value="Formal">Formal</option>
          </select>
          <button
            type="button"
            onClick={generateReply}
            disabled={loadingReply}
            className="rounded-lg border border-gray-300 px-3 py-1 text-xs font-semibold text-gray-700 hover:border-brand-400 disabled:opacity-60"
          >
            {loadingReply ? 'Generating...' : reply ? 'Regenerate' : 'Generate draft'}
          </button>
        </div>

        {replyError && <p className="mt-2 text-sm text-gray-500">{replyError}</p>}

        {reply && (
          <div className="mt-2 space-y-2">
            <textarea
              value={reply.draft}
              onChange={(e) => setReply({ ...reply, draft: e.target.value })}
              rows={3}
              className="w-full rounded-lg border border-gray-300 px-3 py-2 text-sm"
            />
            <div className="flex items-center justify-between">
              <div className="flex gap-2">
                <button
                  type="button"
                  onClick={() => onUseDraft?.(reply.draft)}
                  className="rounded-lg bg-brand-500 px-3 py-1 text-xs font-semibold text-white hover:bg-brand-600"
                >
                  Use this reply
                </button>
                <button type="button" onClick={() => setReply(null)} className="rounded-lg border border-gray-300 px-3 py-1 text-xs font-semibold text-gray-700">
                  Discard
                </button>
              </div>
              <FeedbackButtons ticketId={ticketId} insightId={reply.insightId} />
            </div>
          </div>
        )}
      </div>
    </div>
  )
}

export default AiAssistantPanel
