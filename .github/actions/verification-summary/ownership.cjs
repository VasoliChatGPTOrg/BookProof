'use strict';

// #644. Attribute each tracked source once, including files linked by several platform projects.
const {execFileSync} = require('node:child_process');
const {readFileSync} = require('node:fs');
const {posix: path} = require('node:path');
const policy = require('../../../tools/BookProof.CodeMetrics/cleanup.json');

const count = n => n.toLocaleString('en-US');
const percent = (n, total) => total ? (100 * n / total).toFixed(1) + '%' : 'n/a';
const lines = files => files.reduce((sum, file) => sum + file.size, 0);
const bySize = ([a, x], [b, y]) => y - x || a.localeCompare(b, 'en');

function retainedForFormatting(file) {
  const name = path.basename(file);
  return policy.sharedExceptions.includes(name) ||
    policy.generatedSuffixes.some(suffix => name.toLowerCase().endsWith(suffix)) ||
    file.split('/').some(part => ['external', 'Assets', 'bin', 'obj'].includes(part));
}

function coverage(plan, producers, workspace) {
  const entries = Object.entries(plan ?? {});
  if (!entries.length) return [];
  const started = [], missing = [];
  for (const [name, packages] of entries) {
    const present = [packages].flat().some(id => producers.has(id));
    (present ? started : missing).push(name);
  }
  const label = workspace ? 'built-in workspaces' : 'functional owners';
  const detail = workspace ? 'have dedicated packages.' : 'have packaged application code, including partial extractions.';
  const rows = ['', '**' + started.length + ' of ' + entries.length + ' ' + label +
    ' (' + percent(started.length, entries.length) + ')** ' + detail];
  if (started.length) rows.push((workspace ? 'Workspace packages cover ' : 'Packaged code belongs to ') + started.join(', ') + '.');
  if (missing.length) {
    const noun = (workspace ? 'workspace' : 'functional area') + (missing.length === 1 ? '' : 's');
    rows.push('', '<details><summary>' + missing.length + ' ' + noun + ' without packaged application code</summary>',
      '', ...missing.map(name => '- ' + name), '', '</details>', '');
  }
  return rows;
}

function impact(modules) {
  if (!modules.length) return [];
  const graph = new Map(modules.map(m => [m.id.toLowerCase(), m]));
  const consumers = new Map();
  for (const owner of modules) {
    const pending = [...(owner.dependencies ?? [])], seen = new Set();
    while (pending.length) {
      const dependency = graph.get(pending.pop().toLowerCase());
      if (seen.has(dependency.id)) continue;
      seen.add(dependency.id);
      consumers.set(dependency.id, (consumers.get(dependency.id) ?? 0) + 1);
      pending.push(...(dependency.dependencies ?? []));
    }
  }
  const rows = ['', '#### Package version impact', '', '**' + (modules.length - consumers.size) + ' of ' +
    modules.length + '** packages have no downstream package consumers.'];
  if (consumers.size) rows.push('A change confined to one shared package also changes each dependent version once.',
    'Shared inputs and cache availability can affect the actual CI workload.', '',
    '| Changed package | Versions affected, including itself |', '| --- | ---: |',
    ...[...consumers].sort(bySize).map(([id, n]) => '| ' + id + ' | ' + (n + 1) + ' |'));
  return rows;
}

function location({file}) {
  const [, project, folder, child] = file.split('/');
  if (['BookProof.SingleView', 'BookProof.Android', 'BookProof.Browser', 'BookProof.iOS'].includes(project) ||
      (project === 'BookProof.App' && (!child || folder === 'Startup'))) return 'Desktop root, Startup and platform heads';
  if (project !== 'BookProof.App') return 'Other projects';
  return ['Studio', 'Dialogs'].includes(folder) ? folder : 'Other desktop folders';
}

