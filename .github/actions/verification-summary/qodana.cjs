// #543. Only the full-source Qodana scan has a decreasing allowance.
const {read, annotate} = require('./sarif.cjs');

function policy(count, value, writer) {
  const text = value?.trim();
  if (text && (!/^\d+$/.test(text) || !Number.isSafeInteger(Number(text))))
    throw new Error('Invalid QODANA_BASELINE count');
  const baseline = text ? Number(text) : null;
  const limit = baseline === null ? null : Math.max(10, baseline - (writer ? 100 : 0));
  const passed = limit === null || count <= limit;
  const record = writer && passed && (baseline === null || count <= baseline) ? String(count) : '';
  return {limit, passed, record};
}

async function publish(core, {REPORT, BASELINE, WRITER}) {
  const {results} = read(REPORT);
  const count = results.length;
  const {limit, passed, record} = policy(count, BASELINE, WRITER === 'true');
  for (const result of results.slice(0, 200)) annotate(core, result, passed ? 'warning' : 'error');
  if (count > 0 && count <= 10) core.warning(`${count} tolerated Qodana findings must still be fixed.`);
  if (!passed) core.setFailed(`Qodana found ${count} problems. At most ${limit} are allowed.`);
  core.setOutput('count', count);
  core.setOutput('record', record);
  await core.summary.addHeading('Qodana · full source', 2)
    .addTable([['Findings', 'Allowed', 'New baseline', 'Outcome'].map(data => ({data, header: true})),
      [String(count), String(limit ?? 'Initial scan'), record || 'Unchanged', passed ? 'Passed' : 'Failed']]).write();
}

module.exports = {policy, publish};
