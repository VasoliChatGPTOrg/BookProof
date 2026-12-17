// #543, #670. The same zero-finding policy applies before packaging and in Actions.
const fs = require('node:fs');

const object = value => value !== null && typeof value === 'object' && !Array.isArray(value);

function analyze(report) {
  if (report?.version !== '2.1.0' || !Array.isArray(report.runs) || !report.runs.length)
    throw new Error('Expected SARIF 2.1.0 with analysis runs');
  const results = report.runs.flatMap(run => {
    if (!object(run?.tool?.driver) || !Array.isArray(run.results) || !run.results.every(object))
      throw new Error('Invalid SARIF run or missing results');
    if (run.invocations !== undefined && (!Array.isArray(run.invocations) ||
        run.invocations.some(item => item?.executionSuccessful !== true)))
      throw new Error('Analysis did not complete successfully');
    return run.results;
  });
  const errors = results.filter(item => item.level === 'error').length;
  const warnings = results.filter(item => item.level === 'warning').length;
  return {results, errors, warnings, other: results.length - errors - warnings};
}

function read(file) {
  return analyze(JSON.parse(fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, '')));
}

function annotate(core, result, severity = 'error') {
  const location = result.locations?.[0]?.physicalLocation;
  const file = location?.artifactLocation?.uri?.replace(/^(\.\.\/)+/, '');
  const startLine = location?.region?.startLine;
  const message = String(result.message?.text ?? result.message?.markdown ?? '').trim().replace(/\s+/g, ' ');
  core[severity](`${result.ruleId ?? 'Finding'}: ${message}`.trim(), {file, startLine});
}

function reports({PACKAGE_ID, ANALYZER, REPORT}) {
  if (!PACKAGE_ID) {
    const files = fs.globSync(REPORT);
    return (files.length ? files : [null]).map(file => ['Solution', ANALYZER, file]);
  }
  const root = `.bookproof/module-reports/${PACKAGE_ID}`;
  return ['source', 'tests'].flatMap(scope => [
    [scope, 'InspectCode', `${root}/${scope}.sarif`],
    [scope, 'Qodana', `${root}/${scope}/qodana.sarif.json`],
    [scope, 'CodeQL', `${root}/${scope}/codeql.sarif`]
  ]);
}

async function publish(core, inputs) {
  const header = ['Scope', 'Analyzer', 'Errors', 'Warnings', 'Notes / other', 'Total', 'Outcome'];
  const rows = [header.map(data => ({data, header: true}))];
  for (const [scope, name, file] of reports(inputs)) {
    if (scope === 'source' && /^[a-f0-9]{40}$/.test(inputs.RETESTED_SOURCE)) {
      rows.push([scope, name, '—', '—', '—', '—', 'Reused ' + inputs.RETESTED_SOURCE.slice(0, 12)]);
      continue;
    }
    if (!file || !fs.existsSync(file)) {
      rows.push([scope, name, '—', '—', '—', '—', 'No report']);
      continue;
    }
    try {
      const {results, errors, warnings, other} = read(file);
      rows.push([scope, name, ...[errors, warnings, other, results.length].map(String), results.length ? 'Failed' : 'Passed']);
      for (const result of results.slice(0, 200)) annotate(core, result);
    } catch (error) {
      core.error(`${file}: ${error.message}`);
      rows.push([scope, name, '—', '—', '—', '—', 'Invalid']);
    }
  }
  if (rows.slice(1).some(row => row.at(-1) !== 'Passed' && !row.at(-1).startsWith('Reused ')))
    core.setFailed('Required analysis has findings or incomplete evidence.');
  await core.summary.addHeading('Static analysis', 2).addTable(rows).write();
}

module.exports = {analyze, publish, read, annotate};

if (require.main === module) {
  const count = read(process.argv[2]).results.length;
  console.log(`SARIF findings: ${count}`);
  if (count) process.exitCode = 1;
}
