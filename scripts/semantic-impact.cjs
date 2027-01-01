'use strict';

// #703. A cached inspection is evidence about one Debug source model, never about the resulting archive.
const {createHash} = require('node:crypto');
const {appendFileSync, copyFileSync, mkdirSync, readFileSync, writeFileSync} = require('node:fs');
const {join} = require('node:path');
const {digest} = require('./module-plan.cjs');
const {analyze} = require('../.github/actions/verification-summary/sarif.cjs');

const sha256 = value => createHash('sha256').update(value).digest('hex');
const hex = value => typeof value === 'string' && /^[a-f0-9]{64}$/.test(value);
const prefix = (owner, local) => 'bookproof-symbols-v1-' + owner + '-' + (local ? local + '-' : '');
// #703. Compare the full transitive reference set, including producers hidden behind an unchanged intermediary.
function compatible(before, after, identifiers) {
  if (!before || !after || !Array.isArray(identifiers) || !Object.keys(after).length ||
      digest(Object.keys(before).sort()) !== digest(Object.keys(after).sort())) return false;
  const names = new Set(identifiers);
  return Object.entries(after).every(([id, current]) => {
    const prior = before[id];
    if (!hex(current.contract) || current.assembly !== prior.assembly) return false;
    if (prior.contract === current.contract) return true;
    const old = prior.surface, next = current.surface;
    if (!old || !next || !hex(old.configuration) || old.configuration !== next.configuration) return false;
    if (Object.entries(old.files).some(([path, hash]) => next.files[path] !== hash)) return false;
    const added = Object.keys(next.files).filter(path => !Object.hasOwn(old.files, path));
    // A new namespace can shadow an existing type even when the class name is unused.
    const known = new Set(Object.values(old.namespaces ?? {}));
    return added.length > 0 && added.every(path => known.has(next.namespaces?.[path]) &&
      next.classes[path] && !names.has(next.classes[path]));
  });
}

function references(root, entry, modules) {
  const result = {};
  const required = new Set(entry.dependencies);
  for (const id of required) {
    const parent = modules.find(item => item.id === id);
    for (const dependency of parent.dependencies ?? []) required.add(dependency);
    const file = join(root, '.bookproof/module-upstream', id + '.' + parent.version + '.nupkg');
    const {reference, sha256: archive} = JSON.parse(readFileSync(file + '.json'));
    if (!hex(archive) || sha256(readFileSync(file)) !== archive) return;
    // #703. Analyzers and native packages have no managed reference assembly. Their only
    // equivalent input is the same verified archive, including its metadata and build assets.
    if (reference == null) result[id] = {assembly: 'archive:' + id, contract: archive};
    else if (hex(reference.contract) && hex(reference.implementation)) result[id] = reference;
    else return;
  }
  return result;
}


// Direction is consumer -> declarations. Combining indexes adds cross-module edges without reloading projects.
function affected(before, after) {
  const map = indexes => new Map(indexes.flatMap(index => index.symbols.map(symbol => [symbol.id, symbol])));
  const previous = map(before);
  const next = map(after);
  const reverse = new Map();
  const changes = new Set();
  for (const [id, symbol] of [...previous, ...next]) {
    for (const dependency of symbol.dependencies) {
      if (!reverse.has(dependency)) reverse.set(dependency, new Set());
      reverse.get(dependency).add(id);
    }
    if (!previous.has(id) || !next.has(id) || digest(previous.get(id)) !== digest(next.get(id))) changes.add(id);
  }
  for (const id of changes) for (const consumer of reverse.get(id) ?? []) changes.add(consumer);
  return changes;
}

// #703. These labels only explain an existing miss. They never authorize reuse.
function contextReason(before, after) {
  const fields = ['options', 'analyzers', 'references', 'sources'];
  const complete = fields.every(key => hex(before?.[key]) && hex(after?.[key]));
  const changed = complete && fields.filter(key => before[key] !== after[key]);
  return changed?.length ? 'compiler context (' + changed.join(', ') + ')' : 'compiler context';
}

