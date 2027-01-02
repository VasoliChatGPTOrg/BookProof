'use strict';

// #63, "equivalent core workflows, native file dialogs, and floating-window behavior on Windows, Linux, and macOS". Drives the program on
// a real desktop with the keys a person uses and reads what the system knows about its windows. The window suite runs without a desktop,
// so it sees neither the dialogs of the system nor its window manager.
//   node scripts/native-desktop.cjs <new folder for files, pictures and the profile> <EPUB to open> <program> [argument]…
// It types into the window in front, so nobody can use the desktop meanwhile. Linux needs a running window manager, xdotool, wmctrl, xprop
// and ImageMagick, macOS the permission to control the computer for the terminal. It ends its own program and nothing else.
const captureMenu = require('./native-menu.cjs');
const {spawn, spawnSync} = require('node:child_process');
const {existsSync, mkdirSync, readFileSync, readdirSync, rmSync, writeFileSync} = require('node:fs');
const {basename, dirname, extname, join, resolve} = require('node:path');
const {createInterface} = require('node:readline');
const {inflateRawSync} = require('node:zlib');

const LongestRunMinutes = 6;
const Words = 'typed in the window of the document', Typed = `<!-- ${Words} -->`;
const wait = milliseconds => new Promise(done => setTimeout(done, milliseconds));

function run(command, args) {
  const {status, error, stdout, stderr} = spawnSync(command, args, {encoding: 'utf8', timeout: 20000, maxBuffer: 16 << 20});
  if (error || status !== 0) throw new Error(`${command} ${args.slice(0, 3).join(' ')}: ${error?.message ?? stderr.trim()}`);
  return stdout;
}

