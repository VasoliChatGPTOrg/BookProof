// #670. Measure a single Actions attempt from saved jobs pages and optional raw job logs.
const {execFileSync} = require('node:child_process');
const {existsSync, readdirSync, readFileSync} = require('node:fs');
const {dirname, join, resolve} = require('node:path');
const {createHash} = require('node:crypto');
const {analyze} = require('../.github/actions/verification-summary/sarif.cjs');
const {snapshot} = require('./module-plan.cjs');
const {isDeepStrictEqual, parseArgs} = require('node:util');
const {cacheCosts, caches, suffix, timing, outcome, verifiedOwners} = require('../.github/actions/verification-summary/modules.cjs');

const quality = ['Cleanup and Debug build', 'InspectCode', 'Qodana', 'CodeQL traced build', 'CodeQL analysis'];
const indexPhase = 'Semantic index and evidence';
const phases = new Set([...quality, indexPhase, 'Release build', 'Pack and verify', 'Verify cached binary', 'Run tests']);
const stage = /^(\S+Z) (BookProof\.Module\.[\w.-]+): (finished|failed) (source|tests|test project \d+) (.+) (?:in|after) (\d+\.\d+)s$/;
const read = path => readFileSync(path, 'utf8').replace(/^\uFEFF/, '');

function events(log, owner) {
  const result = [];
  for (const line of log.split(/\r?\n/)) {
    const match = stage.exec(line.trimEnd());
    if (!match || match[2] !== owner || !phases.has(match[5])) continue;
    const [, timestamp, , state, scope, phase, duration] = match;
    const end = Date.parse(timestamp);
    if (!Number.isFinite(end)) throw new Error('Invalid phase timestamp');
    result.push({scope, phase, failed: state === 'failed', start: end - Math.round(Number(duration) * 1000), end});
  }
  return result;
}

const verifiesBinary = records => records.some(row => row.scope === 'source' && row.phase === 'Verify cached binary');

function complete(records) {
  const retest = verifiesBinary(records);
  const required = new Set(retest ? ['source Verify cached binary'] : ['source Release build', 'source Pack and verify']);
  // #675. Older jobs and workers without semantic analysis have no index timer.
  if (!retest && records.some(row => row.phase === indexPhase)) required.add('source ' + indexPhase);
  for (const scope of retest ? ['tests'] : ['source', 'tests']) for (const phase of quality) required.add(scope + ' ' + phase);
  const projects = new Set(records.map(row => row.scope).filter(scope => scope.startsWith('test project ')));
  for (let i = 1; i <= projects.size; ++i) {
    required.add('test project ' + i + ' Release build');
    required.add('test project ' + i + ' Run tests');
  }
  return projects.size > 0 && records.every(row => !row.failed && required.delete(row.scope + ' ' + row.phase)) && !required.size;
}

function measure(intervals) {
  let last = -Infinity, active = 0, work = 0;
  for (const {start, end} of intervals.toSorted((a, b) => a.start - b.start)) {
    if (end < start) throw new Error('Negative job duration');
    work += end - start;
    active += Math.max(0, end - Math.max(last, start));
    last = Math.max(last, end);
  }
  return {active: active / 1000, minutes: work / 60000};
}

// #675. A preparation hit must be backed by the successful verifier and
// upstream archive upload of the same run attempt. Never infer hits from gaps.
function preparation(pages) {
  if (!pages.some(page => Object.hasOwn(page, 'prepared'))) return new Set();
  const [{jobs, prepared}] = pages;
  if (pages.length !== 1 || !Array.isArray(prepared) || new Set(prepared).size !== prepared.length)
    throw new Error('Expected one self-contained preparation record');
  if (!prepared.length) return new Set();
  const [job, duplicate] = jobs.filter(item => item.name === 'prepare');
  const passed = name => job?.steps?.some(step => step.name === name && step.conclusion === 'success');
  if (duplicate || job?.conclusion !== 'success' || !passed('Select modules requiring verification') ||
      !passed('Share verified packages and isolated retest candidates') ||
      jobs.some(item => item.head_sha !== job.head_sha || item.run_attempt !== job.run_attempt || item.run_id !== job.run_id))
    throw new Error('Missing or inconsistent preparation evidence');
  return new Set(prepared);
}

