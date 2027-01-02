'use strict';

// #666. Each Actions job owns exactly one package. Fail closed before submitting evidence to the cache.
const {randomUUID} = require('node:crypto');
const {execFileSync} = require('node:child_process');
const {appendFileSync, existsSync, mkdirSync, rmSync, statSync, writeFileSync} = require('node:fs');
const {join} = require('node:path');
const {snapshot, digest} = require('./module-plan.cjs');
const {stage, gate, analyze, inputs, config, pinnedImage} = require('./scoped-quality.cjs');
const {impact, prefix, writeDecision} = require('./semantic-impact.cjs');

const repository = 'https://github.com/VasoliChatGPTOrg/BookProof';
const tool = 'tools/BookProof.ModuleBuild/bin/Release/net11.0/BookProof.ModuleBuild.dll';

// #675. Shell in 3047 spent 175 minutes opening a project. Killing the Docker
// client alone leaves the container writing to the mounted results directory.
function runScan(execute, args, options, report) {
  const name = 'bookproof-' + randomUUID();
  for (let attempt = 1; ; attempt++) {
    try {
      return execute('docker', ['run', '--name', name, ...args.slice(1)],
        {...options, timeout: 15 * 60_000, killSignal: 'SIGKILL'});
    } catch (error) {
      if (error.code !== 'ETIMEDOUT') throw error;
      execute('docker', ['rm', '--force', name], {...options, timeout: 30_000, killSignal: 'SIGKILL'});
      // Never replace a report, even a partial one, with a second scan.
      if (attempt === 2 || existsSync(report)) throw error;
      console.warn('Qodana timed out without a report. Retrying once in a fresh container.');
    }
  }
}

