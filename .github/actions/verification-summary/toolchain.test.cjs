// #666, #667. Keep the repository checks on GitHub Script, Node and the .NET SDK.
const test = require('node:test');
const assert = require('node:assert/strict');
const {execFileSync} = require('node:child_process');
const {globSync, readFileSync} = require('node:fs');

test('no first-party Python scripts are tracked', () => {
  const scripts = execFileSync('git', ['ls-files', '--', '*.py', '*.pyw', '*.pyz'], {encoding: 'utf8'});
  assert.equal(scripts, '');
});

test('workflows and runner provisioning do not require Python', () => {
  const paths = globSync(['.github/workflows/*.{yaml,yml}', '.github/actions/**/action.{yaml,yml}', 'scripts/runners/*.ps1']);
  assert.ok(paths.includes('scripts/runners/Setup-RunnerVMs.ps1') || paths.includes('scripts\\runners\\Setup-RunnerVMs.ps1'));
  for (const file of paths)
    assert.doesNotMatch(readFileSync(file, 'utf8'), /\bpython(?:3(?:\.\d+)?)?\b/i, file);
});
