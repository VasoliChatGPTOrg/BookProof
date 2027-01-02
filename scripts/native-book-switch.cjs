'use strict';

// #764. The demo has one original and one revision. Compare uses book tabs even when both
// books have only one open chapter. Leave the draft unsaved for the next replacement prompt.
module.exports = async function switchBooks({search, ready, capture, verifyDraft}) {
  await search('workspace-compare');
  await ready();
  let previous = await capture('7-compare-draft');
  for (const pass of [1, 2]) {
    for (const direction of ['previous', 'next']) {
      await search(direction + '-document-tab');
      await ready();
      const name = '7-book-' + pass + '-' + direction;
      const current = await capture(name);
      if (current.equals(previous)) throw new Error(name + ' did not change the displayed book');
      previous = current;
    }
  }
  await search('workspace-edit');
  await ready();
  await verifyDraft();
};

// #764. RecoverySession persists RecoveredDraft[] using numeric BookSide (Original 0, Revision 1).
// A previous saved edit or the marker in a different chapter must not satisfy the check.
module.exports.recoveredRevision = function recoveredRevision(versions, savedEdit, marker) {
  return versions.some(text => JSON.parse(text).some(({Side, Source}) =>
    Side === 1 && Source.includes(savedEdit) && Source.includes(marker)));
};
