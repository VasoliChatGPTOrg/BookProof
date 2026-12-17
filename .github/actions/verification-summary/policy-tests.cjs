// #666. Node supplies both the console reporter and the per-file totals.
const {run} = require('node:test');
const {spec} = require('node:test/reporters');
const {globSync} = require('node:fs');
const {basename, relative} = require('node:path');

module.exports = async (core, files = globSync('.github/actions/verification-summary/*.test.cjs')) => {
  if (!files.length) throw new Error('No policy test files found');
  const tests = run({files});
  const columns = ['Suite', 'Passed', 'Failed', 'Skipped', 'Cancelled', 'Todo', 'Total'];
  const rows = [columns.map(data => ({data, header: true}))];
  let passed = false;
  tests.on('test:summary', ({file, counts, success}) => {
    rows.push([file ? basename(file, '.test.cjs') : 'Total',
      ...[counts.passed, counts.failed, counts.skipped, counts.cancelled, counts.todo, counts.tests].map(String)]);
    if (!file) passed = success && counts.passed > 0;
  });
  tests.on('test:fail', ({file, line, name, details}) => {
    core.error(`${name}: ${details.error?.message}`, {file: file && relative(process.cwd(), file), startLine: line});
  });
  for await (const chunk of tests.compose(spec)) process.stdout.write(chunk);
  if (!passed) core.setFailed('Repository policy tests failed or none passed.');
  await core.summary.addHeading('Repository policy tests', 2).addTable(rows).write();
};
