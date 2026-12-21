// #666. Retain a useful success and any newer failure for main, integration rehearsals and cleanup reviews independently.
const {globSync, readFileSync} = require('node:fs');
const {setTimeout: delay} = require('node:timers/promises');
const failures = new Set(['failure', 'timed_out', 'startup_failure', 'action_required']);

function activeWorkflows() {
  const paths = globSync('.github/workflows/*.{yml,yaml}').filter(path => {
    const triggers = readFileSync(path, 'utf8').match(/^on: *\n((?:[ \t#].*\n|\n)*)/m)?.[1];
    const keys = [...(triggers ?? '').matchAll(/^  ([\w-]+):/gm)];
    return keys.length !== 1 || keys[0][1] !== 'workflow_call';
  });
  if (!paths.includes('.github/workflows/clean-builds.yml')) throw Error('Cannot verify active workflows');
  return new Set(paths);
}

function protectedIds(current, value = '') {
  const ids = [String(current), ...value.split(/[,\s]+/).filter(Boolean)];
  if (ids.some(id => !/^[1-9]\d*$/.test(id) || !Number.isSafeInteger(Number(id)))) {
    throw Error('Invalid run ID in BOOKPROOF_KEEP_RUNS or current run');
  }
  return new Set(ids.map(Number));
}

const marked = (run, keep) => keep.has(run.id) || /\[keep\]/i.test(run.display_title);

function candidates(runs, keep, active) {
  const finished = runs.filter(run => run.status === 'completed').sort((a, b) =>
    a.workflow_id - b.workflow_id || b.run_number - a.run_number);
  const groups = Map.groupBy(finished, run => {
    const path = run.path?.split('@')[0];
    if (path?.startsWith('.github/workflows/') && !active.has(path)) return null;
    const kind = /\[cleanup-review\]/i.test(run.display_title) ? 'cleanup'
      : run.event === 'workflow_dispatch' && /\[verify-only\]/i.test(run.display_title) ? 'verification' : 'regular';
    return run.workflow_id + ':' + kind;
  });
  groups.delete(null);
  const retained = new Set(keep);
  for (const group of groups.values()) {
    const main = group.filter(run => run.head_branch === 'main');
    const history = main.some(run => run.conclusion === 'success' || failures.has(run.conclusion)) ? main : group;
    const success = history.find(run => run.conclusion === 'success');
    const failure = history.find(run => failures.has(run.conclusion));
    if (success) retained.add(success.id);
    if (failure && (!success || failure.run_number > success.run_number)) retained.add(failure.id);
  }
  return finished.filter(run => !marked(run, retained));
}

function oldReleases(releases) {
  return releases.filter(item => !item.draft && /^(build-|windows-test-)/.test(item.tag_name))
    .sort((a, b) => b.created_at.localeCompare(a.created_at)).slice(3);
}

async function existing(request, parameters) {
  try {
    return (await request(parameters)).data;
  } catch (error) {
    if (error.status !== 404) throw error;
    return null;
  }
}

async function clean({github, context, core}, apply, extra, pause = delay) {
  const keep = protectedIds(context.runId, extra);
  const active = activeWorkflows();
  const {actions, repos} = github.rest;
  const list = endpoint => github.paginate(endpoint, {...context.repo, per_page: 100});
  const runs = new Map((await list(actions.listWorkflowRunsForRepo)).map(run => [run.id, run]));
  const rows = [['Resource', 'Eligible', 'Deleted'].map(data => ({data, header: true}))];

  async function remove(label, items, endpoint, verify) {
    let eligible = 0;
    let deleted = 0;
    for (const [parameters, original] of items) {
      const args = {...context.repo, ...parameters};
      if (!(await verify(args, original))) continue;
      eligible++;
      core.info(`${apply ? 'Deleting' : 'Would delete'} ${label} ${JSON.stringify(parameters)}`);
      if (!apply || await existing(endpoint, args) === null) continue;
      deleted++;
      await pause(1000);
    }
    rows.push([label, String(eligible), String(deleted)]);
  }

  const expired = candidates([...runs.values()], keep, active).map(run => [{run_id: run.id}, run]);
  await remove('Runs', expired, actions.deleteWorkflowRun, async (args, run) => {
    const current = apply ? await existing(actions.getWorkflowRun, args) : run;
    return current?.status === 'completed' && current.workflow_id === run.workflow_id &&
      current.run_attempt === run.run_attempt && !marked(current, keep);
  });

  const artifacts = await list(actions.listArtifactsForRepo);
  await remove('Artifacts', artifacts.map(item => [{artifact_id: item.id}, item]), actions.deleteArtifact, async (_, item) => {
    const run_id = item.workflow_run?.id;
    return run_id && !keep.has(run_id) && !runs.has(run_id) &&
      await existing(actions.getWorkflowRun, {...context.repo, run_id}) === null;
  });

  const releases = oldReleases(await list(repos.listReleases)).map(item => [{release_id: item.id}, item]);
  await remove('Releases', releases, repos.deleteRelease, async (args, release) => {
    const current = apply ? await existing(repos.getRelease, args) : release;
    return current && !current.draft && current.tag_name === release.tag_name;
  });
  await core.summary.addHeading(apply ? 'CI retention' : 'CI retention preview', 2).addTable(rows).write();
}

module.exports = {activeWorkflows, protectedIds, candidates, oldReleases, clean};
