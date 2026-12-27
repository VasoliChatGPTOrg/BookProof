import { availableParallelism, totalmem } from 'node:os';

// #675. A large scan alone can use over 500 MiB of WASM memory. Only overlap two
// independent processes on larger runners. Each workflow still ends before the next starts.
const capacity = availableParallelism() >= 4 && totalmem() >= 8 * 1024 ** 3 ? 2 : 1;

export async function runEngines(types, requested, exercise, concurrency = capacity) {
    const entries = Object.entries(types);
    const pending = entries.entries();
    const runs = new Array(entries.length);
    async function worker() {
        for (const [index, [engine, type]] of pending) {
            if (!requested.has(engine)) {
                const reason = `not installed by this job (BOOKPROOF_BROWSER_ENGINES=${[...requested].join(' ')})`;
                runs[index] = { engine, status: 'unavailable', reason };
                continue;
            }
            try {
                const browser = await type.launch();
                try {
                    const result = await exercise(browser, engine);
                    runs[index] = { ...result, engine, status: 'passed' };
                } finally {
                    await browser.close();
                }
            } catch (error) {
                runs[index] = { engine, status: 'failed', error: String(error?.stack ?? error) };
            }
        }
    }
    await Promise.all(Array.from({ length: Math.min(concurrency, entries.length) }, worker));
    return runs;
}
