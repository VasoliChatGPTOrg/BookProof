'use strict';

const {createHash} = require('node:crypto');
const {digest} = require('../../../scripts/module-plan.cjs');

// #667. Restore-module-composition has already verified every package and
// its transitive tested_dependencies against this checkout.
function verifiedPackages(dependencies, modules) {
  const packages = new Map();
  for (const dependency of dependencies) {
    const entry = modules.find(item => item.id.toLowerCase() === dependency.toLowerCase());
    if (!entry) throw new Error(`Missing contract package ${dependency}`);
    packages.set(entry.id, entry.sha256);
    for (const [id, hash] of Object.entries(entry.tested_dependencies)) packages.set(id, hash);
  }
  return packages;
}

function nativeKey(owner, modules) {
  return digest(Object.fromEntries(verifiedPackages([owner], modules)));
}

function evidenceKey(contract, modules) {
  const inputs = [contract.key, [...verifiedPackages(contract.dependencies, modules)].sort()];
  return createHash('sha256').update(JSON.stringify(inputs)).digest('hex');
}

async function checkoutFixtures(exec, submodules) {
  if (submodules.length) {
    await exec.exec('git', ['submodule', 'update', '--init', '--recursive', '--', ...submodules]);
  }
}

module.exports = {evidenceKey, nativeKey, checkoutFixtures};
