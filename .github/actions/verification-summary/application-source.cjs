'use strict';

// #675. A bot-dispatched clean run can finish without a workflow_run notification.
// A recovery operator supplies a build number, never a repository, ref, artifact URL or commit.
async function recover(github, context, number) {
  const {repo, payload, runId} = context;
  const {actions} = github.rest;
  const query = {...repo, branch: 'main'};
  const {data} = await actions.listWorkflowRuns({...query, workflow_id: 'build.yml', status: 'success', per_page: 1});
  const source = data.workflow_runs[0];
  if (!Number.isSafeInteger(number) || number <= 0 || source?.run_number !== number ||
      source.path !== '.github/workflows/build.yml' || source.head_branch !== 'main' ||
      source.head_repository?.id !== payload.repository.id || source.conclusion !== 'success' ||
      source.status !== 'completed' || !source.display_title.startsWith('BookProof checks main build ') ||
      !(source.event === 'push' || (source.event === 'workflow_dispatch' && source.display_title.includes('[verify-only]')))) {
    throw Error('Recovery requires the latest successful main Checks build without publication');
  }

  const title = 'BookProof applications · main ' + number;
  const previous = await github.paginate(actions.listWorkflowRuns,
    {...query, workflow_id: 'applications.yml', created: '>=' + source.created_at, per_page: 100});
  if (previous.some(run => run.id !== runId && run.display_title.split(' [keep]')[0] === title &&
      (run.status !== 'completed' || run.conclusion === 'success'))) {
    throw Error('Applications already running or delivered for this build');
  }
  const {id, run_number, run_attempt, head_sha, html_url} = source;
  return {id, run_number, run_attempt, head_sha, html_url};
}

module.exports = {recover};
