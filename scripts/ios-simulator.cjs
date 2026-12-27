'use strict';

// #575, #675. Each CI runner owns one family. Local runs exercise both by default. BOOKPROOF_IOS_RUNTIME asks for one iOS version (#518).
const {test} = require('node:test');
const {join} = require('node:path');
const {ios, verify} = require('./mobile-package.cjs');
const {setup, smoke} = require('./smoke-ios.cjs');
const output = 'artifacts/ios-simulator-smoke';
const selected = process.env.BOOKPROOF_IOS_FAMILY;
const families = ['iPhone', 'iPad'].filter(family => selected === undefined || family === selected);
const {target, inventory} = setup(output, process.env.BOOKPROOF_IOS_RUNTIME, families);
test('BookProof package meets the App Store requirements', () => verify(ios, target.app, join(output, 'package.json')));
for (const family of families) {
  test('BookProof demo on ' + family, async t => {
    const device = await smoke(target, family, inventory, join(output, family.toLowerCase()));
    t.diagnostic(device.name + ' on iOS ' + device.runtime.join('.'));
    t.diagnostic('Launch to first demo observation (including polling): ' + device.demoObservedMs + ' ms');
  });
}
