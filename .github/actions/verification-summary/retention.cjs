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
    // #675. GitHub hid the applications workflow after cleanup removed its entire skipped history.
    if (!success && !failure && history[0].path === '.github/workflows/applications.yml') retained.add(history[0].id);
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

// #675. A green check or a Windows fallback cannot replace a complete set of downloads.
// Keep the exact source run too, including while the applications workflow is still consuming it.
function protectDownloads(runs, artifacts, keep) {
  const available = new Map();
  for (const file of artifacts) {
    const id = file.workflow_run?.id;
    if (!id || file.expired || !file.size_in_bytes) continue;
    if (!available.has(id)) available.set(id, new Set());
    available.get(id).add(file.name);
  }
  const required = [...require('./downloads.cjs').targets, 'Full-release-composition'];
  const main = runs.filter(run => run.head_branch === 'main');
  const applications = main.filter(run => run.path === '.github/workflows/applications.yml');
  const completed = applications.filter(run => run.conclusion === 'success' &&
    required.every(name => available.get(run.id)?.has('BookProof-' + name)));
  const latest = completed.sort((a, b) => b.run_number - a.run_number)[0];
  if (latest) keep.add(latest.id);
  else {
    // During migration, keep the last integrated build and the newest verified Windows fallback.
    const builds = main.filter(run => run.path === '.github/workflows/build.yml')
      .sort((a, b) => b.run_number - a.run_number);
    const integrated = builds.find(run => {
      const names = available.get(run.id);
      return names && required.every(name => name === 'browser'
        ? [...names].some(file => /^BookProof-[0-9.]+-browser$/.test(file))
        : names.has('BookProof-' + name));
    });
    const windows = builds.find(run => available.get(run.id)?.has('BookProof-win-x64-verified') ||
      available.get(run.id)?.has('BookProof-win-x64'));
    for (const build of [integrated, windows]) if (build) keep.add(build.id);
  }
  // #675. A queued workflow_run may arrive long after its parent. A previous attempt's
  // application cannot acknowledge a newer attempt of checks with the same run number.
  const children = Map.groupBy(applications, run => Number(run.display_title?.match(/· main (\d+)\b/)?.[1]));
  const protectedChild = run => run.status !== 'completed' || marked(run, keep);
  const unknown = children.get(NaN)?.some(protectedChild);
  for (const run of main) {
    if (run.path !== '.github/workflows/build.yml') continue;
    const consumers = children.get(run.run_number) ?? [];
    if (unknown || consumers.some(protectedChild)) keep.add(run.id);
    const expectsDownloads = run.conclusion === 'success' &&
      run.display_title?.startsWith('BookProof checks main build ') &&
      (run.event === 'push' || (run.event === 'workflow_dispatch' && run.display_title.includes('[verify-only]')));
    if (!expectsDownloads) continue;
    const delivered = consumers.some(child => child.status === 'completed' && child.conclusion === 'success' &&
      Date.parse(child.created_at) >= Date.parse(run.updated_at));
    if (!delivered) keep.add(run.id);
  }
}

// #675. Only copy the newest verified composition and newer individual packages from partial
// builds. Use the original build number even when carrying a previous cleanup copy forward.
function moduleCopies(runs, artifacts, eligible, current) {
  const registry = new Set(require('../../../build/modules.json').modules.map(entry => entry.id));
  const latest = new Map();
  for (const file of artifacts) {
    const run = runs.get(file.workflow_run?.id);
    if (!run || run.id === current || run.status !== 'completed' || run.head_branch !== 'main' ||
        file.expired || !file.size_in_bytes) continue;
    let number = run.run_number, key;
    if (run.path === '.github/workflows/build.yml' && ['push', 'workflow_dispatch'].includes(run.event)) {
      if (file.name === 'bookproof-module-composition') key = 'composition';
      else if (file.name.startsWith('module-package-BookProof.Module.')) key = file.name.slice('module-package-'.length);
    } else if (run.path === '.github/workflows/clean-builds.yml') {
      const match = /^verified-(\d+)-(composition|BookProof\.Module\.[\w.]+)\.zip$/.exec(file.name);
      if (!match) continue;
      number = Number(match[1]);
      key = match[2];
    }
    if (key !== 'composition' && !registry.has(key)) continue;
    const previous = latest.get(key);
    if (!previous || previous.number < number || (previous.number === number && previous.id < file.id)) {
      latest.set(key, {key, number, id: file.id, source: run.id, digest: file.digest,
        name: 'verified-' + number + '-' + key + '.zip'});
    }
  }
  const full = latest.get('composition')?.number ?? 0;
  return [...latest.values()].filter(item => (item.key === 'composition' || item.number > full) &&
    eligible.has(item.source));
}

async function inventory({github, context}, extra) {
  const keep = protectedIds(context.runId, extra);
  const {actions, repos} = github.rest;
  const list = endpoint => github.paginate(endpoint, {...context.repo, per_page: 100});
  const runs = new Map((await list(actions.listWorkflowRunsForRepo)).map(run => [run.id, run]));
  const artifacts = await list(actions.listArtifactsForRepo);
  protectDownloads([...runs.values()], artifacts, keep);
  const expired = candidates([...runs.values()], keep, activeWorkflows());
  const copies = moduleCopies(runs, artifacts, new Set(expired.map(run => run.id)), context.runId);
  return {keep, actions, repos, list, runs, artifacts, expired, copies};
}

async function planCopies(api, extra) {
  const {copies} = await inventory(api, extra);
  for (const item of copies) {
    if (!Number.isSafeInteger(item.id) || !Number.isSafeInteger(item.number) || !/^sha256:[0-9a-f]{64}$/.test(item.digest)) {
      throw Error('No verifiable module digest for ' + item.name);
    }
  }
  return copies;
}

async function clean({github, context, core}, apply, extra, pause = delay) {
  const {keep, actions, repos, list, runs, artifacts, expired, copies} = await inventory({github, context}, extra);
  // Recompute immediately before deletion. A new candidate or a changed digest stops cleanup.
  if (apply && copies.length) {
    const saved = await github.paginate(actions.listWorkflowRunArtifacts, {...context.repo, run_id: context.runId, per_page: 100});
    for (const item of copies) {
      if (!item.digest || !saved.some(file => file.name === item.name && !file.expired &&
          file.size_in_bytes > 0 && file.digest === item.digest)) throw Error('Missing verified copy: ' + item.name);
    }
  }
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

  await remove('Runs', expired.map(run => [{run_id: run.id}, run]), actions.deleteWorkflowRun, async (args, run) => {
    const current = apply ? await existing(actions.getWorkflowRun, args) : run;
    return current?.status === 'completed' && current.workflow_id === run.workflow_id &&
      current.run_attempt === run.run_attempt && !marked(current, keep);
  });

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

module.exports = {moduleCopies, planCopies, protectDownloads, activeWorkflows, protectedIds, candidates, oldReleases, clean};
