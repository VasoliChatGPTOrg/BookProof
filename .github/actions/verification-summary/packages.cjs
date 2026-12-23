'use strict';

// MOD-23 (#666). A same-commit retry has the same source SHA as a fresh build.
module.exports = async ({context, core}, entries) => {
  if (!Array.isArray(entries) || !entries.length) throw new Error('Missing verified packages');
  const repository = `${context.serverUrl}/${context.repo.owner}/${context.repo.repo}`;
  const rows = entries.map(({id, source_commit: sha}) => {
    if (!/^BookProof\.Module\.[\w.]+$/.test(id) || !/^[0-9a-f]{40}$/.test(sha)) {
      throw new Error('Invalid package provenance');
    }
    return [id, `<a href="${repository}/commit/${sha}">${sha.slice(0, 8)}</a>`,
      sha === context.sha ? 'Current commit' : 'Reused'];
  });
  const reused = entries.filter(entry => entry.source_commit !== context.sha).length;
  await core.summary.addHeading(`Verified packages (${rows.length})`, 3)
    .addRaw(`Reused **${reused} of ${rows.length}** packages from other commits. The source SHA identifies the tested binary.`, true)
    .addRaw('A cleanup commit appears only when verified corrections change files.', true)
    .addTable([['Package', 'Source commit', 'Origin'].map(data => ({data, header: true})), ...rows]).write();
};
