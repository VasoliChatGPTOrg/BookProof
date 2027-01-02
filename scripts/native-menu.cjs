'use strict';

// #726, #742. Win32 flyouts can leave keyboard activation on the main window throughout.
// The desktop adapter enumerates visible windows of this process, including untitled popups.
module.exports = async function captureMenu({windows, key, escape, until, picture}, shortcut, name) {
  const before = new Set((await windows()).map(window => window.id));
  const popup = window => !before.has(window.id) && !window.inTaskbar;
  await key(shortcut);
  try {
    const opened = await until(name + ' opened', async () => (await windows()).find(popup));
    await picture(name);
    if (!(await windows()).some(window => window.id === opened.id)) throw new Error(name + ' disappeared during capture');
  } finally {
    await key(escape);
  }
  await until(name + ' closed', async () => !(await windows()).some(popup));
};
