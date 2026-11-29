// Pure: the words an account row says, apart from the markup that draws them, so the accounts card of Jason Desktop's
// chat and the Start card of the cards page say an account's channel, its count and its state alike.

/** The channels an account is on, in the words Desktop gives them; any other channel is shown as given. */
const channelNames: Readonly<Record<string, string>> = { email: 'Email', linkedin: 'LinkedIn' };

export const channelOf = (channel: string): string =>
    Object.hasOwn(channelNames, channel) ? channelNames[channel]! : channel;

/** How many accounts: "No accounts", "1 account", "3 accounts". */
export const accountsWord = (n: number): string => (n === 0 ? 'No accounts' : n === 1 ? '1 account' : `${n} accounts`);

/** The statuses Reply gives an account that mean it can be used; any other word is shown as given, with no tone. */
export const replyReadyStatus: ReadonlySet<string> = new Set(['connected', 'enabled']);

/** An account's state as its chip says it: the word as given, or that none was given. */
export const statusWord = (status: string): string => (status === '' ? 'none given' : status);

/** Whether an account's chip takes the ready tone: its status is one of the statuses that mean it can be used. */
export const isReady = (status: string, ready: ReadonlySet<string>): boolean => ready.has(status);
