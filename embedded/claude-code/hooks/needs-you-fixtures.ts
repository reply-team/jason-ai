// Stand-in stdout for the CLI, trimmed from the runtime's recorded exchanges (docs/api/fixtures:
// approval.list, approval.get, decision.list, decision.get).

export const approvalList = {
  items: [
    {
      id: 'apr_1', work_item_id: 'wi_1', campaign_id: 'cmp_1', operation: 'message.send', status: 'pending',
      reason: 'approval_required', plugin_id: 'reply', campaign_name: 'Spring launch', contact_name: 'Ines Duarte',
    },
    {
      id: 'apr_2', work_item_id: 'wi_2', campaign_id: 'cmp_1', operation: 'campaign.activate', status: 'pending',
      reason: 'approval_required', plugin_id: 'reply', campaign_name: 'Spring launch', contact_name: null,
    },
  ],
  next_cursor: null,
}

export const approvalGet: Record<string, unknown> = {
  apr_1: {
    id: 'apr_1', operation: 'message.send', status: 'pending', campaign_name: 'Spring launch', contact_name: 'Ines Duarte',
    subject: {
      input: {
        args: {
          channel: 'email',
          message: {
            format: 'email',
            subject: 'Notes from the meetup',
            body: 'Hi Ines, thanks for the talk at the meetup.\n\nI would like to show you what we built.\n\u001b[31mred\u001b[0m\nOne\nTwo\nThree',
          },
        },
      },
    },
    preview: {
      summary: 'Send ines@example.test a message by email',
      highlights: {
        '/contacts/0/channels/0/value': 'ines@example.test',
        '/args/channel': 'email',
        '/args/sender': { external_id: 's_12', address: 'owner@example.test' },
        '/args/message': {
          format: 'email',
          subject: 'Notes from the meetup',
          body: 'Hi Ines, thanks for the talk at the meetup.\n\nI would like to show you what we built.\n\u001b[31mred\u001b[0m\nOne\nTwo\nThree',
        },
        '/follows': { work_item: 'wi_9', operation: null, reference: null, because: 'named' },
      },
      doubts: [
        { source: 'ask_person', by: { type: 'human', id: null }, role: null, code: 'sensitive_topic', note: 'She asks about a price.', line: null },
      ],
      contact: { name: 'Ines Duarte', channel: 'email', value: 'ines@example.test' },
    },
  },
  apr_2: {
    id: 'apr_2', operation: 'campaign.activate', status: 'pending', campaign_name: 'Spring launch', contact_name: null,
    subject: { input: { args: {} } },
    preview: { summary: 'Start the sequence Spring launch for 40 people', highlights: {}, contact: null },
  },
}

export const decisionList = {
  items: [
    {
      id: 'dec_1', campaign_id: 'cmp_1', work_item_id: 'wi_3', status: 'pending',
      question: 'Pause outreach to Vireo Labs until their funding news?', campaign_name: 'Autumn outreach',
      contact_name: null, thread: null,
    },
  ],
  next_cursor: null,
}

export const decisionGet: Record<string, unknown> = {
  dec_1: {
    id: 'dec_1', status: 'pending', question: 'Pause outreach to Vireo Labs until their funding news?',
    options: [
      { label: 'Pause until the news', detail: 'Their CFO is leaving; the funding round is in the press next week.' },
      { label: 'Keep going', detail: null },
    ],
    campaign_name: 'Autumn outreach', contact_name: null, thread: null,
  },
}

export const empty = { items: [], next_cursor: null }
