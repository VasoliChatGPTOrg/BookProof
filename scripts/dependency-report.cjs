// #519, #667. NuGet owns package resolution and advisories. Merge its JSON by resolved version across hosts.
const {execFileSync} = require('node:child_process');
const {globSync, readFileSync, writeFileSync} = require('node:fs');
const {basename} = require('node:path');

const read = path => readFileSync(path, 'utf8');
const json = path => JSON.parse(read(path));
const singleView = () => globSync('{src,tests}/BookProof.SingleView*/*.csproj').sort();
const join = values => [...values].sort().join(', ');

function packages(listings) {
  const found = new Map();
  for (const {projects} of listings) for (const project of projects) for (const framework of project.frameworks ?? []) {
    for (const group of ['topLevelPackages', 'transitivePackages']) for (const item of framework[group] ?? []) {
      const {id, resolvedVersion: version, latestVersion, deprecationReasons, alternativePackage} = item;
      const key = id + '@' + version;
      if (!found.has(key)) found.set(key, {id, version, projects: new Set(), findings: new Set(), direct: false});
      const row = found.get(key);
      row.projects.add(basename(project.path, '.csproj'));
      row.direct ||= group === 'topLevelPackages';
      if (latestVersion && latestVersion !== version) row.latest = latestVersion;
      for (const advisory of item.vulnerabilities ?? []) {
        row.findings.add(((advisory.severity ?? 'unknown') + ' ' + (advisory.advisoryurl ?? advisory.advisoryUrl ?? '')).trim());
      }
      if (deprecationReasons?.length) row.findings.add('deprecated (' + deprecationReasons.join(', ') + ')' +
        (alternativePackage?.id ? ', use ' + alternativePackage.id : ''));
    }
  }
  return [...found.values()].sort((a, b) => a.id.localeCompare(b.id) || a.version.localeCompare(b.version));
}

function pins(props, sdk) {
  const rows = [...props.matchAll(/<(\w+Version)>(\d[^<$]*)<\/\1>/g)].map(([, name, value]) => [name, value]);
  return [...rows, ['SDK (global.json)', sdk.version]].sort();
}

function tools(files) {
  const used = new Map();
  for (const [file, text] of Object.entries(files)) {
    function add(name, version) {
      const key = name + '@' + version;
      if (!used.has(key)) used.set(key, {name, version, files: new Set()});
      used.get(key).files.add(file);
    }
    for (const [, name, version] of text.matchAll(/^\s*(?:-\s*)?uses:\s*([\w.-]+\/[\w.-]+)(?:\/[\w./-]+)?@([\w.-]+)/gm)) add(name, version);
    for (const [, tool, version] of text.matchAll(/^\s*(node|java|python)-version:\s*['"]?([^'"\s]+)/gm)) add(tool + ' toolchain', version);
  }
  return [...used.values()].sort((a, b) => a.name.localeCompare(b.name));
}

function render(restored, versions, actions, browser) {
  const flagged = restored.filter(row => row.findings.size);
  const newer = restored.filter(row => row.latest);
  const sections = ['# Dependency report'];
  function table(title, header, rows, empty) {
    const line = row => '| ' + row.map(cell => String(cell).replaceAll('|', '&#124;').replaceAll('\n', ' ')).join(' | ') + ' |';
    sections.push('## ' + title, rows.length ? [line(header), line(header.map(() => '---')), ...rows.map(line)].join('\n') : empty);
  }
  table('Vulnerable and deprecated packages', ['Package', 'Version', 'Findings', 'Projects'],
    flagged.map(row => [row.id, row.version, join(row.findings), join(row.projects)]), 'NuGet reports no vulnerable or deprecated package.');
  table('Packages with a newer release', ['Package', 'Resolved', 'Latest', 'Kind', 'Projects'],
    newer.map(row => [row.id, row.version, row.latest, row.direct ? 'direct' : 'transitive', join(row.projects)]), 'Every package is current.');
  table('Pinned versions', ['Pin', 'Version'], versions);
  table('Workflow actions and toolchains', ['Action or toolchain', 'Pinned', 'Latest release', 'Workflows'],
    actions.map(row => [row.name, row.version, row.latest ?? '', join(row.files)]));
  table('Browser check packages', ['Package', 'Pinned', 'Latest'], browser);
  table('Resolved NuGet packages', ['Package', 'Resolved', 'Latest', 'Kind', 'Projects'],
    restored.map(row => [row.id, row.version, row.latest ?? row.version, row.direct ? 'direct' : 'transitive', join(row.projects)]),
    'No restored packages.');
  sections.push(restored.length + ' restored packages, ' + newer.length + ' with a newer release, ' + flagged.length + ' with findings.');
  return sections.join('\n\n') + '\n';
}

function command(tool, args) {
  return execFileSync(tool, args, {encoding: 'utf8', maxBuffer: 64 * 1024 * 1024, stdio: ['ignore', 'pipe', 'inherit']});
}

function inventory(target, run = command) {
  return ['', '--outdated', '--vulnerable', '--deprecated'].map(filter => {
    const args = ['package', 'list', '--project', target, '--include-transitive', '--format', 'json'];
    if (filter) args.push('--no-restore', filter);
    const listing = JSON.parse(run('dotnet', args));
    if (!listing.projects?.length || listing.problems?.some(item => item.level?.toLowerCase() === 'error')) {
      throw new Error('Incomplete NuGet report for ' + target + ' ' + filter + ': ' + JSON.stringify(listing.problems));
    }
    return listing;
  });
}

function latest(name) {
  try {
    if (!name.includes('/')) return command('npm', ['view', name, 'version']).trim();
    const refs = command('git', ['ls-remote', '--tags', 'https://github.com/' + name]);
    return [...refs.matchAll(/refs\/tags\/(v\d+(?:\.\d+)*)$/gm)].map(match => match[1])
      .sort((a, b) => a.localeCompare(b, 'en', {numeric: true})).at(-1) ?? '';
  } catch {
    console.warn('Cannot look up the latest release of ' + name);
    return '';
  }
}

function report(offline = false) {
  const targets = ['BookProof.slnx', ...singleView()];
  const restored = packages(targets.flatMap(target => inventory(target)));
  const versions = pins(read('Directory.Build.props'), json('global.json').sdk);
  const actions = tools(Object.fromEntries(globSync('.github/workflows/*.yml').map(file => [basename(file), read(file)])));
  for (const action of actions) if (!offline && action.name.includes('/')) action.latest = latest(action.name);
  const browser = Object.entries(json('tests/browser/package.json').devDependencies)
    .map(([name, version]) => [name, version, offline ? '' : latest(name)]);
  return {markdown: render(restored, versions, actions, browser), failed: restored.some(row => row.findings.size)};
}

if (require.main === module) {
  const args = process.argv.slice(2);
  const result = report(args.includes('--offline'));
  if (args.includes('--output')) writeFileSync(args[args.indexOf('--output') + 1], result.markdown);
  else process.stdout.write(result.markdown);
  if (args.includes('--fail-on-findings') && result.failed) process.exitCode = 1;
}

module.exports = {inventory, packages, pins, render, singleView, tools};
