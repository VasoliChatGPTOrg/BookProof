#!/usr/bin/env python3
"""Plan and materialize a single, immutable package composition for platform builds."""
import argparse
from fnmatch import fnmatchcase
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import subprocess
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
REGISTRY = 'build/modules.json'
WORK = '.bookproof/modules'
CACHE = '.bookproof/module-cache'
# Changes to the toolchain, shared build policy or module builder invalidate all
# module inputs. Other shared inputs must be declared by their module owner.
GLOBAL_INPUTS = ('global.json', '.editorconfig', 'Directory.Build.*',
                 'Directory.Packages.props', 'NuGet.Config', 'nuget.config',
                 'scripts/module_build.py', '.github/workflows/build.yml')
PACKAGE_ID = re.compile(r'BookProof\.Module\.[A-Za-z0-9][A-Za-z0-9_.-]*\Z')
BASE_VERSION = re.compile(r'[0-9]+\.[0-9]+\.[0-9]+\Z')


def canonical(value):
    return json.dumps(value, sort_keys=True, separators=(',', ':')).encode()


def digest(value):
    return hashlib.sha256(canonical(value)).hexdigest()


def file_sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def safe_path(value):
    path = PurePosixPath(value)
    if not value or path.is_absolute() or '..' in path.parts or '\\' in value:
        raise ValueError(f'Unsafe repository-relative path: {value}')
    return path.as_posix()


def matches(path, pattern):
    return path == pattern or path.startswith(pattern.rstrip('/') + '/') or fnmatchcase(path, pattern)


def tracked(root):
    raw = subprocess.check_output(['git', 'ls-files', '-s', '-z'], cwd=root)
    files = {}
    for record in raw.decode().split('\0'):
        if not record:
            continue
        meta, path = record.split('\t', 1)
        mode, sha, stage = meta.split()
        if stage != '0':
            raise ValueError(f'Unmerged path: {path}')
        files[path] = (mode, sha)
    return files


def plan(registry, files):
    if registry.get('schema') != 1 or not isinstance(registry.get('modules'), list):
        raise ValueError('Unsupported module registry schema')
    modules = {}
    projects = set()
    for m in registry['modules']:
        name = m['id']
        project = safe_path(m['project'])
        if (not PACKAGE_ID.fullmatch(name) or name.lower() in modules
                or not BASE_VERSION.fullmatch(m['version'])
                or not project.endswith('.csproj') or project not in files
                or project in projects):
            raise ValueError(f'Invalid or duplicate module: {name}')
        projects.add(project)
        tests = m.get('tests', [])
        if not tests:
            raise ValueError(f'Module {name} must declare package-level tests')
        for test in tests:
            if safe_path(test['project']) not in files or test['kind'] not in ('test', 'run'):
                raise ValueError(f'Invalid test project for {name}: {test}')
        for pattern in m.get('inputs', []):
            safe_path(pattern)
        modules[name.lower()] = m
    result, visiting = {}, set()

    def visit(key):
        if key in result:
            return
        if key in visiting or key not in modules:
            raise ValueError(f'Cycle or unknown module dependency: {key}')
        visiting.add(key)
        m = modules[key]
        dependencies = [d.lower() for d in m.get('dependencies', [])]
        if len(set(dependencies)) != len(dependencies):
            raise ValueError(f'Duplicate dependencies of {m["id"]}')
        for dependency in dependencies:
            visit(dependency)
        inputs = [str(PurePosixPath(m['project']).parent),
                  *(str(PurePosixPath(t['project']).parent) for t in m['tests']),
                  *m.get('inputs', []), *GLOBAL_INPUTS]
        source = {p: files[p] for p in sorted(files) if any(matches(p, x) for x in inputs)}
        deps = {result[d]['id']: result[d]['version'] for d in dependencies}
        fingerprint = digest({'module': m, 'files': source, 'dependencies': deps})
        result[key] = {**m, 'fingerprint': fingerprint,
                       'version': m['version'] + '-ci.h' + fingerprint[:32],
                       'resolved_dependencies': deps}
        visiting.remove(key)

    for key in sorted(modules):
        visit(key)
    entries = list(result.values())
    return {'schema': 1, 'key': digest(entries), 'modules': entries}


def write_xml(path, element):
    path.parent.mkdir(parents=True, exist_ok=True)
    ET.indent(element)
    ET.ElementTree(element).write(path, encoding='utf-8', xml_declaration=True)


