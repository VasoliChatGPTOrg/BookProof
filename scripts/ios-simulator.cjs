'use strict';

// #575. Both device families must run even if one of the launches fails.
const {test} = require('node:test');
const {join} = require('node:path');
const {setup, smoke} = require('./smoke-ios.cjs');
const output = 'artifacts/ios-simulator-smoke';
const {target, inventory} = setup(output);
for (const family of ['iPhone', 'iPad']) {
  test('BookProof demo on ' + family, async t => {
    const device = await smoke(target, family, inventory, join(output, family.toLowerCase()));
    t.diagnostic(device.name + ' on iOS ' + device.runtime.join('.'));
  });
}