function matrix(pages, cached = preparation(pages)) {
  const jobs = pages.flatMap(page => page.jobs);
  if (pages.some(page => page.total_count !== jobs.length) || new Set(jobs.map(job => job.id)).size !== jobs.length)
    throw new Error('Provide each jobs page exactly once');
  const selected = jobs.filter(job => job.name.endsWith(suffix) && /^BookProof\.Module\.[\w.-]+$/.test(job.name.slice(0, -suffix.length)));
  if (!selected.length) {
    if (cached.size) return new Map();
    throw new Error('No module verification jobs');
  }
  const byId = new Map(selected.map(job => [job.name.slice(0, -suffix.length), job]));
  if (byId.size !== selected.length || new Set(selected.map(job => [job.run_id, job.run_attempt, job.head_sha].join('/'))).size !== 1)
    throw new Error('Expected one matrix from a single run attempt');
  for (const id of cached) if (byId.has(id)) throw new Error('Duplicate preparation and worker evidence for ' + id);
  return byId;
}

function inventory(jobs, sha, load, cached) {
  if (!/^(?:[0-9a-f]{40}|[0-9a-f]{64})$/.test(sha)) throw new Error('Expected a full commit ID');
  const registry = load(sha);
  const ids = new Set(registry.modules.map(m => m.id));
  for (const id of [...jobs.keys(), ...cached]) if (!ids.has(id)) throw new Error('Unregistered module job ' + id);
  const {summary, covered} = verifiedOwners(registry, jobs, cached);
  const missing = [...ids].filter(id => !jobs.has(id) && !cached.has(id));
  return [summary, covered.length && 'All listed packages passed for ' + covered.join(', ') + '.',
    missing.length && 'No verification job reported for ' + missing.sort().join(', ') + '.'].filter(Boolean);
}

const historical = sha => JSON.parse(execFileSync('git', ['show', sha + ':build/modules.json'], {encoding: 'utf8'}));
const states = {Passed: 'built', 'Verified cache': 'reused', 'No fresh evidence': 'unknown'};
function decisionFor(pages, owner, job) {
  if (pages.length !== 1 || !Array.isArray(pages[0].decisions)) return;
  const [row, duplicate] = pages[0].decisions.filter(item => item.owner === owner);
  if (!duplicate && row?.head === job.head_sha) return row;
}

function retestReceipt(pages, owner, job) {
  const row = decisionFor(pages, owner, job);
  return row?.build === 'skip' &&
    row.inspect === 'skip' && row.qodana === 'skip' &&
    ['verified binary with fresh tests', 'unchanged source and consumed compiler contracts'].includes(row.reason);
}

// #703. Count only independent tool decisions on fresh source builds. A restore action can miss.
function inspectionDecision(pages, owner, job) {
  const row = decisionFor(pages, owner, job);
  if (row && row.build === undefined && [row.inspect, row.qodana].every(value => value === 'skip' || value === 'run') &&
      job.steps.some(step => caches.semantic.restore.includes(step.name) && step.conclusion === 'success')) return row;
}

