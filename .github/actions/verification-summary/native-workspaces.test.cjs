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
