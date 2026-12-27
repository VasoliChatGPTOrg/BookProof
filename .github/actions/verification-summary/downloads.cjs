'use strict';
const {copyFile, readdir, stat, writeFile} = require('node:fs/promises');
const runtimes = require('../../../build/desktop-runtimes.json');
const targets = [...runtimes, 'android-apk', 'ios-simulator-app', 'browser'];

function version(source, manifest) {
  if (manifest.commit !== source.head_sha || !/^\d+\.\d+\.\d+\.\d+$/.test(manifest.version) ||
      Number(manifest.version.split('.')[3]) !== source.run_number) throw Error('Wrong build or commit');
  return manifest.version;
}

function downloads(files) {
  return targets.map(target => {
    const file = files.find(item => item.name === 'BookProof-' + target && !item.expired && item.size_in_bytes > 0);
    if (!file) throw Error('Missing download for ' + target);
    return {target, id: file.id};
  });
}

// #703. Record the upstream attempt before record() hashes the entire inventory.
async function recordOrigin({id, run_attempt, run_number, head_sha}, folder = 'artifacts/release-composition') {
  if (![id, run_attempt, run_number].every(value => Number.isSafeInteger(value) && value > 0) ||
      !/^[a-f0-9]{40}$/.test(head_sha)) throw Error('Missing Checks run identity');
  await writeFile(folder + '/checks-origin.json', JSON.stringify({id, run_attempt, run_number, head_sha}) + '\n');
}

async function summarize({github, context, core}, build) {
  const source = context.payload.workflow_run;
  for (const rid of runtimes) {
    const folder = 'desktop/BookProof-' + rid;
    const name = 'BookProof-Full-' + rid + '.json';
    const file = (await readdir(folder)).find(item => item.startsWith('BookProof-' + build + '-' + rid + '.') &&
      /\.(exe|zip|tar\.gz)$/.test(item));
    if (!file || !(await stat(folder + '/' + file)).size) throw Error('Missing application for ' + rid);
    await copyFile(folder + '/' + name, 'artifacts/release-composition/' + name);
  }
  await recordOrigin(source);
  await require('./release.cjs').record({context: {...context, repo: context.repo, sha: source.head_sha}, core}, build);
  const files = await github.paginate(github.rest.actions.listWorkflowRunArtifacts,
    {...context.repo, run_id: context.runId, per_page: 100});
  core.summary.addHeading('BookProof ' + build);
  for (const {target, id} of downloads(files)) {
    core.summary.addLink(target, context.serverUrl + '/' + process.env.GITHUB_REPOSITORY +
      '/actions/runs/' + context.runId + '/artifacts/' + id).addBreak();
  }
  await core.summary.write();
}

module.exports = {version, downloads, summarize, targets, recordOrigin};
