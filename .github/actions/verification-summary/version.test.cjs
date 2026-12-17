// Build version regression cases from tests/ci/test_build_version.py. #666.
const test = require('node:test');
const assert = require('node:assert/strict');
const version = require('./version.cjs');

test('the pipeline sequence and release tag produce one four-part version', () => {
  assert.equal(version('0.3.0', 'refs/heads/main', 101), '0.3.0.101');
  assert.equal(version('2.10.7', '', 0), '2.10.7.0');
  assert.equal(version('0.3.0', 'refs/tags/v2.10.07', 65534), '2.10.7.65534');
});

test('unsafe or unrepresentable versions fail before publish', () => {
  for (const [base, count] of [['1.2', 1], ['1.2.3.4', 1], ['../1.2.3', 1], ['1.2.3', -1],
    ['1.2.3', 65535], ['65535.0.0', 1], ['1..2', 1], ['1.2.3', '1.2']])
    assert.throws(() => version(base, '', count));
  assert.throws(() => version('0.3.0', 'refs/tags/v../1.2.3', 10));
});