function report(pages, options = {}, load = historical) {
  const cached = preparation(pages);
  const jobs = matrix(pages, cached);
  const first = jobs.values().next().value ?? pages[0].jobs.find(job => job.name === 'prepare');
  const counts = new Map(), activity = new Map();
  if (cached.size) counts.set('verified in preparation', cached.size);
  const missing = [], incomplete = [], problems = [], modules = [];
  for (const [owner, job] of jobs) {
    const outcomeName = job.conclusion ? states[outcome(job)] ?? job.conclusion : 'unfinished';
    const file = options.logs && join(options.logs, job.id + '.log');
    const records = !['reused', 'skipped', 'unfinished'].includes(outcomeName) && file && existsSync(file) ? events(read(file), owner) : [];
    const retested = records.length ? verifiesBinary(records) && complete(records) : retestReceipt(pages, owner, job);
    const state = outcomeName === 'built' && retested ? 'retested' : outcomeName;
    counts.set(state, (counts.get(state) ?? 0) + 1);
    const url = 'https://github.com/VasoliChatGPTOrg/BookProof/actions/runs/' + job.run_id + '/job/' + job.id;
    const link = '[' + owner + '](' + url + ')';
    if (!['built', 'retested', 'reused', 'unfinished'].includes(state)) problems.push('- ' + link + ' (' + state + ')');
    if (['skipped', 'unfinished'].includes(state)) continue;
    if (!job.started_at || !job.completed_at) { missing.push(owner); continue; }
    const time = timing(job);
    if (!time) throw new Error('Invalid job interval for ' + owner);
    if (state !== 'reused' && (!records.length || (state === 'built' && !complete(records)))) incomplete.push(owner);
    let longest = -1, label = '—';
    for (const record of records) {
      if (record.start < time.start - 1000 || record.end > time.end + 1000) throw new Error('Phase outside the job interval for ' + owner);
      const full = record.scope + ' ' + record.phase;
      const name = options['split-scopes'] ? full : record.phase;
      if (!activity.has(name)) activity.set(name, []);
      activity.get(name).push(record);
      const duration = record.end - record.start;
      if (duration > longest) {
        longest = duration;
        label = full + (record.failed ? ' (failed)' : '');
      }
    }
    const seconds = longest < 0 ? '—' : (longest / 1000).toFixed(2);
    modules.push({...time, owner, line: `| ${link} | ${state} | ${time.seconds.toFixed(1)} | ${label} | ${seconds} |`});
  }
  const lines = [`### Module matrix for run ${first.run_id} attempt ${first.run_attempt} at ${first.head_sha.slice(0, 8)}`, '',
    [...counts].sort().map(([state, count]) => count + ' ' + state).join(', ') + '.'];
  const workers = [...jobs.values()];
  const inspections = [...jobs].filter(([, job]) => outcome(job) === 'Passed')
    .map(([owner, job]) => inspectionDecision(pages, owner, job)).filter(Boolean);
  const hits = tool => inspections.filter(row => row[tool] === 'skip').length;
  lines.push('Worker packages · ' + cacheCosts(workers, [caches.packages]),
    'Worker semantic evidence · ' + cacheCosts(workers, [caches.semantic]));
  if (inspections.length) lines.push('Independent source scan reuse among verified decisions · InspectCode ' +
    hits('inspect') + '/' + inspections.length + ' · Qodana ' + hits('qodana') + '/' + inspections.length + '.');
  if (modules.length) {
    const span = Math.max(...modules.map(m => m.end)) - Math.min(...modules.map(m => m.start));
    lines.push(`Completed jobs spanned ${(span / 1000).toFixed(1)} seconds and used ${measure(modules).minutes.toFixed(2)} runner minutes.`);
  }
  if (cached.size) lines.push('Verified during preparation: ' + [...cached].sort().join(', ') + '.');
  if (options.owners) lines.push('', ...inventory(jobs, first.head_sha, load, cached));
  if (missing.length) lines.push('No job duration for ' + missing.sort().join(', ') + '.');
  if (problems.length) lines.push('', ...problems);
  if (incomplete.length) lines.push('', 'Missing or partial phase data for ' + incomplete.sort().join(', ') + '.');
  if (activity.size) {
    lines.push('', 'Parallel activity counts once within each row. Only recorded phases are included.', '',
      '| Phase | Active seconds | Runner minutes | Failed phases |', '| --- | ---: | ---: | ---: |');
    for (const [name, records] of [...activity].sort()) {
      const {active, minutes} = measure(records);
      lines.push(`| ${name} | ${active.toFixed(2)} | ${minutes.toFixed(3)} | ${records.filter(r => r.failed).length} |`);
    }
  }
  if (modules.length) lines.push('', '| Module | Outcome | Job seconds | Longest recorded phase | Phase seconds |',
    '| --- | --- | ---: | --- | ---: |', ...modules.sort((a, b) => b.seconds - a.seconds || a.owner.localeCompare(b.owner)).map(m => m.line));
  return lines.join('\n');
}

