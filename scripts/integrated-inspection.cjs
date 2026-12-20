'use strict';

// #670, run 2372. The integrated solution holds the application, its tests, the repository tools and the shared test
// fixture projects. Module tests consume those fixtures and are not in that solution, so its solution-wide inspection
// reported 88 fixture members as unused or over-visible. Integrated Qodana reported none of them and keeps its
// configuration; the whole-solution review (code-quality-review.yml) has every consumer and keeps the rules for every
// project. This script serves the integrated inspection only and is not an input of module verification.
const {writeFileSync} = require('node:fs');
const {join, posix} = require('node:path');
const {downstream, inputs} = require('./scoped-quality.cjs');

const settingsFile = path => path + '/' + posix.basename(path) + '.csproj.DotSettings';

// Integration-owned project directories that module packages declare as test inputs.
function fixtures({modules, paths}) {
  const owned = new Set(modules.flatMap(item => [item, ...item.tests]).map(item => posix.dirname(item.project)));
  const shared = modules.flatMap(item => item.inputs ?? [])
    .filter(path => path.startsWith('tests/'))
    .map(path => path.split('/').slice(0, 2).join('/'))
    .filter(path => !owned.has(path) && paths.includes(path + '/' + posix.basename(path) + '.csproj'));
  return [...new Set(shared)].sort();
}

// InspectCode has no path-scoped rule exclusion, so a project settings layer takes the usage rules out of these
// producers. The files are written for one inspection, never replace an existing file and are never committed.
function scope(root) {
  const rows = downstream.map(rule => '\t<s:String x:Key="/Default/CodeInspection/Highlighting/InspectionSeverities/=' +
    rule.replaceAll('.', '_002E') + '/@EntryIndexedValue">DO_NOT_SHOW</s:String>\n').join('');
  const text = '<wpf:ResourceDictionary xml:space="preserve" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" ' +
    'xmlns:s="clr-namespace:System;assembly=mscorlib" xmlns:wpf="http://schemas.microsoft.com/winfx/2006/xaml/presentation">\n' +
    rows + '</wpf:ResourceDictionary>\n';
  const projects = fixtures(inputs(root));
  for (const path of projects) writeFileSync(join(root, settingsFile(path)), text, {flag: 'wx'});
  return projects;
}

module.exports = {fixtures, scope, settingsFile};
if (require.main === module) console.log('Usage rules left to the whole-solution review in: ' + scope(process.cwd()).join(', '));