function keys(entry, index, tool) {
  const signatures = index.symbols.map(({id, accessibility, contract}) => [id, accessibility, contract]);
  const model = digest({source: entry.local, context: index.context, symbols: index.symbols});
  const inspectScope = hex(entry.inspectSource)
    ? digest({source: entry.inspectSource, context: index.context, symbols: index.symbols, tool}) : undefined;
  // Runtime tests and packaging keep their exact input keys.
  return {inspect: digest({model, tool}), inspectScope, api: digest(signatures), compile: model,
    package: entry.binary, tests: entry.fingerprint};
}

function clean(sarif) {
  return analyze(JSON.parse(sarif.replace(/^\uFEFF/, ''))).results.length === 0;
}

function trusted(bytes, matched, owner) {
  const hash = sha256(bytes);
  const record = JSON.parse(bytes);
  // #703. Both legacy and local-input keys bind the entire record.
  if (matched !== prefix(owner) + hash && !(hex(record.local) && matched === prefix(owner, record.local) + hash))
    throw new Error('cache integrity or scope mismatch');
  if (record.owner !== owner || record.ref !== 'refs/heads/main' || record.success !== true ||
      !/^[a-f0-9]{40}$/.test(record.commit) || !hex(record.archive) || !hex(record.keys.inspect) ||
      record.index.fallback.length || !clean(record.report)) throw new Error('unverified previous analysis');
  return record;
}

function writeDecision(root, decision) {
  const folder = join(root, '.bookproof/module-cache');
  mkdirSync(folder, {recursive: true});
  writeFileSync(join(folder, decision.owner + '.impact.json'), JSON.stringify(decision));
}