// #703. Compare complete artifacts, including the cost of finding and verifying cached packages.
function batchCost(evidence, load, baseline, feeds = false) {
  const cached = preparation([evidence]);
  const workers = matrix([evidence], cached);
  const [prepare, extra] = evidence.jobs.filter(job => job.name === 'prepare');
  if (extra || prepare?.conclusion !== 'success' || !/^(?:[0-9a-f]{40}|[0-9a-f]{64})$/.test(prepare.head_sha) ||
      !prepare.steps?.some(step => step.name === 'Select modules requiring verification' && step.conclusion === 'success'))
    throw new Error('Missing successful package selection');
  const owners = load(prepare.head_sha).modules.map(item => item.id).sort();
  if (!owners.length || owners.length !== workers.size + cached.size ||
      owners.some(id => !workers.has(id) && !cached.has(id))) throw new Error('Module inventory incomplete');
  const outcomes = [...workers.values()].map(outcome);
  if (baseline && (cached.size || outcomes.some(state => state !== 'Passed') ||
      [...workers].some(([owner, job]) => retestReceipt([evidence], owner, job))))
    throw new Error('Expected a baseline with every module worker executed');
  if (outcomes.some(state => !['Verified cache', 'Passed'].includes(state)))
    throw new Error('Missing successful worker evidence');
  if (baseline && feeds) {
    // #703. A passing worker can restore inspections or rebind a previous binary.
    const bypassed = (job, name) => {
      const matches = job.steps.filter(step => step.name === name);
      return matches.length === 1 && matches[0].conclusion === 'skipped';
    };
    if (!bypassed(prepare, 'Restore previously inspected archives') ||
        [...workers.values()].some(job => !bypassed(job, "Restore this module's package and receipt") ||
          !bypassed(job, 'Restore scoped inspection and symbol index')))
      throw new Error('Feed baseline must bypass all module caches with rebuild_modules=true');
  }
  const intervals = [prepare, ...workers.values()].map(job => {
    const interval = timing(job);
    if (!interval || job.run_id !== prepare.run_id || job.run_attempt !== prepare.run_attempt || job.head_sha !== prepare.head_sha)
      throw new Error('Incomplete or mixed job timings');
    return interval;
  });
  const seconds = (Math.max(...intervals.map(item => item.end)) - Math.min(...intervals.map(item => item.start))) / 1000;
  // #703. Cold versus cold cannot exercise the incremental path, even with identical output bytes.
  const reused = cached.size + [...workers].filter(([owner, job]) => {
    if (outcome(job) === 'Verified cache' || retestReceipt([evidence], owner, job)) return true;
    const row = inspectionDecision([evidence], owner, job);
    return row && [row.inspect, row.qodana].includes('skip');
  }).length;
  return {owners, head: prepare.head_sha, seconds, minutes: measure(intervals).minutes, run: prepare.run_id, attempt: prepare.run_attempt, reused};
}

function compareBatches(baseline, current, load = historical, {feeds, applications, sarif, trx} = {}) {
  const before = batchCost(baseline, load, true, feeds);
  const after = batchCost(current, load, false);
  if (feeds && before.run === after.run && before.attempt === after.attempt)
    throw new Error('Feed comparison requires distinct run attempts');
  if ((applications || sarif || trx) && before.head !== after.head)
    throw new Error('Integrated parity requires the same Checks commit');
  if (feeds && !after.reused) throw new Error('No verified reuse in the incremental batch');
  if (before.owners.some((id, i) => id !== after.owners[i]) || before.owners.length !== after.owners.length)
    throw new Error('Module inventories differ');
  const seconds = after.seconds - before.seconds;
  const minutes = after.minutes - before.minutes;
  const describe = batch => batch.run + ' (' + batch.seconds + 's, ' + batch.minutes.toFixed(2) + ' runner minutes)';
  return 'Preparation and module jobs: ' + describe(before) + ' → ' + describe(after) + '. ' +
    (seconds ? Math.abs(seconds) + 's ' + (seconds > 0 ? 'more' : 'less') + ' elapsed' : 'Same elapsed time') + ', ' +
    (minutes ? Math.abs(minutes).toFixed(2) + (minutes > 0 ? ' more' : ' fewer') : 'unchanged') + ' runner minutes.' +
    (feeds ? ' Modules with verified reuse: ' + after.reused + '/' + after.owners.length + '.' : '');
}

