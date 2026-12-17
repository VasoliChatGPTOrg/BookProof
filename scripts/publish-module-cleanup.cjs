'use strict';

// #666. Publish only the verified changes for the original module inputs, even as other runners push.
const {execFileSync} = require('node:child_process');
const {readFileSync, readdirSync, lstatSync} = require('node:fs');
const {join, posix} = require('node:path');
const {snapshot} = require('./module-plan.cjs');
const policy = require('../tools/BookProof.CodeMetrics/cleanup.json');

function eligible(path) {
  const parts = path.split('/');
  const name = parts.at(-1);
  if (!['src', 'tests', 'tools'].includes(parts[0]) || parts.some(part => ['external', 'bin', 'obj'].includes(part))) return false;
  if (parts[0] === 'src' && name.endsWith('.axaml')) return true;
  return name.endsWith('.cs') && !policy.sharedExceptions.includes(name) &&
    !policy.generatedSuffixes.some(suffix => name.toLowerCase().endsWith(suffix));
}

function stage(git, directory, entry) {
  const markers = readdirSync(directory).filter(file => file.endsWith('.ready'));
  if (!markers.length) throw new Error('No verified cleanup markers');
  for (const marker of markers) {
    const file = join(directory, marker);
    const patch = file.slice(0, -6) + '.patch';
    if (!['source.ready', 'tests.ready'].includes(marker) || !lstatSync(file).isFile() ||
        readFileSync(file, 'utf8') !== 'verified\n' || !lstatSync(patch).isFile()) throw new Error('Invalid marker: ' + marker);
    const projects = marker === 'source.ready' ? [entry] : entry.tests;
    const roots = projects.map(item => posix.dirname(item.project) + '/');
    git('apply', '--check', '--index', patch);
    git('apply', '--index', patch);
    const changes = git('diff', '--cached', '--name-status', '--no-renames', '-z', 'HEAD').split('\0');
    for (let i = 0; i < changes.length - 1; i += 2) {
      const path = changes[i + 1];
      if (changes[i] !== 'M' || !eligible(path) || !roots.some(root => path.startsWith(root))) {
        throw new Error('Cleanup touched an excluded path: ' + path);
      }
    }
    if (changes.length < 3 || git('diff', '--cached', '--summary')) throw new Error('Empty cleanup or mode change');
    git('diff', '--cached', '--check');
  }
}

function publish(root, directory, owner, ref, sha) {
  const git = (...args) => execFileSync('git', args, {cwd: root, encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe']});
  if (!ref.startsWith('refs/heads/') || !/^(?:[a-f0-9]{40}|[a-f0-9]{64})$/.test(sha) ||
      git('rev-parse', 'HEAD').trim() !== sha || git('status', '--porcelain', '--untracked-files=no')) {
    throw new Error('Publishing requires a clean original branch checkout');
  }
  git('check-ref-format', ref);
  const moduleAt = revision => snapshot(root, revision).modules.find(entry => entry.id === owner);
  const original = moduleAt(sha);
  if (!original) throw new Error('Unknown module ' + owner);
  stage(git, join(directory, owner), original);
  git('config', 'user.name', 'BookProof AutoFix');
  git('config', 'user.email', '41898282+github-actions[bot]@users.noreply.github.com');
  git('commit', '-m', 'Apply verified cleanup for ' + owner);
  const correction = git('rev-parse', 'HEAD').trim();
  for (let attempt = 0; attempt < 8; attempt++) {
    git('fetch', '--no-tags', 'origin', ref);
    const tip = git('rev-parse', 'FETCH_HEAD').trim();
    git('merge-base', '--is-ancestor', sha, tip);
    if (moduleAt(tip)?.fingerprint !== original.fingerprint) return 'Inputs changed. The newer build owns cleanup for ' + owner;
    if (tip !== sha) {
      git('checkout', '--detach', tip);
      git('cherry-pick', correction);
    }
    try {
      git('push', 'origin', 'HEAD:' + ref);
      return 'Published ' + git('rev-parse', 'HEAD').trim() + ' for ' + owner;
    } catch (error) {
      if (git('ls-remote', '--exit-code', 'origin', ref).split(/\s/)[0] === tip) throw error;
    }
  }
  throw new Error('Branch kept advancing during cleanup publication');
}

module.exports = {publish, eligible};
