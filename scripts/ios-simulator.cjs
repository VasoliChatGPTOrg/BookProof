'use strict';

// #575, #675. Each CI runner owns one family. Local runs exercise both by default.
const {test} = require('node:test');
const {join} = require('node:path');
const {setup, smoke} = require('./smoke-ios.cjs');
const output = 'artifacts/ios-simulator-smoke';
const {target, inventory} = setup(output);
const selected = process.env.BOOKPROOF_IOS_FAMILY;
for (const family of ['iPhone', 'iPad']) {
  if (selected !== undefined && family !== selected) continue;
  test('BookProof demo on ' + family, async t => {
    const device = await smoke(target, family, inventory, join(output, family.toLowerCase()));
    t.diagnostic(device.name + ' on iOS ' + device.runtime.join('.'));
    t.diagnostic('Launch to first demo observation (including polling): ' + device.demoObservedMs + ' ms');
  });
}