// #703. Compare extracted verified feeds against the plans for the recorded SHAs.
// Reconstruct tested transitive hashes in the planner's dependency order.
function composition(root, plan) {
  const lock = JSON.parse(read(join(root, 'composition.lock.json')));
  if (lock.schema !== 1 || !plan.modules.length || lock.modules.length !== plan.modules.length)
    throw new Error('Composition inventory mismatch');
  const packages = new Map();
  for (const {id, version, fingerprint, resolved_dependencies: dependencies} of plan.modules) {
    const item = lock.modules.find(row => row.id === id);
    const filename = id + '.' + version + '.nupkg';
    if (item?.package !== filename || item.version !== version || item.fingerprint !== fingerprint ||
        !isDeepStrictEqual(item.dependencies, dependencies) || !/^[a-f0-9]{40}$/.test(item.source_commit))
      throw new Error('Composition does not match plan for ' + id);
    const tested = {};
    for (const dependency of Object.keys(dependencies)) {
      const upstream = packages.get(dependency);
      Object.assign(tested, upstream.tested_dependencies, {[dependency]: upstream.sha256});
    }
    const hash = createHash('sha256').update(readFileSync(join(root, 'feed', filename))).digest('hex');
    if (hash !== item.sha256 || !isDeepStrictEqual(tested, item.tested_dependencies))
      throw new Error('Package or tested dependency mismatch for ' + id);
    packages.set(id, item);
  }
  return packages;
}

// #703. A binary's source revision can predate the tests or dependency versions in its receipt.
// Reconstruct the local inputs independently of the advisory model's prediction.
function replay(head, plan, packages, load) {
  const producers = new Map();
  const results = {current: [], identical: [], tests: [], dependencies: []};
  for (const current of plan.modules) {
    const sha = packages.get(current.id)?.source_commit;
    if (!/^[a-f0-9]{40}$/.test(sha)) throw new Error('Missing producer for ' + current.id);
    if (sha === head) {
      results.current.push(current.id);
      continue;
    }
    if (!producers.has(sha)) producers.set(sha, new Map(load(sha).modules.map(item => [item.id, item])));
    const previous = producers.get(sha).get(current.id);
    if (!previous || !current.local || previous.local !== current.local)
      throw new Error('Production inputs differ from ' + sha + ' for ' + current.id);
    if (isDeepStrictEqual(previous, current)) results.identical.push(current.id);
    else if (previous.binary === current.binary) results.tests.push(current.id);
    else results.dependencies.push(current.id);
  }
  return results;
}

function replayReport(path, evidence) {
  batchCost(evidence, historical, false);
  const head = evidence.jobs.find(job => job.name === 'prepare').head_sha;
  const load = sha => snapshot(process.cwd(), sha);
  const plan = load(head);
  const packages = composition(dirname(path), plan);
  const {current, identical, tests, dependencies} = replay(head, plan, packages, load);
  return ['Producer replay for ' + head + ': ' + current.length + ' from this revision, ' +
    identical.length + ' matching earlier plans.',
    'Same binary with changed test inputs: ' + (tests.join(', ') || 'none') + '.',
    'Same local production inputs with changed dependency versions: ' + (dependencies.join(', ') || 'none') + '.'].join('\n');
}

function compareFeeds(before, after) {
  const changed = new Set([...before.keys(), ...after.keys()]);
  for (const id of before.keys()) if (isDeepStrictEqual(before.get(id), after.get(id))) changed.delete(id);
  if (changed.size) throw new Error('Different package evidence: ' + [...changed].join(', '));
  return before.size + ' byte-identical module packages with matching provenance and tested dependencies.';
}

