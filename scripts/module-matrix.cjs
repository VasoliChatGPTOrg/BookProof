'use strict';

const {readFileSync, writeFileSync} = require('node:fs');
const {join} = require('node:path');

const command = 'node scripts/module-matrix.cjs --write';
const start = '  # Generated module jobs (';
const end = '  # End generated module jobs.';

// #666. Group independent leaves only. A consumer can start as soon as its own producers pass.
function jobs(modules) {
  const ids = new Map();
  for (const {id} of modules) {
    if (!/^BookProof\.Module\.[A-Za-z0-9][A-Za-z0-9_.-]*$/.test(id) || ids.has(id.toLowerCase())) {
      throw new Error(`Invalid or duplicate module: ${id}`);
    }
    ids.set(id.toLowerCase(), id);
  }
  const dependencies = new Map();
  const producers = new Set();
  for (const {id, dependencies: names = []} of modules) {
    const parents = names.map(name => ids.get(name.toLowerCase()));
    if (parents.includes(undefined) || new Set(parents).size !== parents.length) {
      throw new Error(`Unknown or duplicate dependency of ${id}`);
    }
    dependencies.set(id, parents.sort());
    for (const parent of parents) producers.add(parent);
  }

  const groups = new Map();
  const jobNames = new Map();
  for (const id of [...ids.values()].sort()) {
    const parents = dependencies.get(id);
    const key = JSON.stringify([parents, producers.has(id) ? id : null]);
    if (!groups.has(key)) {
      const name = 'build-' + id.toLowerCase().replaceAll('.', '-');
      if (new Set(jobNames.values()).has(name)) throw new Error(`Duplicate job: ${name}`);
      groups.set(key, {name, parents, members: []});
    }
    const group = groups.get(key);
    group.members.push(id);
    jobNames.set(id, group.name);
  }

  return [...groups.values()].map(({name, parents, members}) => {
    const upstream = new Set(parents);
    for (const id of upstream) {
      if (members.includes(id)) throw new Error(`Cycle at ${id}`);
      for (const parent of dependencies.get(id)) upstream.add(parent);
    }
    return {name, members, needs: parents.map(id => jobNames.get(id)), upstream: [...upstream].sort()};
  });
}

// #670. Compact the dependency graph after verifying the restored archives.
// A fresh worker needs all of its transitive receipts, even through a cached parent.
function schedule(modules, selection = {}) {
  const graph = jobs(modules);
  const fingerprints = new Map(modules.map(entry => [entry.id, entry.fingerprint]));
  const levels = new Map();
  const workers = new Map();
  const waves = [];
  const cached = [];
  for (const {members, upstream} of graph) {
    for (const module of members) {
      if (selection[module] === 'verified') {
        cached.push(module);
        continue;
      }
      const parents = upstream.filter(id => selection[id] !== 'verified');
      const artifacts = parents.map(id => 'module-package-' + id);
      if (parents.length < upstream.length || selection[module] === 'retest' ||
          parents.some(id => selection[id] === 'retest')) artifacts.push('module-package-VerifiedBase');
      const pattern = artifacts.length > 1 ? '{' + artifacts.join(',') + '}' : artifacts[0] ?? '';
      workers.set(module, {parents, pattern});
    }
  }
  function assign(module) {
    if (levels.has(module)) return levels.get(module);
    const {parents, pattern} = workers.get(module);
    const index = Math.max(-1, ...parents.map(assign)) + 1;
    levels.set(module, index);
    const worker = {module, pattern};
    // The offline registry has no fingerprints. Only the immutable Actions plan supplies them.
    const fingerprint = fingerprints.get(module);
    if (fingerprint) worker.fingerprint = fingerprint;
    (waves[index] ??= []).push(worker);
    return index;
  }
  for (const id of workers.keys()) assign(id);
  // #703. Only producers hold the next wave. Keep the final wave in one matrix.
  const producers = new Set([...workers.values()].flatMap(worker => worker.parents));
  const lanes = waves.map((wave, index) => index === waves.length - 1 ? {workers: wave, leaves: []} : {
    workers: wave.filter(item => producers.has(item.module)),
    leaves: wave.filter(item => !producers.has(item.module))
  });
  return {waves, lanes, cached, count: waves.length, base: Object.keys(selection).length > 0};
}

// #666. A failed matrix member must only block consumers of its missing package.
// Use the same exact transitive artifact names that the worker downloads. The
// worker still checks every receipt and the final gate still requires all waves.
function availableWorkers(wave, artifacts) {
  const available = new Set(artifacts.filter(item => !item.expired).map(item => item.name));
  return wave.filter(({pattern}) => !pattern ||
    pattern.replace(/^\{|\}$/g, '').split(',').every(name => available.has(name)));
}

