#!/usr/bin/env python3
"""Writes the command matrix: every command of the catalog with its handler, placements, tests and coverage rows.

The matrix is evidence for issue #471. It is derived from the sources, so it cannot drift from them:

    python3 scripts/command_matrix.py            # rewrite docs/design/workspaces-v17/command-matrix.md
    python3 scripts/command_matrix.py --check    # exit 1 when the file is out of date

A command's identifier is searched as a string literal. A handler is a file that registers the identifier with the
command router, by the literal or by a constant declared for it, or a content handler registered by a module.
The projected ID tables count only at their exact router registrations. Other tables list files naming the ID.
A placement is a ribbon, menu or workspace file that names the command or consumes the surface contributed by its module.
A test is a test file that names it. Naming is not proof of behaviour; the matrix says where to look. The application
itself verifies at startup that every catalog command has a handler (CommandRouter.VerifyCatalog).
"""
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
CATALOG = ROOT / 'src/BookProof.App/Commands/StudioCommandCatalog.cs'
CATALOG_PARTS = {
    '.. ReferenceCommands.Definitions,': ROOT / 'src/BookProof.App/References/ReferenceCommands.cs',
}
COMPOSITION = ROOT / 'src/BookProof.App/Startup/StudioModules.targets'
MODULE_DEFINITIONS = '.. FullStudioModules.Modules.OfType<IStudioCommandModule>().SelectMany( module => module.Definitions ),'
MATRIX = ROOT / 'docs/design/workspaces-v17/command-matrix.md'
COVERAGE = sorted((ROOT / 'docs/design').glob('*/command-coverage.md'))
SOURCES = (ROOT / 'src',)
TESTS = (ROOT / 'tests',)
GENERATED = {'obj', 'bin'}
PLACEMENT_PARTS = ('Ribbon', 'Menu', 'Workspaces', 'PrintRibbons', 'Toolbar')
DEFINITION = re.compile(r'new\( "([a-z0-9-]+)", (?:UiText\.Format\([^)]*\)|[^,]+), UiText\.(\w+)')
TABLE_ACTIONS = ROOT / 'src/BookProof.App/Commands/TableEditingCommands.cs'
CATEGORY_COMMANDS = ROOT / 'src/BookProof.Findings/ValidationCategoryCommands.cs'
CATEGORY_MENU = ROOT / 'src/BookProof.App/Commands/ValidationCategoryMenu.cs'
WORKSPACES = ROOT / 'src/BookProof.App/Studio/Shell/Workspaces/StudioWorkspaces.cs'
WORKSPACE_IDS = 'StudioWorkspaces.WorkspaceCommands'
WORKSPACE_BINDING = re.compile(
    r'^\s*foreach\s*\( var \( kind, command, _ \) in WorkspaceCommands \)\s*\{\s*'
    r'router\.Register\( command, \(\) => open\( kind \), \(\) => unavailable\( kind \) \);', re.MULTILINE)
WORKSPACE_REGISTRATION = re.compile(
    r'^\s*StudioWorkspaces\.Register\( _commandRouter, SwitchWorkspaceAsync, WorkspaceUnavailable \);', re.MULTILINE)
TABLE_IDS = 'TableEditingCommands.Ids'
CATEGORY_IDS = 'ValidationCategoryCommands.Ids'
CATEGORY_PLACEMENT = re.compile(r'^\s*RibbonIconMenu\([^;\n]*,\s*ValidationCategoryMenu\.Choices\(\)\s*\)', re.MULTILINE)
TABLE_OWNERS = 'src/BookProof.App/Studio/'
CONSTANT = re.compile(r'const string (\w+) = "([a-z0-9-]+)"')
REGISTER = re.compile(r'^[ \t]*(?:\w+[^;{}\r\n]*\)\s*=>\s*)?_commandRouter\.Register\(\s*'
                      r'(\[[^\[\]]*\]|[\w.]+|"[a-z0-9-]+")\s*,', re.MULTILINE)
REGISTER_PAIRS = re.compile(r'^[ \t]*foreach\s*\(\s*var\s*\(\s*(\w+)\s*,\s*\w+\s*\)\s*in\s+new\[\]\s*'
                            r'\{([^{}]+)\}\s*\)\s*\{\s*_commandRouter\.Register\(\s*\1\s*,', re.MULTILINE)
COMMAND_KEY = re.compile(r'"[a-z0-9-]+"|\w+(?:\.\w+)*')


def files(folders):
    for folder in folders:
        for path in sorted(folder.rglob('*.cs')):
            if not GENERATED & set(path.parts):
                yield path


def studio_modules(manifest=COMPOSITION):
    """Follow the full edition's feature imports in the order used by both Studio builds."""
    for item in ET.parse(manifest).iter():
        if item.tag == 'Import':
            yield from studio_modules(manifest.parent / item.attrib['Project'])
        elif item.tag == 'BookProofModuleReference' and 'StudioModule' in item.attrib:
            yield item.attrib['StudioModule']


