'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const report = require('./packages.cjs');

const context = {sha: 'a'.repeat(40), serverUrl: 'https://github.com', repo: {owner: 'owner', repo: 'repo'}};

// #666. A lock proves the source of a binary, even when a later attempt reuses the same SHA.
test('Only other commits are reported as reused and link to their exact sources', async () => {
  const previous = 'b'.repeat(40);
  const summary = {
    addHeading(value) { assert.equal(value, 'Verified packages (2)'); return this; },
    addRaw(value) { this.message = (this.message ?? '') + value; return this; },
    addTable(rows) { this.rows = rows; return this; },
    write() { this.written = true; }
  };
  await report({context, core: {summary}}, [
    {id: 'BookProof.Module.A', source_commit: previous},
    {id: 'BookProof.Module.B', source_commit: context.sha}
  ]);
  assert.ok(summary.written);
  assert.match(summary.message, /Reused \*\*1 of 2\*\*/);
  assert.deepEqual(summary.rows.slice(1), [
    ['BookProof.Module.A', `<a href="https://github.com/owner/repo/commit/${previous}">bbbbbbbb</a>`, 'Reused'],
    ['BookProof.Module.B', `<a href="https://github.com/owner/repo/commit/${context.sha}">aaaaaaaa</a>`, 'Current commit']
  ]);
});

// #666. Do not publish a verified table with absent or malformed provenance.
test('Missing receipts and unsafe table values fail before writing', async () => {
  for (const entries of [undefined, [], [{id: 'BookProof.Module.A'}], [{id: '<a>', source_commit: context.sha}]]) {
    await assert.rejects(report({context}, entries), /Missing verified packages|Invalid package provenance/);
  }
});
