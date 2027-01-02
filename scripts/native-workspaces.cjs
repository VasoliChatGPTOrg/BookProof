'use strict';

// #764. Exercise the packaged application through the command palette. Identical frames cannot
// demonstrate two workspaces. Distinct frames are evidence for review, not visual approval.
const {createHash} = require('node:crypto');

module.exports = async function captureWorkspaces({search, ready, active, capture}) {
  const frames = new Map();
  for (const name of ['compare', 'reading', 'structure', 'review', 'publishing', 'styles',
    'references', 'accessibility', 'automation', 'designer', 'print', 'edit']) {
    const command = 'workspace-' + name;
    await search(command);
    await ready();
    if (!await active()) throw new Error(command + ' did not return focus to the main window');
    const image = await capture(command);
    const digest = createHash('sha256').update(image).digest('hex');
    if (frames.has(digest)) throw new Error(command + ' repeats the capture of ' + frames.get(digest));
    frames.set(digest, command);
  }
};
