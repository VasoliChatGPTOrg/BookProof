// #666, #611. Regression: unrelated open upgrades (#513, #516, #518) share the monthly review label.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const review = require('./review.cjs');
const templates = path.resolve(__dirname, '../../ISSUE_TEMPLATE');
const filename = 'code-quality-review.md';
const body = fs.readFileSync(path.join(templates, filename), 'utf8');
const title = 'Code quality review · ';
const label = 'code-quality-review';

function fixture(history, state = 'open') {
  const posts = [];
  const issues = {
    get: async () => ({data: {state, labels: [{name: 'epic'}]}}),
    create: async issue => { posts.push(issue); return {data: {id: 9000, number: 300}}; }
  };
  const github = {
    rest: {issues},
    graphql: async () => ({repository: {issueTemplates: [{filename, title, body, labels: {nodes: [{name: label}]}}]}}),
    paginate: async () => history,
    request: async (_, link) => posts.push(link)
  };
  return {posts, github, context: {repo: {owner: 'VasoliChatGPTOrg', repo: 'BookProof'}}};
}

test('the template retains the review sections, previous review and finding form', () => {
  for (const section of ['Measurements', 'Repetition and ownership', 'Boundaries and dependencies',
    'State, concurrency and data safety', 'Types, contracts and policies', 'User interface and text',
    'Errors and diagnostics', 'Tests', 'Build, dependencies and delivery', 'Performance and resources',
    'Privacy and local operation', 'Documentation and skills', 'Closing'])
    assert.ok(body.includes('\n## ' + section + '\n'));
  for (const field of [`title: "${title}"`, 'labels: ' + label, 'template=technical-debt.yml', '**Previous review:**'])
    assert.ok(body.includes(field));
  assert.ok(fs.existsSync(path.join(templates, 'technical-debt.yml')));
});

test('open reviews and completed reviews this month prevent duplicates', async () => {
  for (const [month, state] of [['2026-11', 'open'], ['2026-12', 'closed']]) {
    const api = fixture([{number: 250, title: title + month, state}]);
    assert.equal((await review(api, '2026-12')).number, 250);
    assert.deepEqual(api.posts, []);
  }
});

test('only reviews count, and the template identifies the current parent', async () => {
  const api = fixture([{number: 518, title: 'Upgrade', state: 'open'},
    {title: title + '2026-12', pull_request: {}}, {number: 400, title: title + '2026-12', state: 'closed'}]);
  await review(api, '2027-01');
  const [issue, link] = api.posts;
  assert.equal(issue.title, title + '2027-01');
  assert.deepEqual(issue.labels, [label]);
  assert.ok(issue.body.includes('**Previous review:** #400'));
  assert.equal(link.issue_number, 611);
  assert.equal(link.sub_issue_id, 9000);
});

test('a closed parent or dry run never creates an issue', async () => {
  const api = fixture([], 'closed');
  await assert.rejects(review(api), /No open quality epic/);
  assert.deepEqual(api.posts, []);
  const preview = fixture([]);
  await review(preview, '2026-12', true);
  assert.deepEqual(preview.posts, []);
});

// #611. The January schedule could not start after December's last finding closed.
function completedCycle(overrides = {}) {
  const api = fixture([{number: 711, title: title + '2027-01', state: 'closed'}]);
  api.context.eventName = 'schedule';
  const epic = {state: 'closed', state_reason: 'completed', locked: false,
    labels: [{name: 'epic'}, {name: 'technical-debt'}], sub_issues_summary: {total: 46, completed: 46}, ...overrides};
  api.github.rest.issues.get = async () => ({data: epic});
  api.github.rest.issues.update = async request => {
    api.posts.push(request);
    return {data: {...epic, state: request.state}};
  };
  return api;
}

test('only the next monthly schedule resumes the completed quality epic before creating a child', async () => {
  const api = completedCycle();
  await review(api, '2027-01');
  assert.deepEqual(api.posts, []);
  await review(api, '2027-02');
  const [update, issue, link] = api.posts;
  assert.deepEqual(update, {...api.context.repo, issue_number: 611, state: 'open'});
  assert.equal(issue.title, title + '2027-02');
  assert.ok(issue.body.includes('**Previous review:** #711'));
  assert.equal(link.issue_number, update.issue_number);
  assert.equal(link.sub_issue_id, 9000);
});

test('a preview, manual run, locked, dismissed or unfinished epic never reopens a cycle', async () => {
  for (const change of [{locked: true}, {state_reason: 'not_planned'}, {labels: [{name: 'epic'}]},
    {sub_issues_summary: {total: 46, completed: 45}}, {sub_issues_summary: undefined}]) {
    const api = completedCycle(change);
    await assert.rejects(review(api, '2027-02'), /No open quality epic/);
    assert.deepEqual(api.posts, []);
  }
  const api = completedCycle();
  await assert.rejects(review(api, '2027-02', true), /No open quality epic/);
  api.context.eventName = 'workflow_dispatch';
  await assert.rejects(review(api, '2027-02'), /No open quality epic/);
  assert.deepEqual(api.posts, []);
});

test('a refused reopening prevents a detached monthly review', async () => {
  const api = completedCycle();
  api.github.rest.issues.update = api.github.rest.issues.get;
  await assert.rejects(review(api, '2027-02'), /No open quality epic/);
  assert.deepEqual(api.posts, []);
});
