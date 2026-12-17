'use strict';

const {test} = require('node:test');
const assert = require('node:assert/strict');
const {existsSync, readFileSync} = require('node:fs');
const {join} = require('node:path');

const root = join(__dirname, '../../..');

// #667. A fresh workspace must find both the tool probes and the native capture command.
test('workspace instructions require preflight and a GUI review loop', () => {
  const instructions = readFileSync(join(root, 'AGENTS.md'), 'utf8');
  assert.ok(instructions.includes('python3 scripts/preflight.py'));
  assert.ok(instructions.includes('USER ACTION REQUIRED'));
  assert.ok(instructions.includes('dotnet run --project tests/BookProof.App.Tests -c Release -- --capture-gui'));
  assert.ok(existsSync(join(root, '.agents/skills/bookproof-gui-workflow/SKILL.md')));
  assert.ok(existsSync(join(root, 'docs/downloads/coding-skills/bookproof-gui-workflow.zip')));
});
