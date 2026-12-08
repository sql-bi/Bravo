import { randomUUID } from 'node:crypto';
import { reg } from './windows-tools';

// The policies for a single test. The test writes them to its own registry key under
// HKEY_CURRENT_USER\Software\Bravo.Tests. When --dev-policy-key specifies that key, a development build reads its
// policies from it and from no other key. No test writes the policy keys that the installed application reads.

/** Policy values by policy name. A number is written as a REG_DWORD value, a string as a REG_SZ value. */
export type PolicyValues = Record<string, number | string>;

const parentName = 'Software\\Bravo.Tests';

export class PolicyKey {

    /** The key path relative to HKEY_CURRENT_USER, which is the format that --dev-policy-key takes. */
    readonly name = `${parentName}\\${randomUUID().replace(/-/g, '')}`;

    private constructor() { }

    /** Creates a key with a random name and writes the values to it. */
    static async write(values: PolicyValues): Promise<PolicyKey> {
        const key = new PolicyKey();
        try {
            for (const [name, value] of Object.entries(values)) {
                const kind = (typeof value === 'number' ? 'REG_DWORD' : 'REG_SZ');
                await reg(['add', `HKCU\\${key.name}`, '/v', name, '/t', kind, '/d', String(value), '/f']);
            }
        } catch (error) {
            await key.remove();
            throw error;
        }

        return key;
    }

    /** Deletes the key, and then its parent key Software\Bravo.Tests if the parent is empty. */
    async remove() {
        await reg(['delete', `HKCU\\${this.name}`, '/f']).catch(() => { });

        // reg query prints the key itself, then one line for each of its values and subkeys, so a single line
        // means that the parent key is empty
        const { stdout } = await reg(['query', `HKCU\\${parentName}`]).catch(() => ({ stdout: '' }));
        if (stdout.split(/\r?\n/).filter(line => line.trim()).length === 1)
            await reg(['delete', `HKCU\\${parentName}`, '/f']).catch(() => { });
    }
}