def write_references(root, composition):
    work = root / WORK
    work.mkdir(parents=True, exist_ok=True)
    props = ET.Element('Project')
    group = ET.SubElement(props, 'PropertyGroup')
    ET.SubElement(group, 'BookProofUsePrebuiltModules', Condition="'$(BookProofUsePrebuiltModules)' == ''").text = 'true'
    ET.SubElement(group, 'RestoreAdditionalProjectSources').text = '$(RestoreAdditionalProjectSources);$(MSBuildThisFileDirectory)feed'
    write_xml(work / 'ModuleVersions.props', props)
    targets = ET.Element('Project')
    items = ET.SubElement(targets, 'ItemGroup', Condition="'$(BookProofUsePrebuiltModules)' == 'true'")
    for m in composition['modules']:
        item = ET.SubElement(items, 'BookProofModuleReference', Update=m['id'])
        ET.SubElement(item, 'Version').text = '[' + m['version'] + ']'
        ET.SubElement(item, 'BookProofResolvedModule').text = 'true'
        allowed = []
        for consumer in composition['modules']:
            if m['id'].lower() in [d.lower() for d in consumer.get('dependencies', [])]:
                allowed.append("'$(BookProofBuildingModule)' == '" + consumer['id'] + "'")
        allowed.append("('$(BookProofBuildingModule)' == '" + m['id'] + "' And '$(BookProofModulePackageTest)' == 'true')")
        ET.SubElement(item, 'BookProofAllowedDependency', Condition=' Or '.join(allowed)).text = 'true'
    ET.SubElement(items, 'PackageReference', Include='@(BookProofModuleReference)')
    guard = ET.SubElement(targets, 'Target', Name='BookProofValidateModuleReferences',
                          BeforeTargets='CollectPackageReferences;PrepareForBuild',
                          Condition="'$(BookProofUsePrebuiltModules)' == 'true'")
    ET.SubElement(guard, 'Error', Condition="'%(BookProofModuleReference.BookProofResolvedModule)' != 'true' And '%(BookProofModuleReference.Identity)' != ''",
                  Text='Unregistered prebuilt module %(BookProofModuleReference.Identity)')
    ET.SubElement(guard, 'Error',
                  Condition="'$(BookProofBuildingModule)' != '' And '%(BookProofModuleReference.Identity)' != '' And '%(BookProofModuleReference.BookProofAllowedDependency)' != 'true'",
                  Text='Undeclared module dependency: $(BookProofBuildingModule) -> %(BookProofModuleReference.Identity)')
    # Source references bypass the binary composition and are forbidden in integrated mode.
    for m in composition['modules']:
        ET.SubElement(guard, 'Error',
                      Condition="'%(PackageReference.Identity)' == '" + m['id'] + "' And '%(PackageReference.BookProofResolvedModule)' != 'true'",
                      Text='Use the locked BookProofModuleReference for ' + m['id'])
        project = m['project']
        expected = "$([System.IO.Path]::GetFullPath('$(MSBuildThisFileDirectory)../../" + project + "'))"
        ET.SubElement(guard, 'Error', Condition="'%(ProjectReference.FullPath)' == '" + expected + "'",
                      Text='Use BookProofModuleReference instead of ProjectReference for ' + m['id'])
    write_xml(work / 'ModuleReferences.targets', targets)
    solution = ET.parse(root / 'BookProof.slnx').getroot()
    removed = {m['project'] for m in composition['modules']}
    removed.update(t['project'] for m in composition['modules'] for t in m['tests'])
    for parent in solution.iter():
        for node in list(parent):
            if node.tag == 'Project':
                path = node.attrib['Path'].replace('\\', '/')
                if path in removed:
                    parent.remove(node)
                else:
                    node.set('Path', '../../' + path)
    write_xml(work / 'BookProof.Integrated.slnx', solution)


def package_metadata(path):
    with zipfile.ZipFile(path) as archive:
        names = [n for n in archive.namelist() if n.lower().endswith('.nuspec')]
        if len(names) != 1:
            raise ValueError(f'Invalid NuGet package: {path}')
        root = ET.fromstring(archive.read(names[0]))
        metadata = root.find('{*}metadata')
        return metadata.findtext('{*}id'), metadata.findtext('{*}version')


def verified_package(path, receipt, module):
    if not path.is_file() or not receipt.is_file():
        return False
    try:
        value = json.loads(receipt.read_text())
        identity = package_metadata(path)
        return (value == {'fingerprint': module['fingerprint'], 'sha256': file_sha(path)}
                and identity[0].lower() == module['id'].lower()
                and identity[1].lower() == module['version'].lower())
    except (ValueError, OSError, KeyError, AttributeError, TypeError, zipfile.BadZipFile, ET.ParseError):
        return False


def invoke(root, *args):
    subprocess.run(args, cwd=root, check=True)


