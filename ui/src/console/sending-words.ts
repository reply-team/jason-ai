// Pure: the words a sending line says, apart from the markup that draws them, so the plan card of Jason Desktop's chat
// and the Start card of the cards page say where a channel's messages go alike.

/** What a channel's sends are, as a line names the plugin that sends them; any other channel is said as given. */
export const sendWordsOf = (channel: string): string =>
    channel === 'linkedin' ? 'LinkedIn messages' : channel === 'email' ? 'email' : channel;

/** Whose sends a line speaks of: an agent's, or every agent's while none is created. */
export const whoseWords = { agent: 'for this agent', setup: 'yet' } as const;

/** No route sends a channel's messages. */
export const noPluginLine = (what: string, whose: string): string => `No plugin is routed to send ${what} ${whose}.`;

/** The words before the plugin's name on a line that names the plugin a channel's messages go to. */
export const pluginLinePrefix = (what: string): string => `Plugin that sends ${what}:`;

/** The plugin routed for an agent can send its messages of the channel now. */
export const canSendLine = (what: string): string => `It can send this agent’s ${what} now.`;

/** The plugin routed for an agent cannot send them now; the problems the claim would name follow. */
export const cannotSendLine = (what: string): string => `It cannot send this agent’s ${what} now:`;