def module_catalog(sources, manifest=COMPOSITION):
    """Expand the full edition's command modules in startup order, resolving each ID in its declaring type."""
    modules = {namespace[1] + '.' + path.stem: path for path, text in sources.items()
               if 'IStudioCommandModule' in text and (namespace := re.search(r'namespace ([\w.]+);', text))}
    definitions = []
    handlers = {}
    surfaces = {}
    for name in studio_modules(manifest):
        if name not in modules:
            continue
        path = modules[name]
        text = sources[path]
        for command in sorted(set(re.findall(r'\b(\w+)\.CommandId\b', text))):
            owner = path.with_name(command + '.cs')
            identifier = dict(CONSTANT.findall(sources[owner]))['CommandId']
            if re.search(rf'^\s*services\.AddSingleton<IStudioContentCommand, {command}>\(\);', text, re.MULTILINE):
                handlers.setdefault(identifier, []).append(owner)
            text = re.sub(rf'\b{command}\.CommandId\b', f'"{identifier}"', text)
        for surface, identifier in re.findall(r'\( (StudioCommandSurface\.\w+), "([a-z0-9-]+)" \)', text):
            surfaces.setdefault(identifier, set()).add(surface)
        definitions.append(text)
    return '\n'.join(definitions), handlers, surfaces


def projected_commands():
    """Read the ID lists used by the picker and menu adapters, including the named category reset."""
    layouts = WORKSPACES.read_text(encoding='utf-8')
    entries = layouts.split('[] WorkspaceCommands =', 1)[1].split('];', 1)[0]
    workspaces = re.findall(r'^\s*\( WorkspaceKind\.\w+, "([a-z0-9-]+)", "[a-z0-9-]+" \)', entries, re.MULTILINE)
    actions = TABLE_ACTIONS.read_text(encoding='utf-8')
    categories = CATEGORY_COMMANDS.read_text(encoding='utf-8')
    menu = CATEGORY_MENU.read_text(encoding='utf-8')
    constants = dict(CONSTANT.findall(categories))
    tables = re.findall(r'^\s*new\( "([a-z0-9-]+)", TableOperation\.', actions, re.MULTILINE)
    choices = re.findall(r'^\s*\( ("[a-z0-9-]+"|\w+), (?:null|ValidationRuleFamily\.\w+) \)', categories, re.MULTILINE)
    filters = [key.strip('"') if key.startswith('"') else constants[key] for key in choices]

    def projection(source, ids):
        category = re.search(r'UiText\.(\w+),\s*Icon:', source)[1]
        return [(key, category) for key in ids]

    return {
        '.. StudioWorkspaces.Definitions,': (WORKSPACE_IDS, projection(layouts, workspaces)),
        '.. TableEditingCommands.Definitions,': (TABLE_IDS, projection(actions, tables)),
        '.. ValidationCategoryMenu.Definitions(),': (CATEGORY_IDS, projection(menu, filters)),
    }


def catalog(module_definitions, projections=None):
    """The identifiers of the catalog in its order, each with the name of its category resource."""
    source = CATALOG.read_text(encoding='utf-8')
    for marker, path in CATALOG_PARTS.items():
        source = source.replace(marker, path.read_text(encoding='utf-8'))
    source = source.replace(MODULE_DEFINITIONS, module_definitions)
    if projections is None:
        projections = projected_commands()
    # Expand at the spread site. Appending at the end would change the palette's order.
    split = '(' + '|'.join(map(re.escape, projections)) + ')'
    result = []
    for part in re.split(split, source):
        result.extend(projections[part][1] if part in projections else DEFINITION.findall(part))
    return result


def registration_keys(source):
    """Only literal, constant or complete projected key lists in the first argument prove registration."""
    keys = set()
    if '_commandRouter.Register(' not in source:
        return keys
    for argument in REGISTER.findall(source):
        for value in argument.strip('[]').split(','):
            key = value.strip()
            if COMMAND_KEY.fullmatch(key):
                keys.add(key)
            elif key.startswith('.. ') and key[3:] in (TABLE_IDS, CATEGORY_IDS):
                keys.add(key[3:])
    # A tuple list proves its literal keys only if the loop registers its first field under that same variable.
    for _, pairs in REGISTER_PAIRS.findall(source):
        keys.update(re.findall(r'^\s*\(\s*("[a-z0-9-]+")\s*,', pairs, re.MULTILINE))
    return keys


def workspace_registered(sources):
    """The complete command loop and the host call are both required, even in editions with fewer layouts."""
    return WORKSPACE_BINDING.search(sources[WORKSPACES]) is not None and any(
        WORKSPACE_REGISTRATION.search(text) for path, text in sources.items() if path.name.startswith('StudioWindow.'))


def relative(path):
    return path.relative_to(ROOT).as_posix()


