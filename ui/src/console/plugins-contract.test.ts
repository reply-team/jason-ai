import { describe, expect, it } from 'vitest';
import { entryOf, optionsOf, type DeclaredSetting } from './plugins-contract';

const entry = (over: Partial<DeclaredSetting> & Pick<DeclaredSetting, 'key'>): DeclaredSetting => ({
    label: over.key,
    secret: false,
    required: true,
    help: null,
    variable: null,
    destination_key: null,
    ...over,
});

describe('the contract’s settings, read by the page', () => {
    it('finds the declared entry a concrete key the runtime names is read for, a destination’s included', () => {
        const discord = [
            entry({ key: 'webhook_id', label: 'Webhook id', destination_key: '{destination}_webhook_id' }),
            entry({ key: 'token', label: 'Webhook token', secret: true, destination_key: '{destination}_token' }),
        ];
        expect(entryOf(discord, 'sales_token')?.label).toBe('Webhook token');
        expect(entryOf(discord, 'Webhook_ID')?.label).toBe('Webhook id');
        expect(entryOf(discord, '_token')).toBeNull();
        const teams = [entry({ key: 'url', label: 'Workflow address', destination_key: '{destination}' })];
        expect(entryOf(teams, 'sales')?.label).toBe('Workflow address');
    });

    it('takes as options the entries that declare the texts they accept', () => {
        const hubspot = [
            entry({ key: 'token', secret: true }),
            entry({ key: 'create_contacts', required: false, values: ['true', 'false'] }),
        ];
        expect(optionsOf({ declared: hubspot, set: [], variables: [], missing: [] }).map((each) => each.key)).toEqual([
            'create_contacts',
        ]);
        expect(optionsOf({ declared: null, set: [], variables: [], missing: null })).toEqual([]);
    });
});