function worker(root, owner, plan, env, execute = execFileSync) {
  const entry = plan.modules.find(item => item.id === owner);
  if (!entry) throw new Error('Unknown module ' + owner);
  const input = JSON.stringify(plan);
  const store = (mode, ...args) => execute('dotnet', [tool, mode, owner, ...args],
    {cwd: root, input, encoding: 'utf8', stdio: ['pipe', 'pipe', 'inherit']}).trim();
  const report = join(root, '.bookproof/module-reports', owner);
  const work = join(root, '.bookproof/modules');
  const runWith = (properties, part) => (file, ...args) => {
    const options = {cwd: root, env: {...env, ...properties}, stdio: 'inherit'};
    if (part && env.GITHUB_ACTIONS === 'true' && file === 'docker' && args[0] === 'run')
      return runScan(execute, args, options, join(report, part, 'qodana.sarif.json'));
    return execute(file, args, options);
  };
  const run = runWith({});
  const time = (part, name, action) => stage({owner, part}, name, action, env);
  const jb = join(env.RUNNER_TEMP, 'resharper/jb');
  const source = {...entry, inspectSource: plan.inspectSources?.[owner], qodanaSource: plan.qodanaSources?.[owner]};
  const analysis = impact(root, source, env, jb, () => store('index', env.GITHUB_SHA), plan.modules);
  let inspectionTime;

  function inspect(part) {
    const solution = '.bookproof/modules/Inspect.' + part + '.slnx';
    const properties = {BookProofBuildingModule: owner};
    if (part === 'tests') properties.BookProofModulePackageTest = 'true';
    const scoped = runWith(properties, part);
    const source = part === 'source' && analysis;
    const cleanup = source ? runWith({...properties, ...source.capture}) : scoped;
    const patch = join(report, part + '.patch');
    time(part, 'Cleanup and Debug build', () => {
      cleanup(process.execPath, 'scripts/cleanup.cjs', '--jb', jb, '--patch', patch,
        '--solution', solution, '--owner', owner, '--part', part);
      if (statSync(patch).size) {
        writeFileSync(join(report, part + '.ready'), 'verified\n');
        throw new Error('Apply verified module cleanup patch: ' + patch);
      }
      rmSync(patch);
    });
    if (source) time(part, 'Semantic index and evidence', source.prepare);
    const started = performance.now();
    const output = join(report, part + '.sarif');
    function inspectCode() {
      rmSync(output, {force: true});
      // #670. Cleanup already built the Debug model. Only the global workflow can see downstream callers.
      run(jb, 'inspectcode', join(root, solution), '--no-build', '--no-swea', '--severity=HINT',
        '--exclude=**/external/**;**/bin/**;**/obj/**',
        '--properties=' + Object.entries(properties).map(pair => pair.join('=')).join(';'),
        '--caches-home=' + join(work, 'inspect-cache-' + part), '--format=Sarif', '--output=' + output);
      gate(output);
    }
    time(part, 'InspectCode', () => {
      if (source && source.restore(output)) return gate(output);
      inspectCode();
    });
    if (source) inspectionTime = performance.now() - started;
    analyze(root, {owner, part, solution, output: join(report, part), codeql: env.CODEQL}, scoped, env, source);
  }

  function build() {
    if (!env.CODEQL) throw new Error('Missing CodeQL executable');
    const commit = execute('git', ['rev-parse', 'HEAD'], {cwd: root, encoding: 'utf8'}).trim();
    if (commit !== env.GITHUB_SHA) throw new Error('The checkout does not match the workflow commit');
    store('prepare');
    mkdirSync(report, {recursive: true});
    if (entry.submodules.length) run('git', 'submodule', 'update', '--init', '--recursive', '--', ...entry.submodules);
    if (env.GITHUB_STEP_SUMMARY) appendFileSync(env.GITHUB_STEP_SUMMARY, [
      '### ' + owner + ' timings', '', 'Each phase runs on one runner. Setup and cache operations are excluded.', '',
      '| Scope | Phase | Seconds | Runner minutes | Outcome |', '| --- | --- | ---: | ---: | --- |', ''
    ].join('\n'));
    const retest = store('retest');
    const reused = retest || analysis?.bind(store, () => {
      const data = inputs(root);
      return {image: pinnedImage(data.image), policy: config(data, {owner, part: 'source', solution: '.bookproof/modules/Inspect.source.slnx'})};
    });
    const flags = ['-c', 'Release', '-m:1', '-p:BookProofBuildingModule=' + owner];
    let hash;
    if (reused) {
      if (!/^[a-f0-9]{40}$/.test(reused)) throw new Error('Invalid package source revision');
      time('source', 'Verify cached binary', () => {
        hash = store('candidate', reused);
      });
      if (env.GITHUB_OUTPUT) appendFileSync(env.GITHUB_OUTPUT, 'retested_source=' + reused + '\n');
    } else {
      inspect('source');
      time('source', 'Release build', () => run('dotnet', 'build', entry.project, ...flags));
      time('source', 'Pack and verify', () => {
        run('dotnet', 'pack', entry.project, '--no-build', '-p:BuildProjectReferences=false',
        '-p:RepositoryUrl=' + repository, '-p:RepositoryType=git', '-p:RepositoryCommit=' + commit,
        '-o', join(work, 'feed'), ...flags);
        hash = store('candidate', commit);
      });
    }
    inspect('tests');
    for (const [index, test] of entry.tests.entries()) {
      const scope = 'test project ' + (index + 1);
      const packageTest = '-p:BookProofModulePackageTest=true';
      time(scope, 'Release build', () => run('dotnet', 'build', test.project, ...flags, packageTest));
      time(scope, 'Run tests', () => run('dotnet', 'test', test.project, '-c', 'Release', '--no-build', flags.at(-1), packageTest));
    }
    store('promote', reused || commit, hash);
    // #675. The restored cache can include its producer's old analysis decision.
    if (retest) writeDecision(root, {owner, head: commit, base: retest, inspect: 'skip', qodana: 'skip',
      build: 'skip', reason: 'verified binary with fresh tests'});
    if (!reused && analysis) analysis.finish(join(report, 'source.sarif'), hash, inspectionTime);
  }

  function key(core) {
    const upstream = JSON.parse(store('upstream'));
    core.setOutput('inspection', prefix(owner, entry.local));
    core.setOutput('filename', entry.id + '.' + entry.version + '.nupkg');
    core.setOutput('key', digest({binary: entry.binary, upstream}));
  }

  async function status(core) {
    const verified = store('status');
    if (!['true', 'false'].includes(verified)) throw new Error('Invalid verification result');
    core.setOutput('verified', verified);
    if (verified === 'true') {
      writeDecision(root, {owner, head: env.GITHUB_SHA, inspect: 'skip', qodana: 'skip', build: 'skip', reason: 'verified package'});
      await core.summary.addHeading(owner + ' timings', 3)
        .addRaw('Reused a verified package. No fresh inspections, builds or tests ran.', true).write();
    }
  }

  return {build, key, status};
}

function current() {
  return worker(process.cwd(), process.env.MODULE_ID, snapshot(process.cwd()), process.env);
}

module.exports = {worker, current};
if (require.main === module) current().build();
