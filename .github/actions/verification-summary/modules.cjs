// #666, #670. Use Actions conclusions for the gate and step evidence for the breakdown.
const suffix = ' / Cleanup, quality, tests and package';
const verification = 'Clean, inspect, build and test the module';
const receipt = 'Verify cached package and its tested dependencies';

function outcome(job) {
  if (!job) return 'Not scheduled';
  if (job.conclusion !== 'success') return job.conclusion ?? job.status;
  const step = name => job.steps?.find(item => item.name === name)?.conclusion;
  if (step(verification) === 'success') return 'Passed';
  if (step(verification) === 'skipped' && step(receipt) === 'success') return 'Verified cache';
  return 'No fresh evidence';
}

module.exports = async ({github, context, core}, ids, results) => {
  // A missing, skipped or failed dependency must stop promotion even when the reporting API is unavailable.
  if (results.length < 2 || results.some(result => result !== 'success')) {
    core.setFailed('Module verification is incomplete. The package composition cannot be promoted.');
  }
  const jobs = await github.paginate(github.rest.actions.listJobsForWorkflowRunAttempt, {
    ...context.repo, run_id: context.runId, attempt_number: Number(process.env.GITHUB_RUN_ATTEMPT), per_page: 100
  });
  const byId = new Map(jobs.filter(job => job.name.endsWith(suffix))
    .map(job => [job.name.slice(0, -suffix.length), job]));
  const rows = ids.map(id => {
    const job = byId.get(id);
    const state = outcome(job);
    const link = job ? `${context.serverUrl}/${context.repo.owner}/${context.repo.repo}/actions/runs/${context.runId}/job/${job.id}` : '';
    const duration = job?.completed_at && job.started_at ? (Date.parse(job.completed_at) - Date.parse(job.started_at)) / 1000 : null;
    const label = id.replace(/^BookProof\.Module\./, '');
    return [link ? `<a href="${link}">${label}</a>` : label, state,
      duration == null ? '—' : `${Math.floor(duration / 60)}m ${duration % 60}s`];
  });
  const states = Map.groupBy(rows, row => row[1]);
  const totals = Array.from(states, ([state, entries]) => `${state} · ${entries.length}`);
  await core.summary.addHeading('Module verification', 2).addRaw(totals.join(' | '), true)
    .addTable([['Module', 'Outcome', 'Elapsed'].map(data => ({data, header: true})), ...rows]).write();
};
