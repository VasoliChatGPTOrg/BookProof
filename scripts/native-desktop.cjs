'use strict';

// #63, "equivalent core workflows, native file dialogs, and floating-window behavior on Windows, Linux, and macOS". Drives the program on
// a real desktop with the keys a person uses and reads what the system knows about its windows. The window suite runs without a desktop,
// so it sees neither the dialogs of the system nor its window manager.
//   node scripts/native-desktop.cjs <new folder for files, pictures and the profile> <EPUB to open> <program> [argument]…
// It types into the window in front, so nobody can use the desktop meanwhile. Linux needs a running window manager, xdotool, wmctrl, xprop
// and ImageMagick, macOS the permission to control the computer for the terminal. It ends its own program and nothing else.
const {spawn, spawnSync} = require('node:child_process');
const {existsSync, mkdirSync, readFileSync, rmSync, statSync} = require('node:fs');
const {basename, dirname, join, resolve} = require('node:path');
const {createInterface} = require('node:readline');

const LongestRunMinutes = 6;
const wait = milliseconds => new Promise(done => setTimeout(done, milliseconds));

function run(command, args) {
  const {status, error, stdout, stderr} = spawnSync(command, args, {encoding: 'utf8', timeout: 20000, maxBuffer: 16 << 20});
  if (error || status !== 0) throw new Error(`${command} ${args.slice(0, 3).join(' ')}: ${error?.message ?? stderr.trim()}`);
  return stdout;
}

