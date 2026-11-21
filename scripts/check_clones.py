#!/usr/bin/env python3
"""Reject new duplicated C# blocks in src and tests, keeping separate lists of existing ones exact.

A clone is a run of at least MINIMUM_TOKENS syntax tokens that occurs in two places, compared with string,
character and number literals normalized and identifiers kept, so a copied block with changed messages or
constants still matches while differently named code does not. Comments, whitespace and using directives are
ignored. Windows that only repeat a short unit or use few distinct tokens, such as the entries of a uniform
list, are data rather than copied logic and are skipped.

Existing clones are listed by file and token text in clone-allowlist.json for src and test-clone-allowlist.json
for tests. Each scope is checked independently. The check fails for a clone that is not listed and for a listed
clone that no longer exists or has shrunk; --write records removals and shrinkage. Only source clones can be
explicitly accepted with --accept-new; the test baseline may only shrink.
"""
import argparse
import collections
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
ALLOWLIST = ROOT / 'scripts' / 'clone-allowlist.json'
ALLOWLISTS = {'src': ALLOWLIST, 'tests': ROOT / 'scripts' / 'test-clone-allowlist.json'}
MINIMUM_TOKENS = 40
# Fewer distinct tokens than this in a window means a list of uniform entries rather than copied logic.
MINIMUM_DISTINCT_TOKENS = 12
SCOPES = tuple(ALLOWLISTS)
EXCLUDED_PARTS = {'bin', 'obj', 'Assets'}
OPERATORS = sorted('>>>= <<= >>= ??= => == != <= >= && || ?? ?. ++ -- += -= *= /= %= &= |= ^= << :: .. ->'.split(),
                   key=len, reverse=True)
USING_DIRECTIVE = re.compile(r'[ \t]*(global[ \t]+)?using[ \t]+(static[ \t]+)?[\w.]+([ \t]*=[ \t]*[\w.<>, ]+)?[ \t]*;')
IDENTIFIER = re.compile(r'@?[^\W\d]\w*')
NUMBER = re.compile(r'(0[xX][0-9A-Fa-f_]+|0[bB][01_]+|\d[\d_]*(\.\d[\d_]*)?([eE][+-]?\d+)?|\.\d[\d_]*([eE][+-]?\d+)?)[A-Za-z]*')
STRING_START = re.compile(r'(\$+@?|@\$+|@)?("""+|")')
LITERAL = 'L'


def tokens(text):
    """Returns ( text, line ) pairs for C# source without comments, preprocessor lines or using directives."""
    result, index, line, length = [], 0, 1, len(text)
    while index < length:
        character = text[index]
        if character == '\n':
            line, index = line + 1, index + 1
        elif character.isspace():
            index += 1
        elif text.startswith('//', index) or _line_directive(text, index):
            end = text.find('\n', index)
            index = length if end < 0 else end
        elif text.startswith('/*', index):
            end = text.index('*/', index + 2) + 2
            line, index = line + text.count('\n', index, end), end
        elif (match := STRING_START.match(text, index)) or character == "'":
            end = _string_end(text, index, match) if match else _character_end(text, index)
            result.append((LITERAL, line))
            line, index = line + text.count('\n', index, end), end
        elif match := IDENTIFIER.match(text, index):
            result.append((match.group(), line))
            index = match.end()
        elif match := NUMBER.match(text, index):
            result.append((LITERAL, line))
            index = match.end()
        else:
            operator = next((item for item in OPERATORS if text.startswith(item, index)), character)
            result.append((operator, line))
            index += len(operator)
    return result


def _line_directive(text, index):
    """A preprocessor line or a using directive that starts this line."""
    if text[index] not in '#gu' or text[text.rfind('\n', 0, index) + 1:index].strip():
        return False
    return text[index] == '#' or USING_DIRECTIVE.match(text, index) is not None


def _character_end(text, index):
    index += 1
    while text[index] != "'":
        index += 2 if text[index] == '\\' else 1
    return index + 1


def _string_end(text, index, match):
    prefix, quotes = match.group(1) or '', match.group(2)
    verbatim, interpolated = '@' in prefix, '$' in prefix
    if len(quotes) >= 3 and not verbatim:
        end = text.index(quotes, match.end())
        while text.startswith('"', end + len(quotes)):
            end += 1
        return end + len(quotes)
    index = match.start(2) + 1
    while True:
        character = text[index]
        if character == '\\' and not verbatim:
            index += 2
        elif character == '"' and verbatim and text.startswith('""', index):
            index += 2
        elif character == '"':
            return index + 1
        elif interpolated and text.startswith('{{', index):
            index += 2
        elif interpolated and character == '{':
            index = _hole_end(text, index + 1)
        else:
            index += 1