// #703. Bind the application inventory to this run before comparing across product versions.
function applicationEvidence(root, prepare, packages, repository = 'https://github.com/VasoliChatGPTOrg/BookProof') {
  const commit = prepare.head_sha;
  const {components, inventory} = require('../.github/actions/verification-summary/release.cjs');
  const folder = join(root, 'BookProof-Full-release-composition');
  const lock = createHash('sha256').update(readFileSync(join(root, 'composition.lock.json'))).digest('hex');
  const files = readdirSync(folder).filter(name => name.endsWith('.json')).sort();
  const sums = [], manifests = new Map(), platforms = new Map();
  let bom, version, origin;
  for (const name of files) {
    const bytes = readFileSync(join(folder, name));
    sums.push(createHash('sha256').update(bytes).digest('hex') + '  ' + name);
    const item = JSON.parse(bytes);
    if (name === 'checks-origin.json') {
      origin = item;
      continue;
    }
    const target = /^BookProof-Full-(.+)\.json$/.exec(name)?.[1];
    if (!target) {
      version = item.metadata?.component?.version;
      if (bom || !version || name !== 'BookProof-' + version + '-Full-modules.cdx.json')
        throw new Error('Unexpected application inventory: ' + name);
      bom = item;
      continue;
    }
    if (item.composition_sha256 !== lock || !item.dotnet_sdk) throw new Error('Wrong lock or missing SDK for ' + target);
    manifests.set(target, item);
    platforms.set(target, {sdk: item.dotnet_sdk, targets: item.targets});
  }
  if (!bom || read(join(folder, 'SHA256SUMS')).trimEnd() !== sums.join('\n'))
    throw new Error('Missing inventory or inconsistent application checksums');
  // #703. Identical module feeds and commits can belong to different Checks attempts.
  if (!origin || origin.head_sha !== commit || origin.id !== prepare.run_id ||
      ![origin.id, origin.run_number, origin.run_attempt].every(value => Number.isSafeInteger(value) && value > 0))
    throw new Error('Wrong or missing application Checks attempt');
  if (origin.run_attempt !== prepare.run_attempt) {
    const path = join(root, 'checks-retry.json');
    if (prepare.run_attempt !== 1 || origin.run_attempt <= 1 || !existsSync(path))
      throw new Error('Wrong or missing application Checks attempt');
    const proof = JSON.parse(read(path));
    require('./verification-retry.cjs').verifyChecksRetry({...origin, run_started_at: proof.run_started_at}, proof);
  }
  const entries = components(manifests, version, commit);
  require('../.github/actions/verification-summary/downloads.cjs').version(origin, manifests.get('Browser'));
  if (entries.length !== packages.size || entries.some(entry => {
    const locked = packages.get(entry.id);
    return !locked || ['version', 'source_commit', 'sha256'].some(key => entry[key] !== locked[key]);
  })) throw new Error('Application modules differ from the verified feed');
  if (!isDeepStrictEqual(bom, inventory(entries, version, commit, repository, manifests)))
    throw new Error('CycloneDX inventory differs from platform manifests');
  return {platforms, components: bom.components};
}

function compareApplications(before, after) {
  if (!isDeepStrictEqual(before, after)) throw new Error('Different application targets, SDKs or restored packages');
  return before.platforms.size + ' matching Full platform manifests and ' + before.components.length + ' matching components.';
}

// #703. Compare reported rule identities, including CodeQL query packs, independently of run dates.
function compareSarif(before, after) {
  const component = ({name, version, semanticVersion, rules = []}) => {
    if (!name || !(semanticVersion || version) || rules.some(rule => !rule.id))
      throw new Error('Incomplete SARIF tool or rule identity');
    return JSON.stringify([name, version, semanticVersion, rules.map(rule => rule.id).sort()]);
  };
  const tools = (root, file, expected) => {
    const report = JSON.parse(read(join(root, file)));
    if (analyze(report).results.length) throw new Error('Findings in ' + file);
    return report.runs.map(({tool}) => {
      if (tool.driver.name !== expected) throw new Error('Expected ' + expected + ' in ' + file);
      return JSON.stringify([component(tool.driver), (tool.extensions ?? []).map(component).sort()]);
    }).sort();
  };
  for (const [file, name] of [['inspectcode.sarif', 'InspectCode'], ['csharp.sarif', 'CodeQL'], ['qodana.sarif.json', 'QDNET']]) {
    if (!isDeepStrictEqual(tools(before, file, name), tools(after, file, name)))
      throw new Error('Different analyzer versions or reported rules in ' + file);
  }
  return 'InspectCode, CodeQL and Qodana: zero findings with matching tool versions and reported rules.';
}