def rows():
    sources = {path: path.read_text(encoding='utf-8') for path in files(SOURCES) if path != CATALOG and path not in CATALOG_PARTS.values()}
    tests = {path: path.read_text(encoding='utf-8') for path in files(TESTS)}
    coverage = {path: path.read_text(encoding='utf-8') for path in COVERAGE}
    constants = {}
    registrations = {}
    for path, text in sources.items():
        if keys := registration_keys(text):
            registrations[path] = keys
        for name, value in CONSTANT.findall(text):
            constants.setdefault(value, set()).update((name, f'{path.stem}.{name}'))
    if workspace_registered(sources):
        registrations.setdefault(WORKSPACES, set()).add(WORKSPACE_IDS)
    definitions, module_handlers, surfaces = module_catalog(sources)
    placement_sources = {path: text for path, text in sources.items() if any(part in path.as_posix() for part in PLACEMENT_PARTS)}
    placement_surfaces = {path: set(re.findall(r'StudioCommandSurface\.\w+', text)) for path, text in placement_sources.items()}
    projections = projected_commands()
    owners = {identifier: owner for owner, group in projections.values() for identifier, _ in group}
    category_menus = {path for path, text in placement_sources.items() if CATEGORY_PLACEMENT.search(text)}
    for identifier, category in catalog(definitions, projections):
        literal = f'"{identifier}"'
        # Each typed handler owns its CommandId. A bare CommandId in another class cannot register this one.
        names = {literal} | (constants.get(identifier, set()) - {'CommandId'})
        if owner := owners.get(identifier):
            names.add(owner)
        placements = [path for path, text in placement_sources.items()
                      if literal in text or not placement_surfaces[path].isdisjoint(surfaces.get(identifier, ()))
                      or (owner == CATEGORY_IDS and path in category_menus)]
        handlers = [path for path, keys in registrations.items() if not keys.isdisjoint(names)]
        handlers.extend(module_handlers.get(identifier, ()))
        registered = bool(handlers)
        if not registered and not owner:
            # For unresolved legacy tables only, point to the window files that name the ID.
            naming = [path for path, text in sources.items() if literal in text]
            handlers = table_owners(naming, placements)
        yield {
            'id': identifier,
            'category': category,
            'registered': registered,
            'handlers': [relative(path) for path in handlers],
            'placements': [relative(path) for path in placements],
            'tests': [relative(path) for path, text in tests.items() if literal in text],
            'coverage': [path.parent.name for path, text in coverage.items() if f'`{identifier}`' in text],
        }


def table_owners(naming, placements):
    """The window files that name a table-registered command: those outside the placements when there are any."""
    window = [path for path in naming if TABLE_OWNERS in path.as_posix()]
    return [path for path in window if path not in placements] or window


def short(paths):
    return '<br>'.join(f'`{Path(path).name}`' for path in paths) if paths else '—'


def render():
    table = list(rows())
    without = {key: [row['id'] for row in table if not row[key]] for key in ('handlers', 'placements', 'tests', 'coverage')}
    lines = [
        '# Command matrix',
        '',
        'Generated by `python3 scripts/command_matrix.py` from the command catalog and the sources; do not edit by hand.',
        'It is a snapshot: regenerate it after adding commands or tests (`--check` reports whether it is current).',
        '`tests/ci/test_command_matrix.py` computes the same matrix from the sources on every run and fails when a command',
        'is dropped from it or when the commands named by no test grow. It is the auditable matrix of',
        '[#471](https://github.com/VasoliChatGPTOrg/BookProof/issues/471): every command identifier with the file that',
        'registers its handler, the ribbon, menu or workspace files that place it, the test files that name it and the',
        'coverage documents (`docs/design/*/command-coverage.md`) that describe it. A file that names a command is where to',
        'look, not proof of behaviour.',
        '',
        '## Summary',
        '',
        f'- Commands in the catalog: {len(table)}',
        f'- Registered by literal, constant, module or complete ID list: {sum(row["registered"] for row in table)}; other tables (files naming the ID): {sum(not row["registered"] and bool(row["handlers"]) for row in table)}',
        f'- Named by no window file (their identifiers are composed at run time from a prefix): {len(without["handlers"])}',
        f'- Placed in no ribbon, menu or workspace file (reachable through the command search and shortcuts): {len(without["placements"])}',
        f'- Named by no test: {len(without["tests"])}',
        f'- Described by no coverage document: {len(without["coverage"])}',
        '',
    ]
    for title, key in (('Commands named by no window file', 'handlers'), ('Commands named by no test', 'tests'), ('Commands described by no coverage document', 'coverage')):
        lines += [f'### {title}', '', ', '.join(f'`{identifier}`' for identifier in without[key]) or 'None.', '']
    lines += ['## Matrix', '', '| Command | Category | Handler | Placement | Tests | Coverage |', '| --- | --- | --- | --- | --- | --- |']
    lines += [f'| `{row["id"]}` | {row["category"]} | {short(row["handlers"])} | {short(row["placements"])} | {short(row["tests"])} | {", ".join(row["coverage"]) or "—"} |' for row in table]
    return '\n'.join(lines) + '\n'


def main(arguments):
    text = render()
    if '--check' in arguments:
        if not MATRIX.exists() or MATRIX.read_text(encoding='utf-8') != text:
            print(f'{relative(MATRIX)} is out of date; run python3 scripts/command_matrix.py')
            return 1
        return 0
    MATRIX.write_text(text, encoding='utf-8')
    print(f'Wrote {relative(MATRIX)}')
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