def _hole_end(text, index):
    depth = 0
    while True:
        character = text[index]
        if character in '([{':
            depth += 1
        elif character in ')]':
            depth -= 1
        elif character == '}':
            if depth == 0:
                return index + 1
            depth -= 1
        elif match := STRING_START.match(text, index):
            index = _string_end(text, index, match)
            continue
        elif character == "'":
            index = _character_end(text, index)
            continue
        index += 1


def sources(root, scopes=None):
    for scope in SCOPES if scopes is None else scopes:
        for path in sorted((root / scope).rglob('*.cs')):
            if not EXCLUDED_PARTS & set(path.relative_to(root).parts):
                yield path


def clones(root, minimum=MINIMUM_TOKENS, scopes=None):
    """Every maximal duplicated region as { path, tokens, code, lines }, ordered by path and position."""
    files = {path.relative_to(root).as_posix(): tokens(path.read_text(encoding='utf-8-sig')) for path in sources(root, scopes)}
    texts = {path: [text for text, _ in items] for path, items in files.items()}
    buckets = collections.defaultdict(list)
    for path, items in texts.items():
        for start in range(len(items) - minimum + 1):
            buckets[hash(tuple(items[start:start + minimum]))].append((path, start))
    windows = collections.defaultdict(list)
    for places in buckets.values():
        if len(places) > 1:
            for path, start in places:
                windows[tuple(texts[path][start:start + minimum])].append((path, start))
    covered = collections.defaultdict(set)
    for window, places in windows.items():
        separate = []
        for path, start in places:
            if not any(path == other and abs(start - position) < minimum for other, position in separate):
                separate.append((path, start))
        if len(separate) < 2 or _uniform(window):
            continue
        for path, start in places:
            covered[path].update(range(start, start + minimum))
    regions = []
    for path in sorted(covered):
        positions = sorted(covered[path])
        runs = [[positions[0], positions[0]]]
        for position in positions[1:]:
            if position == runs[-1][1] + 1:
                runs[-1][1] = position
            else:
                runs.append([position, position])
        items = files[path]
        for first, last in runs:
            regions.append({'path': path, 'tokens': last - first + 1, 'code': ' '.join(text for text, _ in items[first:last + 1]),
                            'lines': f'{items[first][1]}-{items[last][1]}'})
    return regions


def _uniform(window):
    """Whether the window only repeats a short unit or uses too few distinct tokens to be copied logic."""
    size = len(window)
    return len(set(window)) < MINIMUM_DISTINCT_TOKENS or any(window[:size - shift] == window[shift:] for shift in range(1, size // 2 + 1))


def compare(regions, allowed):
    """Splits found regions into new and shrunk ones, and returns the listed entries that no longer exist."""
    remaining = collections.Counter((entry['path'], entry['code']) for entry in allowed)
    unlisted = []
    for region in regions:
        key = (region['path'], region['code'])
        if remaining[key] > 0:
            remaining[key] -= 1
        else:
            unlisted.append(region)
    stale = [{'path': path, 'code': code} for (path, code), count in remaining.items() for _ in range(count)]
    shrunk = [region for region in unlisted
              if any(entry['path'] == region['path'] and f' {region["code"]} ' in f' {entry["code"]} ' for entry in stale)]
    new = [region for region in unlisted if region not in shrunk]
    return new, shrunk, stale


def check_scope(root, scope, *, write=False, accept_new=False):
    accept_new = accept_new and scope == 'src'
    allowlist = root / ALLOWLISTS[scope].relative_to(ROOT)
    allowed = json.loads(allowlist.read_text(encoding='utf-8')) if allowlist.exists() else []
    regions = clones(root, scopes=(scope,))
    new, shrunk, stale = compare(regions, allowed)
    for region in new:
        print(f'New duplicated block: {region["path"]}:{region["lines"]} ({region["tokens"]} tokens). '
              'Give the repeated behavior one owner instead of copying it.')
    if shrunk or stale:
        print(f'{len(stale)} listed clones were removed or shrank; run scripts/check_clones.py --write to record it.')
    if write:
        kept = regions if accept_new else [region for region in regions if region not in new]
        allowlist.write_text(json.dumps([{key: region[key] for key in ('path', 'tokens', 'code')} for region in kept],
                                        ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
        new, shrunk, stale = [] if accept_new else new, [], []
    total = sum(region['tokens'] for region in regions)
    print(f'{scope}: {len(regions)} duplicated blocks of at least {MINIMUM_TOKENS} tokens, {total} tokens in all.')
    return 1 if new or shrunk or stale else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--write', action='store_true', help='Record removed and shrunk clones in each scope')
    parser.add_argument('--accept-new', action='store_true', help='Accept new src clones only; justify them in docs/ARCHITECTURE-REVIEW.md')
    parser.add_argument('--root', type=Path, default=ROOT)
    args = parser.parse_args()
    results = [check_scope(args.root, scope, write=args.write, accept_new=args.accept_new)
               for scope in SCOPES]
    return int(any(results))


if __name__ == '__main__':
    sys.exit(main())