function testArtifacts(suites) {
  const expected = [...suites].sort();
  expected.push('gui-tests-windows-1');
  const single = 'BookProof.SingleView.Tests-linux-checks';
  expected.push('module-boundaries', 'build-policy-tests', 'document-design-macos', single,
    'BookProof.Build.Tests-linux-checks', 'BookProof.Tests-linux-checks', 'BookProof.Tests-macos-checks');
  for (const omit of ['Lexicon', 'Publishing', 'PrintWorkspace', 'Zotero', 'References'])
    expected.push(single + '-without-' + omit);
  for (const os of ['linux', 'macos']) for (const shard of [1, 2, 3]) expected.push('gui-tests-' + os + '-' + shard);
  return expected;
}

// #703. Require the workflow inventory on each side. The existing .NET reader validates
// the individual reports and compares test IDs, names, multiplicities and outcomes.
function compareTests(before, after, baseline, current, run = execFileSync) {
  const contracts = plan => new Map(plan.contracts.map(({id, key}) => {
    if (typeof id !== 'string' || !/^[A-Za-z0-9_-]+$/.test(id) || !/^[a-f0-9]{64}$/.test(key))
      throw new Error('Invalid contract evidence');
    return ['contract-results-' + id, key];
  }));
  const suites = contracts(baseline);
  if (!isDeepStrictEqual(suites, contracts(current))) throw new Error('Different contract suites or inputs');
  const expected = testArtifacts(suites.keys());
  for (const root of [before, after]) {
    const reports = readdirSync(root, {withFileTypes: true}).filter(item => item.isDirectory() &&
      readdirSync(join(root, item.name)).some(file => file.endsWith('.trx'))).map(item => item.name);
    for (const name of expected) if (!reports.includes(name)) throw new Error('Missing TRX suite in ' + root + ': ' + name);
    for (const name of reports) if (!expected.includes(name)) throw new Error('Unexpected TRX suite in ' + root + ': ' + name);
  }
  run('dotnet', ['run', '--project', 'tools/BookProof.CodeMetrics', '-c', 'Release', '--',
    'compare-trx', resolve(before), resolve(after), ...expected], {stdio: 'inherit'});
}

if (require.main === module) {
  const {values, positionals} = parseArgs({allowPositionals: true, options: {
    trx: {type: 'boolean'}, applications: {type: 'boolean'},
    replay: {type: 'boolean'}, baseline: {type: 'string'}, feeds: {type: 'boolean'}, sarif: {type: 'boolean'}, logs: {type: 'string'}, owners: {type: 'boolean'}, 'split-scopes': {type: 'boolean'}
  }});
  const pages = positionals.map(path => JSON.parse(read(path)));
  if (values.trx && !values.feeds) throw new Error('--trx requires --feeds');
  if (values.sarif && !values.feeds) throw new Error('--sarif requires --feeds');
  if (values.applications && !values.feeds) throw new Error('--applications requires --feeds');
  if (values.feeds && !values.baseline) throw new Error('--feeds requires --baseline');
  if (values.replay) {
    if (pages.length !== 1) throw new Error('Replay exactly one module evidence artifact');
    console.log(replayReport(positionals[0], pages[0]));
  }
  if (values.baseline) {
    if (pages.length !== 1) throw new Error('Compare exactly two module evidence artifacts');
    const baseline = JSON.parse(read(values.baseline));
    console.log(compareBatches(baseline, pages[0], historical, values));
    if (values.feeds) {
      const feed = (path, evidence) => {
        const prepare = evidence.jobs.find(job => job.name === 'prepare');
        const root = dirname(path), head = prepare.head_sha;
        const plan = snapshot(process.cwd(), head);
        const packages = composition(root, plan);
        return {plan, packages, applications: values.applications && applicationEvidence(root, prepare, packages)};
      };
      const before = feed(values.baseline, baseline), after = feed(positionals[0], pages[0]);
      console.log(compareFeeds(before.packages, after.packages));
      if (values.applications) console.log(compareApplications(before.applications, after.applications));
      if (values.trx) compareTests(dirname(values.baseline), dirname(positionals[0]), before.plan, after.plan);
      if (values.sarif) console.log(compareSarif(dirname(values.baseline), dirname(positionals[0])));
    }
  }
  console.log(report(pages, values));
}
module.exports = {testArtifacts, compareTests, applicationEvidence, compareApplications, replay, compareSarif, composition, compareFeeds,
  compareBatches, complete, events, matrix, measure, report};