function table(files, group) {
  const areas = Object.entries(Object.groupBy(files, group)).map(([name, items]) => [name, lines(items), items.length]);
  return ['', '| Source location | Files | C# lines |', '| --- | ---: | ---: |',
    ...areas.sort(bySize).map(([name, size, n]) => '| ' + name + ' | ' + count(n) + ' | ' + count(size) + ' |')];
}

function host(files, total) {
  const size = lines(files);
  const rows = ['', '### Application code in integration', '', '**' + count(size) +
    '** nonblank application lines in ' + count(files.length) + ' files remain outside registered packages.'];
  if (total) rows.push('This is **' + percent(size, total) + ' of application code**.');
  if (files.length) rows.push(...table(files, location), '',
    'Startup and platform files are a reference point. Other folders still contain routing and lifecycle code.');
  const window = files.filter(item => location(item) === 'Studio' && path.basename(item.file).startsWith('StudioWindow.'));
  if (window.length) rows.push('', '#### StudioWindow by folder', '', 'The Studio row includes **' + count(lines(window)) +
    '** lines in ' + count(window.length) + ' StudioWindow files (' + percent(lines(window), size) + ' of integration).',
    ...table(window, ({file}) => file.split('/').length > 4 ? file.split('/')[3] : 'Studio root'));
  return rows;
}

function report(registry, paths, read = file => readFileSync(file, 'utf8')) {
  const {modules, functional_owners, workspaces} = registry;
  const groups = new Map(modules.map(m => [m.id, []]));
  const integration = [];
  groups.set('Integration', integration);
  const roots = modules.flatMap(m => [m, ...m.tests].map(project => [path.dirname(project.project) + '/', m.id]));
  const application = [], formatted = [], producers = new Set();
  for (const file of new Set(paths)) {
    if (!file.endsWith('.cs')) continue;
    const owner = roots.find(([root]) => file.startsWith(root))?.[1] ?? 'Integration';
    const size = read(file).split(/\r\n?|\n/).filter(line => line.trim()).length;
    const item = {file, owner, size, tree: file.split('/')[0]};
    groups.get(owner).push(item);
    if (item.tree === 'src') {
      application.push(item);
      if (size && owner !== 'Integration') producers.add(owner);
    }
    if (owner === 'Integration' || retainedForFormatting(file)) formatted.push(item);
  }
  function share(files) {
    const extracted = lines(files.filter(item => item.owner !== 'Integration')), total = lines(files);
    return '**' + count(extracted) + ' of ' + count(total) + ' application lines (' + percent(extracted, total) + ')**';
  }
  const rows = ['### C# ownership', '', modules.length + ' registered packages own ' + share(application) + '.'];
  const outside = application.filter(item => !['BookProof.Module.Core', 'BookProof.Module.Generators'].includes(item.owner));
  if (outside.length !== application.length) rows.push('Outside Core and Generators, packages own ' + share(outside) + '.');
  rows.push(...coverage(functional_owners, producers, false), ...coverage(workspaces, producers, true),
    'This measures the source split. Feature acceptance is tracked separately.', '',
    '| Owner | Application | Tests | Tools |', '| --- | ---: | ---: | ---: |');
  for (const [name, files] of groups) {
    const cells = ['src', 'tests', 'tools'].map(tree => count(lines(files.filter(item => item.tree === tree))));
    rows.push('| ' + [name, ...cells].join(' | ') + ' |');
  }
  rows.push('', 'The integration formatter covers **' + count(lines(formatted)) + '** nonblank C# lines in ' +
    count(formatted.length) + ' files, including ' + count(formatted.length - integration.length) + ' files retained for formatting only.',
    'Counts include comments and exclude generated build output.',
    ...host(integration.filter(item => item.tree === 'src'), lines(application)), ...impact(modules));
  return rows.join('\n');
}

function trackedReport() {
  const paths = execFileSync('git', ['ls-files', '-z', '--', 'src', 'tests', 'tools'], {encoding: 'utf8', maxBuffer: 16777216});
  return report(require('../../../build/modules.json'), paths.split('\0'));
}

module.exports = {report, trackedReport};
if (require.main === module) console.log(trackedReport());
