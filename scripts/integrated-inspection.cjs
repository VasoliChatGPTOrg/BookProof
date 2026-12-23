'use strict';

// #670, runs 2372 and 2376. The integrated solution holds the application, its tests, the repository tools and the
// shared test fixture projects. Module tests consume those fixtures and are not in that solution, so its solution-wide
// inspection reported 88 fixture members as unused or over-visible. scripts/scoped-quality.cjs names those producers
// and takes the usage rules out of them in the generated Qodana configuration; this script does the same for
// InspectCode. The whole-solution review (code-quality-review.yml) has every consumer and keeps the rules.
const {writeFileSync} = require('node:fs');
const {join, posix} = require('node:path');
const {downstream, fixtures, inputs} = require('./scoped-quality.cjs');

const settingsFile = path => path + '/' + posix.basename(path) + '.csproj.DotSettings';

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

module.exports = {scope, settingsFile};
if (require.main === module) console.log('Usage rules left to the whole-solution review in: ' + scope(process.cwd()).join(', '));