def materialize(root, composition):
    work = root / WORK
    cache = root / CACHE
    feed = work / 'feed'
    cache.mkdir(parents=True, exist_ok=True)
    if feed.exists():
        shutil.rmtree(feed)
    feed.mkdir(parents=True)
    write_references(root, composition)
    locked = []
    for m in composition['modules']:
        name = m['id'] + '.' + m['version'] + '.nupkg'
        package, receipt = cache / name, cache / (name + '.json')
        destination = feed / name
        reused = verified_package(package, receipt, m)
        if reused:
            shutil.copy2(package, destination)
        else:
            # The same toolchain and build/test/pack path is shared by every module.
            # Dependencies already exist in the feed in topological order.
            with_build = ('-c', 'Release', '-m:1',
                          '-p:BookProofBuildingModule=' + m['id'],
                          '-p:PackageId=' + m['id'], '-p:PackageVersion=' + m['version'],
                          '-p:RepositoryUrl=https://github.com/VasoliChatGPTOrg/BookProof')
            invoke(root, 'dotnet', 'build', m['project'], *with_build)
            invoke(root, 'dotnet', 'pack', m['project'], '--no-build', '-o', str(feed), *with_build)
            if not destination.is_file() or package_metadata(destination) != (m['id'], m['version']):
                raise RuntimeError(f'Expected exact package {name}')
            # Tests run against the freshly produced package, not an unrelated
            # source rebuild; a package is reusable only after tests succeed.
            for test in m['tests']:
                project = test['project']
                invoke(root, 'dotnet', 'build', project, '-c', 'Release', '-m:1',
                       '-p:BookProofBuildingModule=' + m['id'], '-p:BookProofModulePackageTest=true')
                invoke(root, 'dotnet', test['kind'], '--project' if test['kind'] == 'run' else project,
                       *([project] if test['kind'] == 'run' else []), '-c', 'Release', '--no-build')
            shutil.copy2(destination, package)
            receipt.write_text(json.dumps({'fingerprint': m['fingerprint'], 'sha256': file_sha(package)}))
        locked.append({'id': m['id'], 'version': m['version'], 'fingerprint': m['fingerprint'],
                       'dependencies': m['resolved_dependencies'], 'package': name,
                       'sha256': file_sha(destination)})
        print(f"{'Reused' if reused else 'Built and tested'} {m['id']} {m['version']}", flush=True)
    (work / 'composition.lock.json').write_text(json.dumps({'schema': 1, 'modules': locked}, indent=2) + '\n')
    # Keep the cache bounded to the current composition. Older exact-key caches
    # remain immutable; a missing/evicted entry is rebuilt, never guessed.
    keep = {x['package'] for x in locked}
    keep |= {name + '.json' for name in keep}
    for path in cache.iterdir():
        if path.is_file() and path.name not in keep:
            path.unlink()
    return locked


def verify(root):
    work = root / WORK
    value = json.loads((work / 'composition.lock.json').read_text())
    if value['schema'] != 1:
        raise ValueError('Unsupported composition lock')
    expected = plan(json.loads((root / REGISTRY).read_text()), tracked(root))
    modules = value['modules']
    if [(m['id'], m['version'], m['fingerprint']) for m in modules] != [
            (m['id'], m['version'], m['fingerprint']) for m in expected['modules']]:
        raise ValueError('Composition does not match this checkout')
    for m in modules:
        path = work / 'feed' / (m['id'] + '.' + m['version'] + '.nupkg')
        if file_sha(path) != m['sha256'] or package_metadata(path) != (m['id'], m['version']):
            raise ValueError(f'Invalid composition package: {m["id"]}')
    # Regenerate the references from this checkout, rather than trusting
    # downloaded MSBuild XML.
    write_references(root, expected)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('mode', choices=('plan', 'build', 'verify'))
    args = parser.parse_args()
    if args.mode == 'verify':
        verify(ROOT)
        return
    composition = plan(json.loads((ROOT / REGISTRY).read_text()), tracked(ROOT))
    if args.mode == 'plan':
        outputs = {'has_modules': 'true' if composition['modules'] else 'false',
                   'key': composition['key'],
                   'solution': WORK + '/BookProof.Integrated.slnx' if composition['modules'] else 'BookProof.slnx'}
        print(f"{len(composition['modules'])} registered modules")
        if os.environ.get('GITHUB_OUTPUT'):
            with open(os.environ['GITHUB_OUTPUT'], 'a') as out:
                for name, value in outputs.items():
                    print(f'{name}={value}', file=out)
        return
    if composition['modules']:
        materialize(ROOT, composition)


if __name__ == '__main__':
    main()
