// #235. Exercise only a disposable extracted release on a native macOS runner.
const assert = require('node:assert/strict');
const {spawnSync} = require('node:child_process');
const {existsSync, mkdtempSync, readFileSync, realpathSync, rmSync, unlinkSync, writeFileSync} = require('node:fs');
const {join} = require('node:path');
const {tmpdir} = require('node:os');

function invoke(command, args, input) {
  const result = spawnSync(command, args, {encoding: 'utf8', input, timeout: 45000});
  if (result.error) throw result.error;
  assert.equal(result.signal, null, command);
  return result;
}

function checked(command, args) {
  const result = invoke(command, args);
  assert.equal(result.status, 0, result.stderr);
  return result.stdout.trim();
}

function verify(path, version) {
  assert.equal(process.platform, 'darwin', 'Native macOS is required for distribution verification');
  const directory = realpathSync(path);
  const app = join(directory, 'BookProof.app');
  const plist = join(app, 'Contents', 'Info.plist');
  const metadata = readFileSync(plist);
  const field = key => checked('plutil', ['-extract', key, 'raw', '-o', '-', plist]);
  assert.equal(field('BookProofBuildVersion'), version);
  assert.equal(field('CFBundleShortVersionString') + '.' + field('CFBundleVersion'), version);
  const attribute = 'com.apple.quarantine';
  const quarantined = () => Boolean(invoke('xattr', ['-pr', attribute, app]).stdout.trim());
  checked('xattr', ['-wr', attribute, '0083;' + Math.floor(Date.now() / 1000).toString(16) + ';BookProof verification;', app]);
  const temporary = mkdtempSync(join(tmpdir(), 'bookproof-native-report-'));
  const report = join(temporary, 'verification.json');
  const args = ['--verify-distribution', report];
  const launcher = [join(directory, 'BookProof.sh'), ...args];
  const interactive = () => invoke('/usr/bin/script', ['-q', '/dev/null', '/bin/sh', ...launcher], 'y\n');
  function checkReport() {
    const result = JSON.parse(readFileSync(report, 'utf8'));
    assert.equal(result.Version, version);
    assert.equal(realpathSync(result.ApplicationDirectory), directory);
    unlinkSync(report);
    return result;
  }
  try {
    try {
      writeFileSync(plist, Buffer.concat([metadata, Buffer.from('\n')]));
      assert.notEqual(interactive().status, 0);
      assert.ok(!existsSync(report) && quarantined(), 'Tampered bundle passed verification');
    } finally {
      writeFileSync(plist, metadata);
    }
    assert.notEqual(invoke('/bin/sh', launcher).status, 0);
    assert.ok(!existsSync(report) && quarantined(), 'Launch without interactive consent');
    const allowed = interactive();
    assert.equal(allowed.status, 0, allowed.stderr);
    checkReport();
    assert.ok(!quarantined(), 'Approved copy still quarantined');
    checked('/bin/sh', launcher);
    checkReport();
    checked('open', ['-W', '-n', app, '--args', ...args]);
    return checkReport();
  } finally {
    rmSync(temporary, {recursive: true, force: true});
  }
}

if (require.main === module) {
  const [directory, flag, version] = process.argv.slice(2);
  assert.ok(directory && flag === '--version' && version, 'Expected <directory> --version <version>');
  console.log(JSON.stringify(verify(directory, version), null, 2));
}