/// X11: the window manager lists the windows, xdotool types.
const linux = {
  save: 'ctrl+s', open: 'ctrl+o', search: 'ctrl+k', line: 'ctrl+g', next: 'Tab', enter: 'Return', escape: 'Escape', quit: 'alt+F4',
  key: keys => run('xdotool', ['key', '--clearmodifiers', keys]),
  type: text => run('xdotool', ['type', '--delay', '12', text]),
  picture: file => run('import', ['-window', 'root', file]),
  // A window can end while the system is asked about it. The next question finds the others.
  windows(pid) {
    for (let question = 1; ; question++) {
      try {
        return this.list(pid);
      } catch (error) {
        if (question === 5 || !error.message.includes('BadWindow')) throw error;
      }
    }
  },
  list(pid) {
    const active = parseInt(run('xprop', ['-root', '_NET_ACTIVE_WINDOW']).split('# ')[1], 16);
    return run('wmctrl', ['-l', '-p']).trim().split('\n').map(line => line.trim().split(/\s+/)).filter(parts => Number(parts[2]) === pid).map(parts => {
      const properties = run('xprop', ['-id', parts[0], '_NET_WM_STATE', 'WM_TRANSIENT_FOR']);
      const id = parseInt(parts[0], 16);
      return {id, title: parts.slice(4).join(' '), active: id === active, owned: /window id # 0x/.test(properties), inTaskbar: !properties.includes('SKIP_TASKBAR')};
    });
  },
  activate(id) { run('xdotool', ['windowactivate', String(id)]); },
  // The place of a window and the part of the screen without panels, each as left, top, right and bottom.
  place(pid, id) {
    const {X, Y, WIDTH, HEIGHT} = Object.fromEntries(run('xdotool', ['getwindowgeometry', '--shell', String(id)]).trim().split('\n').map(line => line.split('=')));
    const [x, y, width, height] = (run('xprop', ['-root', '_NET_WORKAREA']).split('= ')[1] ?? '').split(',').map(Number);
    return {window: [+X, +Y, +X + +WIDTH, +Y + +HEIGHT], screen: [x, y, x + width, y + height]};
  },
  // A slash opens the field for a path in the open dialog of GTK, which loses what is typed in that moment.
  async answer(path) {
    this.key('slash');
    await wait(300);
    this.key('ctrl+a');
    this.type(path);
    await wait(300);
    this.key(this.enter);
  }
};

/// Windows: one PowerShell stays open, because its start and the declarations of the Windows functions take seconds.
const windowsDesktop = {
  save: '^s', open: '^o', search: '^k', line: '^g', next: '{TAB}', enter: '{ENTER}', escape: '{ESC}', quit: '%{F4}',
  ask(command, value) {
    if (!this.shell) {
      this.shell = spawn('pwsh', ['-NoProfile', '-NonInteractive', '-File', join(__dirname, 'native-desktop.ps1')], {stdio: ['pipe', 'pipe', 'inherit']});
      this.shell.on('error', error => console.log('PowerShell: ' + error.message));
      this.shell.stdin.on('error', () => {});
      this.lines = createInterface({input: this.shell.stdout})[Symbol.asyncIterator]();
    }
    // Both sides write ASCII, because the console has its own code page.
    this.shell.stdin.write(JSON.stringify({command, value}).replace(/[\u0080-\uffff]/g, letter => '\\u' + letter.charCodeAt(0).toString(16).padStart(4, '0')) + '\n');
    return this.lines.next().then(({value: line, done}) => {
      if (done) throw new Error('PowerShell ended without an answer to ' + command);
      return JSON.parse(line);
    });
  },
  key(keys) { return this.ask('keys', keys); },
  type(text) { return this.ask('keys', text.replace(/[+^%~(){}[\]]/g, '{$&}')); },
  picture(file) { return this.ask('picture', file); },
  windows(pid) { return this.ask('windows', pid); },
  activate(id) { return this.ask('activate', id); },
  place(pid, id) { return this.ask('place', id); },
  // The name field of the common dialogs has the keyboard and takes a whole path.
  async answer(path) {
    await this.type(path);
    await wait(300);
    await this.key(this.enter);
  },
  end() { this.shell?.stdin.end(); }
};

/// macOS: System Events types and lists the windows. A window has no owner or taskbar entry there to ask for, and its title is its identity.
/// A file dialog is a sheet in the window that asks. That window has the keyboard again when the sheet is gone.
const mac = {
  save: ['s'], open: ['o'], search: ['k'], line: ['g'], next: 48, enter: 36, escape: 53, quit: ['q'],
  script: text => run('osascript', ['-l', 'JavaScript', '-e', `const events = Application('System Events');\n${text}`]).trim(),
  key(keys) {
    const modifiers = Array.isArray(keys) ? ', {using: ' + JSON.stringify(keys[1] ?? 'command down') + '}' : '';
    return this.script(Array.isArray(keys) ? `events.keystroke(${JSON.stringify(keys[0])}${modifiers})` : `events.keyCode(${keys})`);
  },
  type(text) { return this.script(`events.keystroke(${JSON.stringify(text)})`); },
  picture: file => run('screencapture', ['-x', file]),
  windows(pid) {
    return JSON.parse(this.script(`
      const [program] = events.processes.whose({unixId: ${pid}})();
      const read = value => { try { return value(); } catch (error) { return undefined; } };
      const describe = window => {
        const title = read(() => window.name()) ?? '', [sheet] = read(() => window.sheets()) ?? [];
        const front = program.frontmost() && ['AXFocused', 'AXMain'].some(name => read(() => window.attributes.byName(name).value()) === true);
        const texts = sheet ? [read(() => sheet.name()), ...read(() => sheet.staticTexts.value()) ?? []].filter(Boolean).join(' / ') : '';
        return [{id: title, title, active: front && !sheet}, ...sheet ? [{id: title + '\\nsheet', title: texts || 'sheet', active: front, sheetOf: title}] : []];
      };
      JSON.stringify(program ? program.windows().flatMap(describe) : [])`));
  },
  activate(id) {
    return this.script(`
      const [program] = events.processes.whose({unixId: ${child.pid}})();
      program.frontmost = true;
      program.windows.byName(${JSON.stringify(id.split('\n')[0])}).actions.byName('AXRaise').perform();`);
  },
  // The screen counts from its lower edge in AppKit and from its upper edge in System Events.
  place(pid, title) {
    return JSON.parse(this.script(`
      ObjC.import('AppKit');
      const window = events.processes.whose({unixId: ${pid}})()[0].windows.byName(${JSON.stringify(title)}), [x, y] = window.position(), [width, height] = window.size();
      const screen = $.NSScreen.screens.objectAtIndex(0), all = screen.frame, free = screen.visibleFrame, top = all.size.height - free.origin.y - free.size.height;
      JSON.stringify({window: [x, y, x + width, y + height], screen: [free.origin.x, top, free.origin.x + free.size.width, top + free.size.height]})`));
  },
  // A save dialog opens with the name selected up to its extension. Shift, Command and G open the field for a folder or a file.
  async answer(path) {
    const saving = !existsSync(path);
    if (saving) {
      this.type(basename(path, extname(path)));
      await wait(500);
    }
    this.key(['g', ['command down', 'shift down']]);
    await wait(1000);
    this.type(saving ? dirname(path) : path);
    await wait(1000);
    this.key(this.enter);
    await wait(1000);
    this.key(this.enter);
  }
};

const system = {linux, win32: windowsDesktop, darwin: mac}[process.platform];
const [folder, epub, program, ...args] = process.argv.slice(2);
const files = resolve(folder), project = join(files, 'native.bookproof'), profile = join(files, 'profile');
mkdirSync(files);
mkdirSync(profile);

// The preferences and recovery copies of a person stay out of it. Linux and macOS take the folder of the user from the environment. Windows
// does not, so a person who has used the program there gets a refusal, and what the check leaves behind is removed.
const userFolder = process.platform === 'win32' ? join(process.env.LOCALAPPDATA, 'BookProof') : undefined;
if (userFolder && existsSync(userFolder)) throw new Error('This user already has preferences of the program, which the check would change: ' + userFolder);
let child, exit;

function start(args) {
  exit = undefined;
  child = spawn(program, args, {
    cwd: files, stdio: ['ignore', 'inherit', 'inherit'],
    env: userFolder ? process.env : {...process.env, HOME: profile, CFFIXED_USER_HOME: profile, XDG_DATA_HOME: '', XDG_CONFIG_HOME: '', XDG_CACHE_HOME: ''}
  });
  child.on('error', error => { exit = error.message; });
  child.on('exit', (code, signal) => { exit = signal ?? code; });
}

const results = [];
const windows = async () => await system.windows(child.pid);
// The windows that the check has met and that are still open.
const known = new Set();

/// What the condition returns when it comes true. Nothing here waits for a fixed time where the system can be asked.
async function until(what, condition, seconds = 20) {
  for (const end = Date.now() + seconds * 1000; ; await wait(100)) {
    const value = await condition();
    if (value) return value;
    if (exit !== undefined && what !== 'end of the program') throw new Error(`The program ended with ${exit} before: ${what}`);
    if (Date.now() > end) throw new Error(`After ${seconds} s still missing: ${what}. Windows: ${JSON.stringify(exit === undefined ? await windows() : [])}`);
  }
}

function check(condition, text, evidence) {
  results.push({name: text, passed: Boolean(condition)});
  console.log(condition ? 'ok   ' + text : `FAIL ${text}: ${JSON.stringify(evidence)}`);
}

/// A window of the program, which must hold that condition within a few seconds. Returns its last state either way.
async function settled(id, condition) {
  let window;
  for (const end = Date.now() + 5000; Date.now() < end; await wait(100)) {
    window = (await windows()).find(candidate => candidate.id === id) ?? window;
    if (window && condition(window)) break;
  }
  return window;
}

/// The window, and whether it has the keyboard or gets it within a few seconds. One without it is then brought to the front, so that the
/// steps after this one still say something.
async function keyboard(id) {
  const window = await settled(id, window => window.active);
  if (window && !window.active) await system.activate(id);
  return window;
}

/// The window that is new, and whether the system gives it the keyboard. A tooltip or menu can be a window too, but it has no title.
async function added(what, seconds) {
  const {id} = await until(what, async () => (await windows()).find(window => window.title && !known.has(window.id)), seconds);
  known.add(id);
  return keyboard(id);
}

async function closed({id, title}) {
  await until('end of ' + title, async () => !(await windows()).some(window => window.id === id));
  known.delete(id);
}

async function hasKeyboard({id}, text) {
  check((await keyboard(id))?.active, text, await windows());
}

/// Presses a key until its window comes: the program refuses a command while it writes a file or opens a book.
async function openedBy(key, what) {
  for (let attempt = 1; ; attempt++) {
    await system.key(key);
    try {
      return await added(what, 5);
    } catch (error) {
      if (attempt === 12 || exit !== undefined) throw error;
    }
  }
}

async function search(caption) {
  const palette = await openedBy(system.search, 'search window');
  await system.type(caption);
  await system.key(system.enter);
  await closed(palette);
}

/// Waits until the program takes commands and text again.
async function ready() {
  const palette = await openedBy(system.search, 'search window');
  await system.key(system.escape);
  await closed(palette);
}

/// A file dialog of macOS shows as a sheet which window it belongs to. On the other systems it has a title of its own.
function checkFileDialog(kind, title, dialog, window) {
  if (dialog.sheetOf === undefined) check(dialog.title === title && dialog.active, `The ${kind} dialog of the system has a title and the keyboard`, dialog);
  else check(dialog.sheetOf === window.title && dialog.active, `The ${kind} dialog of the system belongs to the window that asks and has the keyboard`, dialog);
}

/// The files in a ZIP and in the ZIP files among them, because a project holds its books so.
function unpacked(zip) {
  const files = [], end = zip.lastIndexOf('PK\x05\x06', undefined, 'latin1');
  for (let entry = end < 0 ? 0 : zip.readUInt32LE(end + 16); end >= 0 && zip.readUInt32LE(entry) === 0x02014b50; ) {
    const size = zip.readUInt32LE(entry + 20), local = zip.readUInt32LE(entry + 42);
    const start = local + 30 + zip.readUInt16LE(local + 26) + zip.readUInt16LE(local + 28), content = zip.subarray(start, start + size);
    const file = zip.readUInt16LE(entry + 10) === 0 ? content : inflateRawSync(content);
    files.push(file, ...unpacked(file));
    entry += 46 + zip.readUInt16LE(entry + 28) + zip.readUInt16LE(entry + 30) + zip.readUInt16LE(entry + 32);
  }
  return files;
}

/// The files in the saved project, or none while it is being written.
function saved() {
  try {
    return unpacked(readFileSync(project));
  } catch {
    return [];
  }
}

/// The unsaved texts of the complete recovery versions, which the program keeps in the folder of the user.
function kept() {
  const folder = userFolder ?? profile;
  return readdirSync(folder, {recursive: true}).filter(file => basename(file) === 'version.json').map(file => readFileSync(join(folder, dirname(file), 'drafts.json'), 'utf8'));
}

/// Takes a picture of the screen once two in a row are equal, so that none shows a window that is still being drawn.
async function picture(name) {
  const file = join(files, name + '.png');
  for (let before, tries = 0; tries < 10; tries++, await wait(200)) {
    await system.picture(file);
    const now = readFileSync(file);
    if (before?.equals(now)) return;
    before = now;
  }
}

async function captureFrame(name) {
  await picture(name);
  return readFileSync(join(files, name + '.png'));
}

// #726 and #742. Capture the actual Windows package, including the flyout outside the main visual tree.
// The GUI tests inspect the controls. Here Escape must leave the application in front without reactivating it.
async function captureMenus(id, menus) {
  await ready();
  for (const [shortcut, name] of menus) {
    await captureMenu({windows, key: keys => system.key(keys), escape: system.escape, until, picture}, shortcut, name);
    const window = await settled(id, candidate => candidate.active);
    check(window?.active, 'Escape leaves the main window in front after ' + name, window);
  }
}

async function mainWindow() {
  const {id} = await until('main window', async () => (await windows()).find(window => window.title.includes('BookProof')), 90);
  known.add(id);
  return id;
}

async function checkPlace(id, text) {
  const {window, screen} = await system.place(child.pid, id);
  check([0, 1].every(edge => window[edge] >= screen[edge] && window[edge + 2] <= screen[edge + 2]), text, {window, screen});
}

async function main() {
  start(args);
  const id = await mainWindow();
  // A program that a script starts does not always come to the front. A person clicks on it then.
  await keyboard(id);
  const main = await settled(id, window => window.active);
  check(main.active, 'The main window has the keyboard', main);
  await wait(3000);
  await picture('1-start');
  await checkPlace(id, 'The main window stands whole on the screen');
  if (main.owned !== undefined) check(main.inTaskbar && !main.owned, 'The main window is a window of its own in the taskbar', main);

  if (system === windowsDesktop) await captureMenus(id, [['%w', '1-workspaces'], ['%f', '1-book-menu']]);
  await search('Float contents panel');
  const panel = await added('floating panel');
  await picture('2-panel');
  check(panel.active, 'A panel that was just floated has the keyboard', panel);
  if (panel.owned !== undefined) check(panel.owned && !panel.inTaskbar, 'A floating panel belongs to the main window and has no entry in the taskbar', panel);
  await search('Dock contents panel left');
  await closed(panel);
  check(true, 'The panel returns to the workspace');

  await search('Float document');
  const page = await added('floating document');
  check(page.active, 'A document that was just floated has the keyboard', page);
  const line = await openedBy(system.line, 'dialog that asks for a line');
  await system.activate(page.id);
  await system.type('x');
  await picture('3-dialog');
  await hasKeyboard(line, 'A floating document waits for the answer to a dialog');
  await system.key(system.escape);
  await closed(line);
  await hasKeyboard(page, 'A dialog gives the keyboard back to the floating document');

  const save = await openedBy(system.save, 'save dialog');
  await picture('4-save');
  checkFileDialog('save', 'Save as', save, page);
  await wait(500);
  await system.answer(project);
  await until('saved project', () => saved().length > 0);
  check(true, 'The project is saved where the dialog says');
  await closed(save);
  await hasKeyboard(page, 'The dialog of the system gives the keyboard back to the floating document');
  await ready();
  // #675: on macOS the whole demo source is selected. Left moves inside </html>.
  // The empty fifth line of samples/revision.epub's book.xhtml has only one column.
  if (system === mac) {
    const position = await openedBy(mac.line, 'position for a comment in the demo');
    mac.key(['a']);
    mac.type('5');
    mac.key(mac.next);
    mac.key(mac.enter);
    await closed(position);
    await hasKeyboard(page, 'Go to line returns to the floating document');
  }
  await system.type(Typed);
  await system.key(system.save);
  await until('text typed in the window of the document in the project', () => saved().some(file => file.includes(Typed) && file.includes('</html>')));
  await picture('5-document');
  check(true, 'What is typed in the window of a document is in the project that is saved there');

  // The program asks before it replaces a book with drafts. Its question comes as the dialog of the system goes.
  await ready();
  const exerciseTabs = system === windowsDesktop && args.includes('--demo');
  const marker = 'unsaved across both book tabs';
  await system.type(exerciseTabs ? '<!-- ' + marker + ' -->' : Typed);
  const picker = await openedBy(system.open, 'open dialog');
  await picture('6-open');
  checkFileDialog('open', 'Open EPUB', picker, page);
  await wait(500);
  await system.answer(resolve(epub));
  await closed(picker);
  const question = await added('question about the unsaved project');
  await picture('7-question');
  check(question.title === 'Unsaved project' && question.active, 'The question that follows a dialog of the system has the keyboard', question);
  await system.key(system.escape);
  await closed(question);
  await hasKeyboard(page, 'The question gives the keyboard back to the floating document');
  await search('Redock');
  await closed(page);
  await hasKeyboard(main, 'The document returns to the workspace, which has the keyboard again');

  if (exerciseTabs) {
    const switchBooks = require('./native-book-switch.cjs');
    await switchBooks({
      search, ready, capture: captureFrame,
      async verifyDraft() {
        await until('unsaved tab marker in recovery', () => switchBooks.recoveredRevision(kept(), Typed, marker), 60);
        const parts = saved();
        check(parts.some(file => file.includes(Typed)) && !parts.some(file => file.includes(marker)),
          'After switching books the draft is recoverable and the project still contains only the saved edit');
      }
    });
    await hasKeyboard(main, 'Two book round trips return focus to the editor');
  }

  const second = await openedBy(system.open, 'second open dialog');
  await wait(500);
  await system.answer(resolve(epub));
  await closed(second);
  const answered = await added('second question about the unsaved project');
  if (exerciseTabs && (answered.title !== 'Unsaved project' || !answered.active)) {
    throw new Error('Expected the active Unsaved project question after switching books');
  }
  await system.key(system.next);
  await system.key(system.enter);
  await closed(answered);
  await ready();
  await system.key(system.save);
  const book = unpacked(readFileSync(epub));
  await until('opened book in the project', () => {
    const files = saved();
    return book.every(part => files.some(file => file.equals(part))) && !files.some(file => file.includes(Typed));
  });
  await picture('8-opened');
  check(true, 'An EPUB opened through the dialog of the system replaces the book in the saved project');
  await ready();

  // The program is killed with a text that nobody saved (#52, SAVE-09). The next start opens a dialog together with the main window.
  await search('Float document');
  await added('floating document of the opened book');
  const recoveryWords = exerciseTabs ? 'typed after discarding the tab draft' : Words;
  const recoveryEdit = '<!-- ' + recoveryWords + ' -->';
  await system.type(recoveryEdit);
  await until('copy of the text that nobody saved', () => kept().some(drafts => drafts.includes(recoveryWords)), 60);
  known.clear();
  child.kill('SIGKILL');
  await until('end of the program', () => exit !== undefined);
  start(args.filter(argument => argument !== '--demo'));
  const successor = await mainWindow();
  const offer = await added('dialog that offers the text');
  await picture('9-recovery');
  check(offer.title === 'Recover unsaved work' && offer.active, 'After a crash the program offers the text that nobody saved', offer);
  await checkPlace(successor, 'The main window stands whole on the screen also when a dialog opens with it');
  await system.key(system.enter);
  await closed(offer);
  const recovered = await added('floating document of the recovered book');
  await ready();
  // The place of a document belongs to the project, so it returns before the save. The program would ask at its end otherwise.
  await search('Redock');
  await closed(recovered);
  await ready();
  await system.key(system.save);
  await until('recovered text in the project', () => saved().some(file => file.includes(recoveryEdit)));
  await picture('10-recovered');
  if (system === windowsDesktop) await captureMenus(successor, [['%f', '11-book-menu-recent']]);
  check(true, 'The text that nobody saved is in the project after the recovery and a save');
  await ready();

  await quit();

  // #764. Use a fresh demo pair. The recovered project need not have an Original for Compare.
  if (system === windowsDesktop && args.includes('--demo')) {
    known.clear();
    start(args);
    const demo = await mainWindow();
    await keyboard(demo);
    await ready();
    await require('./native-workspaces.cjs')({
      search, ready, active: async () => (await settled(demo, window => window.active))?.active,
      capture: captureFrame
    });
    await quit();
  }
}

async function quit() {
  await system.key(system.quit);
  await until('end of the program', () => exit !== undefined, 30);
  check(exit === 0, 'The program ends without an error', {exit});
}

const limit = wait(LongestRunMinutes * 60000).then(() => { throw new Error(`Not finished after ${LongestRunMinutes} minutes`); });
Promise.race([main(), limit]).catch(async error => {
  check(false, error.message);
  await Promise.race([Promise.resolve().then(() => picture('failure')), wait(10000)]).catch(() => {});
}).then(async () => {
  system.end?.();
  child?.kill();
  for (const end = Date.now() + 10000; exit === undefined && Date.now() < end; await wait(100));
  if (userFolder) rmSync(userFolder, {recursive: true, force: true, maxRetries: 5, retryDelay: 200});
  if (system === windowsDesktop) writeFileSync(join(files, 'checks.json'), JSON.stringify(results));
  const passed = results.filter(result => result.passed).length;
  console.log(`${passed} of ${results.length} checks of the desktop passed.`);
  process.exit(passed === results.length ? 0 : 1);
});
