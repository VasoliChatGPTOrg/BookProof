// #666. GitHub resolves template metadata and repository labels on the default branch.
module.exports = async ({github, context}, month = new Date().toISOString().slice(0, 7), dryRun = false) => {
  const repo = context.repo;
  const {repository} = await github.graphql(`query($owner:String!,$repo:String!) {
    repository(owner:$owner,name:$repo) {
      issueTemplates { filename title body labels(first:20) { nodes { name } } }
    }
  }`, repo);
  const template = repository.issueTemplates.find(item => item.filename === 'code-quality-review.md');
  const label = 'code-quality-review';
  const labels = template?.labels?.nodes.map(item => item.name);
  if (!template?.title || !template.body || !labels?.includes(label)) throw new Error('Invalid review template');

  const issues = github.rest.issues;
  const history = await github.paginate(issues.listForRepo, {
    ...repo, labels: label, state: 'all', per_page: 100, sort: 'created', direction: 'desc'
  });
  const title = template.title + month;
  const reviews = history.filter(item => !item.pull_request && item.title.startsWith(template.title));
  const current = reviews.find(item => item.state === 'open' || item.title === title);
  if (current) return current;

  const link = template.body.match(/\[code quality epic\]\(https:\/\/github\.com\/([^/]+)\/([^/]+)\/issues\/(\d+)\)/);
  if (!link || link[1] !== repo.owner || link[2] !== repo.repo) throw new Error('Missing repository epic link');
  const parent = {...repo, issue_number: Number(link[3])};
  const {data: epic} = await issues.get(parent);
  if (epic.state !== 'open' || !epic.labels.some(item => item.name === 'epic')) throw new Error('No open quality epic');

  const previous = reviews[0];
  const body = previous ? template.body.replace('**Previous review:**', `$& #${previous.number}`) : template.body;
  if (dryRun) return {title, labels, body, parent};
  const {data: review} = await issues.create({...repo, title, labels, body});
  await github.request('POST /repos/{owner}/{repo}/issues/{issue_number}/sub_issues', {...parent, sub_issue_id: review.id});
  return review;
};