async function recover({github, context, core}, wave) {
  const artifacts = await github.paginate(github.rest.actions.listWorkflowRunArtifacts,
    {...context.repo, run_id: context.runId, per_page: 100});
  for (const [key, items] of Object.entries(wave)) {
    const ready = availableWorkers(items, artifacts);
    const blocked = items.filter(item => !ready.includes(item)).map(item => item.module);
    if (blocked.length) core.notice('Missing upstream packages block: ' + blocked.join(', '));
    if (ready.length) core.setOutput(key, ready);
  }
}

function render(modules) {
  const needs = ['prepare'];
  const leaves = [];
  const depth = schedule(modules).count;
  let text = `${start}${command}).\n`;
  for (let index = 0; index < depth; ++index) {
    const name = 'module-wave-' + (index + 1);
    const previous = needs.at(-1);
    const recovery = 'independent-' + (index + 1);
    const planned = 'fromJSON(needs.prepare.outputs.schedule).lanes[' + index + ']';
    const active = "!cancelled() && needs.prepare.result == 'success' && fromJSON(needs.prepare.outputs.schedule).count > " + index;
    if (index) {
      text += `  ${recovery}:
    name: Find independent packages in wave ${index + 1}
    needs: [${needs.join(', ')}]
    if: \${{ ${active} && needs.${previous}.result != 'skipped' && contains(needs.*.result, 'failure') }}
    runs-on: ubuntu-latest
    permissions:
      contents: read
      actions: read
    outputs:
      workers: \${{ steps.select.outputs.workers }}
      leaves: \${{ steps.select.outputs.leaves }}
    steps:
      - uses: actions/checkout@v7
        with:
          persist-credentials: false
      - id: select
        uses: actions/github-script@v9
        env:
          WAVE: \${{ toJSON(${planned}) }}
        with:
          script: await require('./scripts/module-matrix.cjs').recover({github, context, core}, JSON.parse(process.env.WAVE))

`;
    }
    function matrix(id, key) {
      const ready = 'needs.' + recovery + '.outputs.' + key;
      const group = planned + '.' + key;
      const enabled = key === 'workers' ? active : active + " && " + group + "[0].module != ''";
      const condition = index
        ? `${enabled} && ((needs.${recovery}.result == 'skipped' && needs.${previous}.result == 'success') ||` +
          ` (needs.${recovery}.result == 'success' && ${ready} != ''))`
        : enabled;
      const include = index ? 'fromJSON(' + ready + ' || toJSON(' + group + '))' : group;
      text += `  ${id}:
    name: \${{ matrix.module }}
    needs: [${index ? 'prepare, ' + previous + ', ' + recovery : previous}]
    if: \${{ ${condition} }}
    strategy:
      fail-fast: false
      matrix:
        include: \${{ ${include} }}
    permissions:
      contents: read
      security-events: read
    concurrency:
      group: module-\${{ matrix.module }}-\${{ github.ref == 'refs/heads/main' && matrix.fingerprint || github.run_id }}
      cancel-in-progress: false
    uses: ./.github/workflows/module.yml
    with:
      module: \${{ matrix.module }}
      rebuild_modules: \${{ inputs.rebuild_modules || false }}
      upstream_pattern: \${{ matrix.pattern }}
    secrets:
      QODANA_TOKEN: \${{ secrets.QODANA_TOKEN }}
      AUTOFIX_TOKEN: \${{ secrets.AUTOFIX_TOKEN }}

`;
    }
    matrix(name, 'workers');
    if (index < depth - 1) {
      const terminal = 'module-leaves-' + (index + 1);
      matrix(terminal, 'leaves');
      leaves.push(terminal);
    }
    needs.push(name);
  }
  return text + `  module-builds:
    name: Verified module composition
    needs: [${[...needs, ...leaves].join(', ')}]
${end}`;
}

function update(current, modules) {
  const begin = current.indexOf(start);
  const finish = current.indexOf(end);
  if (begin < 0 || finish <= begin || current.lastIndexOf(start) !== begin || current.lastIndexOf(end) !== finish) {
    throw new Error('Expected one generated module section');
  }
  const newline = current.includes('\r\n') ? '\r\n' : '\n';
  return current.slice(0, begin) + render(modules).replaceAll('\n', newline) + current.slice(finish + end.length);
}

if (require.main === module) {
  const path = join(__dirname, '../.github/workflows/build.yml');
  const current = readFileSync(path, 'utf8');
  const expected = update(current, require('../build/modules.json').modules);
  if (process.argv[2] === '--write') writeFileSync(path, expected);
  else if (expected !== current) throw new Error(`Module graph changed. Run ${command}`);
}

module.exports = {jobs, schedule, update, recover, availableWorkers};