/// X11: the window manager lists the windows, xdotool types.
const linux = {
  save: 'ctrl+s', open: 'ctrl+o', search: 'ctrl+k', enter: 'Return', escape: 'Escape', quit: 'alt+F4',
  key: keys => run('xdotool', ['key', '--clearmodifiers', keys]),
  type: text => run('xdotool', ['type', '--delay', '12', text]),
  picture: file => run('import', ['-window', 'root', file]),
  windows(pid) {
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
  save: '^s', open: '^o', search: '^k', enter: '{ENTER}', escape: '{ESC}', quit: '%{F4}',
  ask(command, value) {
    if (!this.shell) {
      this.shell = spawn('pwsh', ['-NoProfile', '-NonInteractive', '-File', join(__dirname, 'native-desktop.ps1')], {stdio: ['pipe', 'pipe', 'inherit']});
      this.lines = createInterface({input: this.shell.stdout})[Symbol.asyncIterator]();
    }
    this.shell.stdin.write(JSON.stringify({command, value}) + '\n');
    return this.lines.next().then(({value: line}) => JSON.parse(line));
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
const mac = {
  save: ['s'], open: ['o'], search: ['k'], enter: 36, escape: 53, quit: ['q'],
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
      const value = (element, name) => { try { return element.attributes.byName(name).value(); } catch (error) { return null; } };
      JSON.stringify(!program ? [] : program.windows().map(window => ({id: window.name() ?? '', title: window.name() ?? '', role: window.subrole(),
        active: program.frontmost() && (value(window, 'AXFocused') === true || value(window, 'AXMain') === true), sheets: window.sheets().length})))`));
  },
  activate() { return this.script(`events.processes.whose({unixId: ${child.pid}})()[0].frontmost = true`); },
  // The screen counts from its lower edge in AppKit and from its upper edge in System Events.
  place(pid, title) {
    return JSON.parse(this.script(`
      ObjC.import('AppKit');
      const window = events.processes.whose({unixId: ${pid}})()[0].windows.byName(${JSON.stringify(title)}), [x, y] = window.position(), [width, height] = window.size();
      const screen = $.NSScreen.screens.objectAtIndex(0), all = screen.frame, free = screen.visibleFrame, top = all.size.height - free.origin.y - free.size.height;
      JSON.stringify({window: [x, y, x + width, y + height], screen: [free.origin.x, top, free.origin.x + free.size.width, top + free.size.height]})`));
  },
  // Shift, Command and G open the field for a path. A save dialog takes the folder there and the name in its own field.
  async answer(path) {
    const saving = !existsSync(path);
    this.key(['g', ['command down', 'shift down']]);
    await wait(1000);
    this.type(saving ? dirname(path) : path);
    await wait(500);
    this.key(this.enter);
    await wait(1000);
    if (saving) {
      this.key(['a']);
      this.type(basename(path));
      await wait(300);
    }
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
const kept = process.platform === 'win32' ? join(process.env.LOCALAPPDATA, 'BookProof') : undefined;
if (kept && existsSync(kept)) throw new Error('This user already has preferences of the program, which the check would change: ' + kept);
const child = spawn(program, args, {
  cwd: files, stdio: ['ignore', 'inherit', 'inherit'],
  env: kept ? process.env : {...process.env, HOME: profile, CFFIXED_USER_HOME: profile, XDG_DATA_HOME: '', XDG_CONFIG_HOME: '', XDG_CACHE_HOME: ''}
});
let exit;
child.on('error', error => { exit = error.message; });
child.on('exit', (code, signal) => { exit = signal ?? code; });
const results = [];
const windows = async () => await system.windows(child.pid);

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
  results.push(Boolean(condition));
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

/// The window that is new beside the main one, and whether the window manager gives it the keyboard in a few seconds.
async function added(main, what) {
  const {id} = await until(what, async () => (await windows()).find(candidate => candidate.id !== main.id));
  return settled(id, window => window.active);
}

async function search(caption) {
  await system.key(system.search);
  await until('search window', async () => (await windows()).find(window => window.title === 'Search Everywhere' && window.active));
  await system.type(caption);
  await wait(700);
  await system.key(system.enter);
  await until('end of the search window', async () => !(await windows()).some(window => window.title === 'Search Everywhere'));
}

const picture = name => system.picture(join(files, name + '.png'));
const alone = async () => (await windows()).length === 1;

async function main() {
  const {id} = await until('main window with the demo', async () => (await windows()).find(window => window.title.includes('BookProof')), 90);
  // A program that a script starts does not always come to the front. A person clicks on it then.
  if (!(await settled(id, window => window.active)).active) await system.activate(id);
  const main = await settled(id, window => window.active);
  check(main.active, 'The main window has the keyboard', main);
  await wait(3000);
  await picture('1-start');
  const {window: [left, top, right, bottom], screen} = await system.place(child.pid, id);
  check(left >= screen[0] && top >= screen[1] && right <= screen[2] && bottom <= screen[3], 'The main window stands whole on the screen', {window: [left, top, right, bottom], screen});
  check(main.owned === undefined || (main.inTaskbar && !main.owned), 'The main window is a window of its own in the taskbar', main);

  await search('Float contents panel');
  const panel = await added(main, 'floating panel');
  await picture('2-panel');
  check(panel.active, 'A panel that was just floated has the keyboard', panel);
  check(panel.owned === undefined || (panel.owned && !panel.inTaskbar), 'A floating panel belongs to the main window and has no entry in the taskbar', panel);
  await search('Dock contents panel left');
  await until('docked panel', alone);
  check(true, 'The panel returns to the workspace');

  await system.key(system.save);
  const save = await added(main, 'save dialog');
  await picture('3-save');
  check(save.title === 'Save as' && save.active, 'The save dialog of the system has a title and the keyboard', save);
  await wait(500);
  await system.answer(project);
  await until('saved project', () => existsSync(project) && statSync(project).size > 0);
  check(readFileSync(project).subarray(0, 2).toString() === 'PK', 'The project is saved where the dialog says');
  const saved = statSync(project);
  await until('end of the save dialog', alone);

  await system.key(system.open);
  const open = await added(main, 'open dialog');
  await picture('4-open');
  check(open.title !== '' && open.active, 'The open dialog of the system has a title and the keyboard', open);
  await wait(500);
  await system.answer(resolve(epub));
  await until('end of the open dialog', alone);
  await wait(3000);

  // The program asks before it replaces a project that is not saved. Its question comes as the dialog of the system goes.
  await system.key(system.open);
  await added(main, 'second open dialog');
  await wait(500);
  await system.answer(resolve(epub));
  const {id: asked} = await until('question about the unsaved project', async () => (await windows()).find(window => window.title === 'Unsaved project'));
  const question = await settled(asked, window => window.active);
  await picture('5-question');
  check(question.active, 'The question that follows a dialog of the system has the keyboard', question);
  await system.key(system.escape);
  await until('end of the question', alone);

  await system.key(system.save);
  await until('project with the opened book', () => statSync(project).mtimeMs > saved.mtimeMs && statSync(project).size !== saved.size, 60);
  await picture('6-opened');
  check(true, 'An EPUB opened through the dialog of the system is in the saved project');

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
  child.kill();
  for (const end = Date.now() + 10000; exit === undefined && Date.now() < end; await wait(100));
  if (kept) rmSync(kept, {recursive: true, force: true, maxRetries: 5, retryDelay: 200});
  const passed = results.filter(Boolean).length;
  console.log(`${passed} of ${results.length} checks of the desktop passed.`);
  process.exit(passed === results.length ? 0 : 1);
});
