'use strict';

const {test} = require('node:test');
const assert = require('node:assert/strict');
const captureWorkspaces = require('../../../scripts/native-workspaces.cjs');

// #764. Never label a modal or an unchanged screen as a second workspace.
test('each demo workspace is captured after the command has settled and Edit is restored', async () => {
  const seen = [];
  let pending;
  await captureWorkspaces({
    search: id => { pending = id; },
    ready: () => { seen.push(pending); },
    active: () => true,
    capture: id => {
      assert.equal(id, seen.at(-1));
      return Buffer.from(id);
    }
  });
  assert.equal(seen.length, 12);
  assert.equal(new Set(seen).size, 12);
  assert.equal(seen.at(-1), 'workspace-edit');
  assert.ok(seen.includes('workspace-compare') && seen.includes('workspace-print'));
});

test('an unchanged workspace or an unexpected dialog fails the Windows evidence run', async () => {
  const desktop = {search() {}, ready() {}, active: () => true, capture: () => Buffer.from('same screen')};
  await assert.rejects(captureWorkspaces(desktop), /repeats the capture/);
  await assert.rejects(captureWorkspaces({...desktop, active: () => false}), /focus/);
});

// #764. Compare exposes book tabs. The subsequent native replacement must still prompt about the unsaved project.
test('the Windows draft crosses both book tabs twice before returning to Edit', async () => {
  const switchBooks = require('../../../scripts/native-book-switch.cjs');
  const events = [];
  const desktop = {
    search: command => events.push(command),
    ready: () => events.push('ready'),
    verifyDraft: () => events.push('verified'),
    capture: name => {
      assert.equal(events.at(-1), 'ready');
      return Buffer.from(name);
    }
  };
  await switchBooks(desktop);
  const pair = ['previous-document-tab', 'ready', 'next-document-tab', 'ready'];
  assert.deepEqual(events, ['workspace-compare', 'ready', ...pair, ...pair, 'workspace-edit', 'ready', 'verified']);
  await assert.rejects(switchBooks({...desktop, verifyDraft() { throw new Error('lost draft'); }}), /lost draft/);
  await assert.rejects(switchBooks({...desktop, capture: () => Buffer.from('stuck')}), /did not change/);
});

// #764. Only the revision draft from the edited chapter can prove both edits survived.
test('book switching requires both markers in one recovered revision', () => {
  const {recoveredRevision} = require('../../../scripts/native-book-switch.cjs');
  const matches = (...drafts) => recoveredRevision([JSON.stringify(drafts)], 'first', 'second');
  assert.equal(matches({Side: 1, Source: 'first second'}), true);
  assert.equal(matches({Side: 0, Source: 'first second'}), false);
  assert.equal(matches({Side: 1, Source: 'first'}, {Side: 1, Source: 'second'}), false);
  assert.equal(matches(), false);
});
