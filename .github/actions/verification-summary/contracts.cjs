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
  // #675. Older Reading receipts contain only TRX files. Other contracts retain their existing keys.
  if (contract.id === 'reading-edition') inputs.push('reading-manifest-v1');
  return createHash('sha256').update(JSON.stringify(inputs)).digest('hex');
}

async function checkoutFixtures(exec, submodules) {
  if (submodules.length) {
    await exec.exec('git', ['submodule', 'update', '--init', '--recursive', '--', ...submodules]);
  }
}

async function nativeEnvironment(exec) {
  const image = process.env.ImageVersion || (await exec.getExecOutput('sw_vers', ['-buildVersion'])).stdout.trim();
  if (!image) throw Error('Missing native test image');
  return [process.env.RUNNER_OS, process.env.RUNNER_ARCH, image].join('-');
}

function nativeReceipt(image, suite, modules) {
  return ['module-native-tests-v2', image, nativeKey(suite.module, modules), suite.key].join('-');
}

async function nativePlan(matrix, modules, image, list, onMiss = () => {}) {
  if (!matrix.length) throw Error('Unexpected empty native test matrix');
  const keys = matrix.map(suite => nativeReceipt(image, suite, modules));
  if (!list) return matrix;
  let markers;
  try {
    markers = await list('module-native-tests-v2-' + image + '-');
  } catch (error) {
    onMiss(error);
    return matrix;
  }
  // Each exact key denotes the empty pass marker saved by the trusted main job.
  const passed = new Set(markers.filter(m => m.ref === 'refs/heads/main' && m.size_in_bytes > 0).map(m => m.key));
  return matrix.filter((_, index) => !passed.has(keys[index]));
}

// #675. Share the hosted runner and restore, keeping one independent receipt per suite.
function nativeBatches(pending) {
  const count = Math.max(Math.min(3, pending.length), Math.ceil(pending.length / 4));
  const groups = Array.from({length: count}, () => []);
  pending.forEach((suite, index) => groups[index % count].push(suite));
  return groups.map(suites => ({
    label: suites.map(suite => suite.module.replace('BookProof.Module.', '')).join(', '),
    suites
  }));
}

module.exports = {nativeBatches, evidenceKey, nativeKey, checkoutFixtures, nativeEnvironment, nativeReceipt, nativePlan};
