// #666, #667, #675. Keep first-party development and distribution on GitHub Script, Node and the .NET SDK.
const test = require('node:test');
const assert = require('node:assert/strict');
const {execFileSync} = require('node:child_process');
const {readFileSync} = require('node:fs');

const dependency = /^(?:pyproject\.toml|pipfile(?:\.lock)?|poetry\.lock|uv\.lock|requirements(?:[-.][^/]*)?\.txt|\.python-version)$/i;
const runtime = /\b(?:pythonw?|pypy|pip)(?:[23](?:\.\d+)?)?\b|\b(?:pipenv|poetry|uvx)\b|\buv\s+(?:run|sync|pip)\b|\bpy(?:\.exe)?\s+(?:-|[^\s]+\.py\b)/i;

function prohibited(file) {
  return /\.(?:py[wi]?|pyz)$/i.test(file) || dependency.test(file.split('/').at(-1));
}

function tooling(file) {
  return /^\.github\/(?:workflows\/[^/]+|actions\/.*\/action)\.ya?ml$/i.test(file) ||
    /\.(?:sh|bash|ps1|psm1|cmd|bat|props|targets|proj|csproj|fsproj|vbproj|pubxml|mjs|js|cjs)$/i.test(file) ||
    /(?:^|\/)(?:package\.json|Dockerfile|Makefile)$/i.test(file);
}

test('tracked tooling has no Python source, dependencies or invocations', () => {
  // Git lists submodule pins without traversing the third-party repositories.
  const files = execFileSync('git', ['ls-files', '-z'], {encoding: 'utf8', maxBuffer: 16 * 1024 * 1024}).split('\0');
  assert.ok(files.includes('scripts/runners/Setup-RunnerVMs.ps1'));
  assert.deepEqual(files.filter(prohibited), []);
  for (const file of files.filter(tooling)) {
    if (file !== '.github/actions/verification-summary/toolchain.test.cjs')
      assert.doesNotMatch(readFileSync(file, 'utf8'), runtime, file);
  }
});

// #675. Cover the release wrappers and build hooks outside workflow YAML.
test('the toolchain gate detects Python across development, packaging and release', () => {
  for (const file of ['tools/check.PY', 'tests/ci/task.pyw', 'scripts/build.pyz', 'pyproject.toml',
    'tools/requirements-dev.txt', 'scripts/uv.lock', 'Pipfile.lock'])
    assert.ok(prohibited(file), file);
  for (const [file, command] of [
    ['.github/workflows/build.yml', 'uses: actions/setup-python@v6'],
    ['.github/actions/platform/action.yaml', 'run: pip3 install wheel'],
    ['scripts/publish.ps1', 'py -3 package.py'],
    ['scripts/packaging/launcher.sh', '#!/usr/bin/env python3.13'],
    ['Directory.Build.targets', '<Exec Command="uv run build.py" />'],
    ['build/Browser.proj', '<Exec Command="python3 scripts/publish_browser.py" />'],
    ['Properties/PublishProfiles/Desktop.pubxml', '<Exec Command="python pack.py" />'],
    ['scripts/module.cjs', "execFileSync('python.exe', args)"]
  ]) {
    assert.ok(tooling(file), file);
    assert.match(command, runtime);
  }
  assert.equal(prohibited('docs/python.md'), false);
  assert.equal(tooling('docs/README.md'), false);
  assert.doesNotMatch('dotnet test && node scripts/pipeline.cjs', runtime);
});
