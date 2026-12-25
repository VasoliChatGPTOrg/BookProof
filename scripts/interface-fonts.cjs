#!/usr/bin/env node
// Makes the interface fonts of docs/design/localization.md (#521): Noto fonts reduced to the letters of a script.
//   node scripts/interface-fonts.cjs <folder with the unpacked Noto packages> [folder with languages/<tag> texts]…
// Needs hb-subset of HarfBuzz (Ubuntu: libharfbuzz-bin) and the Noto releases: the script fonts and NotoSansCJK-Regular.ttc.
// The texts are folders languages/<tag> with the translations, whose characters the East Asian fonts must hold.
'use strict';
const { execFileSync } = require('node:child_process');
const { mkdirSync, readdirSync, readFileSync, statSync, writeFileSync, rmSync, existsSync } = require('node:fs');
const { join, resolve } = require('node:path');

const root = resolve(__dirname, '..');
const target = join(root, 'src/BookProof.UI/Assets/Fonts/Interface');
const languageNames = join(root, 'src/BookProof.UI/Assets/Fonts/LanguageNames');
const eastAsian = join(root, 'src/BookProof.App/Assets/Fonts');

// Every letter of the font is kept, in the regular and the bold weight where Noto has one.
const complete = ['SansArmenian', 'SansGeorgian', 'SansCoptic', 'SansArabicUI', 'SansHebrew', 'SansSyriac', 'SansDevanagariUI', 'SansBengaliUI',
    'SansGujaratiUI', 'SansTamilUI', 'SansTeluguUI', 'SansKannadaUI', 'SerifTibetan', 'SansThaiUI', 'SansEthiopic'];

const decode = (encoding, leads, trails) => leads.flatMap(lead => trails.map(trail => new TextDecoder(encoding).decode(Uint8Array.of(lead, trail))))
    .filter(text => [...text].length === 1 && text !== '\uFFFD').join('');
const range = (from, to) => Array.from({ length: to - from + 1 }, (_, index) => from + index);
const characters = (from, to) => String.fromCodePoint(...range(from, to));
const upper = range(0xA1, 0xFE);

// The everyday characters are the first level of each national character set. The rest of the set would double the size.
const punctuation = characters(0x3000, 0x301F) + characters(0xFF01, 0xFF5E);
const scripts = [
    { name: 'SC', face: 2, tags: ['zh-Hans', 'wuu'], names: '简体中文吴语', letters: decode('gb2312', range(0xB0, 0xD7), upper) },
    { name: 'TC', face: 3, tags: ['yue-Hant', 'lzh'], names: '粵語文言', letters: decode('big5', range(0xA4, 0xC6), [...range(0x40, 0x7E), ...upper]) },
    { name: 'JP', face: 0, tags: ['ja'], names: '日本語', letters: characters(0x3041, 0x30FF) + decode('euc-jp', range(0xB0, 0xCF), upper) },
    { name: 'KR', face: 1, tags: ['ko'], names: '한국어', letters: decode('euc-kr', range(0xB0, 0xC8), upper) }
];

const [source, ...texts] = process.argv.slice(2);
if (!source) {
    console.error('Usage: node scripts/interface-fonts.cjs <folder with the unpacked Noto packages> [folder with languages/<tag> texts]…');
    process.exit(2);
}

function* files(folder) {
    for (const entry of readdirSync(folder, { withFileTypes: true })) {
        const path = join(folder, entry.name);
        if (entry.isDirectory()) yield* files(path);
        else if (entry.isFile()) yield path;
    }
}
const fonts = [...files(source)];
const find = name => fonts.find(path => path.endsWith('/' + name));

/** The letters that the texts of a language use beyond ASCII. */
const used = tags => texts.flatMap(folder => tags.map(tag => join(folder, tag))).filter(folder => existsSync(folder))
    .flatMap(folder => [...files(folder)].map(path => readFileSync(path, 'utf8'))).join('');

function reduce(font, face, letters, output) {
    const list = output + '.txt';
    const unicodes = letters === '*' ? '*' : [...new Set(letters)].map(letter => letter.codePointAt(0)).filter(code => code > 0x7F).sort((a, b) => a - b);
    writeFileSync(list, unicodes === '*' ? '*' : unicodes.map(code => code.toString(16)).join('\n'));
    execFileSync('hb-subset', [font, `--face-index=${face}`, `--unicodes-file=${list}`, '--layout-features=*', '--no-hinting', '--name-IDs=*', `--output-file=${output}`]);
    rmSync(list);
    console.log(`${output.slice(root.length + 1)}: ${statSync(output).size} bytes`);
}

mkdirSync(target, { recursive: true });
mkdirSync(eastAsian, { recursive: true });
mkdirSync(languageNames, { recursive: true });
for (const name of complete) {
    for (const weight of ['Regular', 'Bold']) {
        const font = find(`Noto${name}-${weight}.ttf`);
        if (font) reduce(font, 0, '*', join(target, `Noto${name}-${weight}.ttf`));
    }
}
// What the bundled Inter lacks in the scripts it draws: Old Church Slavonic letters, and the Vietnamese letters and capital sharp s.
for (const weight of ['Regular', 'Bold']) {
    reduce(find(`NotoSans-${weight}.ttf`), 0, characters(0x0460, 0x052F) + characters(0x1C80, 0x1C88) + characters(0x1E00, 0x1EFF) + characters(0x2DE0, 0x2DFF) + characters(0xA640, 0xA69F),
        join(target, `NotoSans-${weight}.ttf`));
}
for (const { name, face, tags, names, letters } of scripts) {
    const collection = find('NotoSansCJK-Regular.ttc');
    reduce(collection, face, punctuation + letters + used(tags), join(eastAsian, `NotoSans${name}-Regular.otf`));
    // The selector writes the name of every language, also where the font of its script is not there yet.
    reduce(collection, face, names, join(languageNames, `NotoSans${name}-Names.otf`));
}