function impact(root, entry, env, tool, compile, modules = [entry]) {
  const seed = env.GITHUB_EVENT_NAME === 'workflow_dispatch' && env.BOOKPROOF_IMPACT === 'observe';
  if (!['observe', 'reuse'].includes(env.BOOKPROOF_IMPACT) || env.GITHUB_REF !== 'refs/heads/main' ||
      (!seed && env.GITHUB_EVENT_NAME !== 'push') || !hex(entry.local)) return null;

  const owner = entry.id;
  const directory = join(root, '.bookproof/impact');
  const cache = join(root, '.bookproof/semantic-cache');
  const path = join(cache, 'inspection.json');
  const capture = {BookProofIndexProject: join(root, entry.project), BookProofIndexDirectory: directory,
    CustomAfterMicrosoftCommonTargets: join(root, 'tools/BookProof.ModuleBuild/Analysis/CompilerInputs.targets')};
  let index, inputs, report, equivalent = false;
  let reason = 'cold cache';
  let changed, changedReferences;
  const run = Number(env.GITHUB_RUN_NUMBER);
  const audit = !Number.isSafeInteger(run) || run % 20 === 0;
  let previous, qodana, reusedQodana = false;
  const binary = join(cache, 'binary.nupkg');
  // #703. A leaf such as Print can reuse its complete verified payload. No single assembly
  // describes it, so never export a reference proof or accept even an additive contract change.
  function bundledLeaf() {
    return entry.assets?.filter(path => /^lib\/net11\.0\/[^/]+\.dll$/.test(path)).length > 1 &&
      entry.assets.every(path => path.startsWith('lib/net11.0/') || path.startsWith('notices/')) &&
      !modules.some(item => item.dependencies?.includes(owner));
  }
  function cachedBinaryMatches(record) {
    if (!record.references || !(record.reference || record.bundle)) return false;
    try {
      return sha256(readFileSync(binary)) === record.archive;
    } catch {
      return false;
    }
  }
  function bind(store, policy) {
    if (audit || env.BOOKPROOF_IMPACT !== 'reuse' || !env.IMPACT_MATCH || !entry.dependencies?.length) return;
    try {
      const prior = trusted(readFileSync(path), env.IMPACT_MATCH, owner);
      if (prior.local !== entry.local || prior.tool !== sha256(readFileSync(tool)) || !clean(prior.qodana)) return;
      const bundle = prior.bundle === true && prior.reference === null && bundledLeaf();
      const upstream = references(root, entry, modules);
      if (prior.references && upstream) {
        const ids = new Set([...Object.keys(prior.references), ...Object.keys(upstream)]);
        changedReferences = [...ids].filter(id => prior.references[id]?.contract !== upstream[id]?.contract ||
          prior.references[id]?.assembly !== upstream[id]?.assembly).sort();
      }
      if (!bundle && (!hex(prior.reference?.implementation) || !hex(prior.reference.contract))) return;
      if ((bundle && changedReferences?.length !== 0) || !compatible(prior.references, upstream, prior.index.identifiers) ||
          !cachedBinaryMatches(prior)) return;
      const current = policy();
      if (!current.image || digest({model: prior.keys.compile, image: current.image, policy: sha256(current.policy)}) !== prior.keys.qodana) return;
      store('bind', prior.commit, prior.archive);
      if (!bundle) writeFileSync(join(root, '.bookproof/modules/rebound.json'), JSON.stringify(prior.reference));
      const decision = {owner, head: env.GITHUB_SHA, base: prior.commit, inspect: 'skip', qodana: 'skip',
        build: 'skip', changedReferences, reason: 'unchanged source and consumed compiler contracts'};
      writeDecision(root, decision);
      return prior.commit;
    } catch (error) {
      console.warn('Building from source: ' + error.message);
    }
  }
  function prepare() {
    try {
      const detail = compile();
      index = JSON.parse(readFileSync(join(directory, 'index.json'), 'utf8'));
      if (detail) {
        try { index.parts = JSON.parse(detail); } catch { /* Older workers provide no breakdown. */ }
      }
      if (!hex(index.context) || !index.symbols.length || index.fallback.length) {
        reason = index.fallback.join(', ') || 'incomplete compiler context';
        return;
      }
      const toolHash = sha256(readFileSync(tool));
      inputs = keys(entry, index, toolHash);
      if (seed || !env.IMPACT_MATCH) return;
      previous = trusted(readFileSync(path), env.IMPACT_MATCH, owner);
      changed = affected([previous.index], [index]).size;
      equivalent = previous.keys.inspect === inputs.inspect ||
        (hex(inputs.inspectScope) && previous.keys.inspectScope === inputs.inspectScope);
      if (!equivalent) {
        const differences = [];
        if (previous.local !== entry.local) differences.push('local inputs');
        if (previous.tool !== toolHash) differences.push('InspectCode tool');
        if (previous.index.context !== index.context) differences.push(contextReason(previous.index.parts, index.parts));
        if (changed) differences.push('declarations');
        reason = differences.length ? 'Changed: ' + differences.join(', ') : 'inspection key mismatch';
      } else if (env.BOOKPROOF_IMPACT === 'observe') reason = 'matching cached evidence, fresh comparison required';
      else if (audit) reason = 'periodic full comparison';
      else {
        reason = previous.local === entry.local ? 'identical source and compiler reference contracts' :
          'identical InspectCode inputs after compiler replay';
        report = previous.report;
      }
    } catch (error) {
      reason = 'unavailable or invalid evidence';
      console.warn('InspectCode will run: ' + error.message);
    }
  }

  function scanQodana(image, policy, file, scan) {
    if (!inputs || !image) return scan();
    // #703. Keep the exact key for binary reuse. Only replayed source can take the archive-only path.
    inputs.qodanaImage = sha256(image);
    inputs.qodanaPolicy = sha256(readFileSync(policy));
    inputs.qodana = digest({model: inputs.compile, image, policy: inputs.qodanaPolicy});
    if (hex(entry.qodanaSource)) {
      inputs.qodanaScope = digest({source: entry.qodanaSource, context: index.context, symbols: index.symbols,
        image, policy: inputs.qodanaPolicy});
    }
    const sameScan = previous && (previous.keys.qodana === inputs.qodana ||
      (hex(inputs.qodanaScope) && previous.keys.qodanaScope === inputs.qodanaScope));
    if (!audit && env.BOOKPROOF_IMPACT === 'reuse' && sameScan) {
      try { reusedQodana = clean(previous.qodana); } catch { reusedQodana = false; }
    }
    if (reusedQodana) {
      writeFileSync(file, previous.qodana);
    } else scan();
    qodana = readFileSync(file, 'utf8');
  }
  function explainQodana() {
    if (reusedQodana) return 'matching verified scan';
    if (!inputs) return reason;
    if (!inputs.qodana) return 'scanner digest unavailable';
    if (audit) return 'periodic full comparison';
    if (env.BOOKPROOF_IMPACT === 'observe') return 'observation mode';
    if (!previous) return reason;
    const prior = previous.keys;
    if (!prior.qodana) return 'no prior pinned scan';
    if (prior.qodana === inputs.qodana) return 'invalid prior scan report';
    if (prior.qodanaImage && prior.qodanaImage !== inputs.qodanaImage) return 'scanner image changed';
    if (prior.qodanaPolicy && prior.qodanaPolicy !== inputs.qodanaPolicy) return 'scan policy changed';
    if (prior.compile !== inputs.compile) return 'compiler inputs changed';
    return 'scan key mismatch';
  }
  function finish(output, archive, elapsed) {
    const qodanaReason = explainQodana();
    const decisions = {owner, head: env.GITHUB_SHA, base: previous?.commit, inspect: report ? 'skip' : 'run',
      qodana: reusedQodana ? 'skip' : 'run', reason, qodanaReason, changed, changedReferences};
    writeDecision(root, decisions);
    const message = ['### Scoped InspectCode', '', (report ? 'Restored' : 'Executed') + ' — ' + reason + '.',
      (index?.symbols?.length ?? 0) + ' declarations. ' + (changed === undefined ? 'No comparable index.' :
        changed + ' declarations changed or depend on changes.'),
      ...(changedReferences?.length ? ['Changed upstream contracts: ' + changedReferences.join(', ') + '.'] : []),
      (equivalent && !report ? 'Matching result verified again in ' + (elapsed / 1000).toFixed(2) + ' s. ' : '') +
      'Scoped Qodana: ' + (reusedQodana ? 'restored' : 'executed') + ' — ' + qodanaReason + '.',
      'Mandatory cleanup, CodeQL, compilation, package verification and tests retain their exact inputs.', ''];
    if (env.GITHUB_STEP_SUMMARY) appendFileSync(env.GITHUB_STEP_SUMMARY, '\n' + message.join('\n'));
    if (!inputs || !hex(archive) || !env.GITHUB_OUTPUT) return;
    // #703. Matching reports do not repair a missing archive or upgrade an old bundle receipt.
    const cacheBinary = entry.dependencies?.length && modules.length > 1 && qodana;
    if (equivalent && reusedQodana && previous.archive === archive && previous.keys.package === inputs.package &&
        previous.keys.inspectScope === inputs.inspectScope && (!cacheBinary || cachedBinaryMatches(previous))) return;
    const result = readFileSync(output, 'utf8');
    if (!clean(result)) throw new Error('Inspection evidence contains findings');
    mkdirSync(cache, {recursive: true});
    let upstream, reference, bundle;
    if (cacheBinary) {
      upstream = references(root, entry, modules);
      if (upstream) {
        const packagePath = join(root, '.bookproof/module-cache', owner + '.' + entry.version + '.nupkg');
        const receipt = JSON.parse(readFileSync(packagePath + '.json'));
        reference = receipt.reference;
        if (reference === null && bundledLeaf() && receipt.sha256 === archive && receipt.source_commit === env.GITHUB_SHA &&
            receipt.fingerprint === entry.fingerprint && receipt.binary === entry.binary) bundle = true;
        if (reference || bundle) copyFileSync(packagePath, binary);
      }
    }
    const record = JSON.stringify({local: entry.local, tool: sha256(readFileSync(tool)), references: upstream, reference, bundle, owner, ref: env.GITHUB_REF, commit: env.GITHUB_SHA, archive,
      success: true, index, keys: inputs, report: result, qodana});
    writeFileSync(path, record);
    appendFileSync(env.GITHUB_OUTPUT, 'semantic=' + prefix(owner, entry.local) + sha256(record) + '\n');
  }
  return {bind, capture, prepare, finish, scanQodana, restore(output) {
    if (!report) return false;
    writeFileSync(output, report);
    return true;
  }};
}

module.exports = {affected, compatible, impact, keys, prefix, trusted, writeDecision};
