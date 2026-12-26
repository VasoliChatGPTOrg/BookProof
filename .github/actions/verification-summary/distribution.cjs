// #628, #673. Bind each desktop distribution to the workflow commit, including retries of a draft.
const {readFile, stat} = require('node:fs/promises');
const {createHash} = require('node:crypto');
const {join} = require('node:path');
const runtimes = require('../../../build/desktop-runtimes.json');

function names(version, runtime) {
  if (!runtimes.includes(runtime)) throw new Error('Unsupported desktop runtime ' + runtime);
  const stem = 'BookProof-' + version + '-' + runtime;
  if (runtime.startsWith('win-')) return [stem + '.exe'];
  const archive = stem + (runtime.startsWith('linux-') ? '.tar.gz' : '.zip');
  return [archive, archive + '.sha256'];
}

// #670, #675. Only the current successful main review for this exact commit can authorize a draft.
async function requireSourceReview(github, {repo, sha}) {
  const api = github.rest.actions;
  const {data: {workflow_runs: [review]}} = await api.listWorkflowRuns({
    ...repo, workflow_id: 'code-quality-review.yml', branch: 'main', head_sha: sha, per_page: 1
  });
  if (review?.head_sha !== sha || review.head_branch !== 'main' || review.conclusion !== 'success' ||
      !['schedule', 'workflow_dispatch'].includes(review.event))
    throw Error('Run Open code quality review on main and wait for success at ' + sha);
  const {data: {jobs}} = await api.listJobsForWorkflowRunAttempt({
    ...repo, run_id: review.id, attempt_number: review.run_attempt, per_page: 100
  });
  if (!jobs.some(job => job.name === 'release-evidence' && job.conclusion === 'success' && job.head_sha === sha))
    throw Error('Missing zero-finding release evidence in ' + review.html_url);
}

async function distribute(action, {github, context, core}, env = process.env, directory = 'artifacts/downloads') {
  const {repo, ref, sha, runId} = context;
  const api = github.rest.repos;
  const version = env.BUILD_VERSION;
  if (!/^\d+\.\d+\.\d+\.\d+$/.test(version)) throw new Error('Invalid desktop version');
  if (action === 'prepare') await requireSourceReview(github, context);
  const preview = action === 'preview';
  const tag = preview ? 'windows-test-' + version : ref.startsWith('refs/tags/v') ? ref.slice('refs/tags/'.length) : 'build-' + version;
  const run = 'https://github.com/' + repo.owner + '/' + repo.repo + '/actions/runs/' + runId;

  async function openDraft() {
    let release;
    try {
      release = (await api.getReleaseByTag({...repo, tag})).data;
    } catch (error) {
      if (error.status !== 404) throw error;
      for await (const page of github.paginate.iterator(api.listReleases, {...repo, per_page: 100})) {
        release = page.data.find(item => item.tag_name === tag);
        if (release) break;
      }
    }
    if (release) return release;
    return (await api.createRelease({...repo, tag_name: tag, target_commitish: sha, draft: true,
      name: 'BookProof ' + version, body: 'Built from `' + sha + '`. [Build and tests](' + run + ').'})).data;
  }

  if (preview) {
    const {data} = await api.compareCommits({...repo, base: sha, head: env.DEFAULT_BRANCH});
    const changed = data.files.filter(file => [file.filename, file.previous_filename].some(path => path?.startsWith('.github/workflows/')));
    if (changed.length) throw new Error('Workflow files changed since this build. The verified executable stays on the run.');
  }
  const release = preview || action === 'prepare' ? await openDraft() :
    (await api.getRelease({...repo, release_id: Number(env.RELEASE_ID)})).data;
  if (release.tag_name !== tag) throw new Error('Release ID does not belong to this build');
  const target = release.draft ? release.target_commitish : (await api.getCommit({...repo, ref: tag})).data.sha;
  if (target !== sha) throw new Error('Release belongs to another commit');
  const identity = {...repo, release_id: release.id};
  if (action === 'prepare') return core.setOutput('release_id', release.id);

  async function upload(name) {
    const file = join(directory, name);
    const info = await stat(file);
    if (!info.isFile() || !info.size) throw new Error('Empty or missing package ' + name);
    const previous = release.assets.find(asset => asset.name === name);
    if (!release.draft) {
      if (previous?.state === 'uploaded' && previous.size > 0) return previous;
      throw new Error('Published release is missing ' + name);
    }
    const data = await readFile(file);
    const digest = 'sha256:' + createHash('sha256').update(data).digest('hex');
    if (previous?.state === 'uploaded' && previous.digest === digest) return previous;
    if (previous) await api.deleteReleaseAsset({...repo, asset_id: previous.id});
    const {data: asset} = await api.uploadReleaseAsset({...identity, name, data,
      headers: {'content-type': 'application/octet-stream', 'content-length': data.length}});
    if (asset.state !== 'uploaded' || asset.size !== info.size || (asset.digest && asset.digest !== digest))
      throw new Error('Incomplete release upload for ' + name);
    return asset;
  }

  if (action === 'upload') {
    for (const name of names(version, env.RUNTIME)) await upload(name);
    return;
  }
  if (preview) {
    const asset = await upload(names(version, 'win-x64')[0]);
    if (release.draft) await api.updateRelease({...identity, draft: false, prerelease: true, make_latest: 'false',
      name: 'BookProof ' + version + ' Windows x64 manual test', body: 'Automated checks failed for `' + sha + '`. [View checks](' + run + ').'});
    return core.summary.addLink('Download Windows x64 for manual testing', asset.browser_download_url).write();
  }
  if (action !== 'publish') throw new Error('Unknown distribution step');
  if (env.PACKAGES_RESULT !== 'success') {
    if (!release.draft) throw new Error('Cannot discard a public release');
    await api.deleteRelease(identity);
    throw new Error('Quality gate ended with ' + env.PACKAGES_RESULT + '. Discarded the incomplete draft.');
  }
  const ready = new Set(release.assets.filter(asset => asset.state === 'uploaded' && asset.size > 0).map(asset => asset.name));
  const missing = runtimes.flatMap(runtime => names(version, runtime)).filter(name => !ready.has(name));
  if (missing.length) throw new Error('Missing verified release files: ' + missing.join(', '));
  const published = release.draft ? (await api.updateRelease({...identity, draft: false, make_latest: 'legacy'})).data : release;
  await core.summary.addLink('Download BookProof ' + version, published.html_url).write();
}

// #675. Each distribution must run on a compatible host before it becomes a download.
const hosts = {
  'win-x64': 'windows-latest', 'win-x86': 'windows-latest', 'win-arm64': 'windows-11-arm',
  'linux-x64': 'ubuntu-latest', 'linux-arm64': 'ubuntu-24.04-arm',
  'osx-x64': 'macos-15-intel', 'osx-arm64': 'macos-15'
};
const desktop = runtimes.map(rid => ({rid, host: hosts[rid]}));

module.exports = {desktop, distribute, names};
