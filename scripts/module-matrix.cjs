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

function render(modules) {
  const graph = jobs(modules);
  let text = `${start}${command}).\n`;
  for (const {name, members, needs, upstream} of graph) {
    const packages = upstream.length > 1 ? '{' + upstream.join(',') + '}' : upstream[0];
    text += `  ${name}:
    name: \${{ matrix.module }}
    needs: [${['prepare', ...needs].join(', ')}]
    strategy:
      fail-fast: false
      matrix:
        module: [${members.join(', ')}]
    uses: ./.github/workflows/module.yml
    with:
      module: \${{ matrix.module }}
      upstream_pattern: '${packages ? 'module-package-' + packages : ''}'
    secrets:
      QODANA_TOKEN: \${{ secrets.QODANA_TOKEN }}
      AUTOFIX_TOKEN: \${{ secrets.AUTOFIX_TOKEN }}

`;
  }
  const needs = ['prepare', ...graph.map(job => job.name)];
  return text + `  module-builds:
    name: Verified module composition
    needs: [${needs.join(', ')}]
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

module.exports = {jobs, update};
