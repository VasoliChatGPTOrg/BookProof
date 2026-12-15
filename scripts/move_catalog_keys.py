#!/usr/bin/env python3
"""Move text entries from the application's or the Core catalog into the catalog of the module that owns them (#649).

    python3 scripts/move_catalog_keys.py src/BookProof.Formatting/Localization/FormattingText \\
        Vipl.BookProof.Formatting.Localization Bold Italic ...
    python3 scripts/move_catalog_keys.py --source src/BookProof.Core/Localization/ErrorText ...

The entries keep their names and their English and Serbian Latin text. The script moves them between the two
RESX pairs, creates the target catalog when it does not exist, and rewrites the typed accessors in C# sources
(`UiText.Bold` becomes `FormattingText.Bold`), adding the namespace import where it is missing. The Serbian
Cyrillic catalogs are generated afterwards by `tools/BookProof.Catalogs` (#521). The module project must list
the neutral catalog as an additional file with `CatalogNamespace` and `CatalogAccess`, and declare the partial
accessor class, as `docs/design/localization.md` describes.
"""
from pathlib import Path
import argparse
import re
import sys

ROOT = Path(__file__).resolve().parents[1]
DEFAULT_SOURCE = 'src/BookProof.App/Localization/UiText'
CULTURES = ('', '.sr-Latn')
CODE_ROOTS = ('src', 'tests')
GENERATED = {'bin', 'obj'}
EMPTY = ('<?xml version="1.0" encoding="utf-8"?>\n<root>\n  <resheader name="resmimetype">\n'
         '    <value>text/microsoft-resx</value>\n  </resheader>\n  <resheader name="version">\n'
         '    <value>2.0</value>\n  </resheader>\n</root>\n')


def entry(key):
    return re.compile(rf'  <data name="{key}" xml:space="preserve">\n.*?\n  </data>\n', re.DOTALL)


def move_entries(origin, target, keys):
    for culture in CULTURES:
        source_path = origin.with_name(origin.name + culture + '.resx')
        target_path = target.with_name(target.name + culture + '.resx')
        source = source_path.read_text(encoding='utf-8')
        moved = target_path.read_text(encoding='utf-8') if target_path.exists() else EMPTY
        for key in keys:
            match = entry(key).search(source)
            if not match:
                sys.exit(f'{source_path.name} has no entry {key}')
            if f'<data name="{key}"' in moved:
                sys.exit(f'{target_path.name} already has an entry {key}')
            source = source[:match.start()] + source[match.end():]
            moved = moved.replace('</root>', match.group(0) + '</root>', 1)
        target_path.parent.mkdir(parents=True, exist_ok=True)
        source_path.write_text(source, encoding='utf-8')
        target_path.write_text(moved, encoding='utf-8')


def add_import(text, namespace):
    line = f'using {namespace};'
    if line in text or f'namespace {namespace};' in text:
        return text
    lines = text.split('\n')
    imports = [index for index, value in enumerate(lines) if value.startswith('using ') and '=' not in value and not value.startswith('using static ')]
    if not imports:
        return line + '\n\n' + text
    position = next((index for index in imports if lines[index].rstrip(';') > line.rstrip(';')), imports[-1] + 1)
    lines.insert(position, line)
    return '\n'.join(lines)


def imported_globally(path, namespace):
    """Whether the project that holds the file imports the namespace in its GlobalUsings.cs."""
    for folder in path.parents:
        if any(folder.glob('*.csproj')):
            usings = folder / 'GlobalUsings.cs'
            return usings.is_file() and f'global using {namespace};' in usings.read_text(encoding='utf-8')
    return False


def rewrite_accessors(origin, accessor, namespace, keys):
    pattern = re.compile(r'\b' + re.escape(origin) + r'\.(' + '|'.join(map(re.escape, keys)) + r')\b')
    changed = 0
    for root in CODE_ROOTS:
        for path in (ROOT / root).rglob('*.cs'):
            if GENERATED & set(path.parts):
                continue
            text = path.read_text(encoding='utf-8')
            rewritten = pattern.sub(accessor + r'.\1', text)
            if rewritten != text:
                if not imported_globally(path, namespace):
                    rewritten = add_import(rewritten, namespace)
                path.write_text(rewritten, encoding='utf-8')
                changed += 1
    return changed


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('catalog', help='target catalog without culture and extension, relative to the repository')
    parser.add_argument('namespace', help='namespace of the generated accessor class')
    parser.add_argument('keys', nargs='+')
    parser.add_argument('--source', default=DEFAULT_SOURCE, help='catalog the entries leave, without culture and extension')
    arguments = parser.parse_args()
    origin = ROOT / arguments.source
    target = ROOT / arguments.catalog
    keys = sorted(set(arguments.keys))
    move_entries(origin, target, keys)
    files = rewrite_accessors(origin.name, target.name, arguments.namespace, keys)
    print(f'Moved {len(keys)} entries to {target.name}; rewrote accessors in {files} files.')


if __name__ == '__main__':
    main()
