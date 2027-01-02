'use strict';

const {test} = require('node:test');
const assert = require('node:assert/strict');
const captureMenu = require('../../../scripts/native-menu.cjs');

// #726, #742. The foreground flag is unchanged for both real and missed flyouts.
function desktop({opens = true, closes = true, disappears = false} = {}) {
  const events = [];
  let open = false;
  return {
    events,
    escape: '{ESC}',
    windows: () => [{id: 1, active: true, inTaskbar: true}, {id: 2, inTaskbar: false}, ...open ? [{id: 3, inTaskbar: false}] : []],
    key(value) {
      events.push(value);
      open = value === '{ESC}' ? open && !closes : opens;
    },
    picture(name) {
      events.push(name);
      if (disappears) open = false;
    },
    async until(label, predicate) {
      const result = await predicate();
      if (!result) throw new Error(label);
      return result;
    }
  };
}

test('capture the visible popup before Escape and verify dismissal', async () => {
  const host = desktop();
  await captureMenu(host, '%w', 'workspaces');
  assert.deepEqual(host.events, ['%w', 'workspaces', '{ESC}']);
});

test('a missed shortcut cannot pass on a stable main window or existing popup', async () => {
  const host = desktop({opens: false});
  await assert.rejects(captureMenu(host, '%f', 'book'), /book opened/);
  assert.deepEqual(host.events, ['%f', '{ESC}']);
});

test('a transient popup or an ignored Escape fails verification', async () => {
  await assert.rejects(captureMenu(desktop({disappears: true}), '%w', 'tasks'), /disappeared/);
  await assert.rejects(captureMenu(desktop({closes: false}), '%f', 'book'), /book closed/);
});
