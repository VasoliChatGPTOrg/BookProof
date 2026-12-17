#!/usr/bin/env python3
"""Plan and materialize a single, immutable package composition for platform builds."""
import argparse
from bisect import bisect_left
from concurrent.futures import FIRST_COMPLETED, ThreadPoolExecutor, wait
from contextlib import contextmanager
from fnmatch import fnmatchcase
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import subprocess
import tempfile
import time
import xml.etree.ElementTree as ET
import zipfile
from auto_cleanup import integration_format_paths

ROOT = Path(__file__).resolve().parents[1]
REGISTRY = 'build/modules.json'
PRINT_PROJECT = 'src/BookProof.Print/BookProof.Print.csproj'
WORK = '.bookproof/modules'
CACHE = '.bookproof/module-cache'
REPORTS = '.bookproof/module-reports'
PACKAGE_DOCUMENTS = ('build/module-package/README.md', 'LICENSE', 'THIRD-PARTY-NOTICES.md')
# Integration suites are not assignable to a module; each module owns separate tests.
INTEGRATION_TESTS = {'tests/BookProof.Tests/BookProof.Tests.csproj',
                     'tests/BookProof.App.Tests/BookProof.App.Tests.csproj',
                     'tests/BookProof.SingleView.Tests/BookProof.SingleView.Tests.csproj'}
# Changes to the toolchain, shared build policy or module builder invalidate all
# module inputs. Other shared inputs must be declared by their module owner.
GLOBAL_INPUTS = ('global.json', '.editorconfig', 'Directory.Build.*',
                 'Directory.Packages.props', 'NuGet.Config', 'nuget.config',
                 'scripts/module_build.py', '.github/actions/verification-summary/sarif.cjs',
                 '.github/actions/verification-summary/action.yml',
                 'BookProof.slnx.DotSettings', '.github/workflows/module.yml', 'scripts/module_matrix.py',
                 'scripts/auto_cleanup.py', 'tools/BookProof.CodeMetrics',
                 'scripts/scoped_quality.py', 'qodana.yaml', '.github/workflows/qodana.yml', *PACKAGE_DOCUMENTS)
PACKAGE_ID = re.compile(r'BookProof\.Module\.[A-Za-z0-9][A-Za-z0-9_.-]*\Z')
BASE_VERSION = re.compile(r'[0-9]+\.[0-9]+\.[0-9]+\Z')
SOURCE_COMMIT = re.compile(r'(?:[0-9a-f]{40}|[0-9a-f]{64})\Z')
SOURCE_REPOSITORY = 'https://github.com/VasoliChatGPTOrg/BookProof'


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


class InputIndex:
    """Index one Git snapshot. Reuse shared pattern matches only within this plan."""

    def __init__(self, files):
        self.files = files
        self.paths = sorted(files)
        self.submodules = submodules_of(files)
        self.matches = {}

    def select(self, patterns):
        selected = set()
        for pattern in patterns:
            if pattern not in self.matches:
                self.matches[pattern] = tuple(self._matching_paths(pattern))
            selected.update(self.matches[pattern])
        return {path: self.files[path] for path in sorted(selected)}

    def _matching_paths(self, pattern):
        # A declared subtree inside a Git submodule is represented by its gitlink.
        for path in self.submodules:
            if pattern.startswith(path + '/'):
                yield path
        prefix = pattern.rstrip('/') + '/'
        if any(char in pattern for char in '*?['):
            for path in self.paths:
                if path.startswith(prefix) or fnmatchcase(path, pattern):
                    yield path
            return
        if pattern in self.files:
            yield pattern
        for index in range(bisect_left(self.paths, prefix), len(self.paths)):
            path = self.paths[index]
            if not path.startswith(prefix):
                break
            yield path


def submodules_of(source):
    return [path for path, (mode, _) in source.items() if mode == '160000']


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
    test_projects = set()
    owned_roots = []
    index = InputIndex(files)

    def claim(project):
        directory = PurePosixPath(project).parent
        if any(directory == other or directory in other.parents or other in directory.parents for other in owned_roots):
            raise ValueError(f'Overlapping project ownership: {directory}')
        owned_roots.append(directory)
    for m in registry['modules']:
        name = m['id']
        project = safe_path(m['project'])
        if (not PACKAGE_ID.fullmatch(name) or name.lower() in modules
                or not BASE_VERSION.fullmatch(m['version'])
                or not project.endswith('.csproj') or project not in files
                or project in projects):
            raise ValueError(f'Invalid or duplicate module: {name}')
        claim(project)
        projects.add(project)
        assets = m.get('assets', [])
        if (not isinstance(assets, list)
                or any(not isinstance(asset, str) or asset == '.' or safe_path(asset) != asset for asset in assets)
                or len(assets) != len(set(assets))):
            raise ValueError(f'Invalid package assets for module {name}')
        tests = m.get('tests', [])
        if not tests:
            raise ValueError(f'Module {name} must declare package-level tests')
        for test in tests:
            path = safe_path(test['project'])
            if (path not in files or not path.endswith('.csproj') or test['kind'] not in ('test', 'run')
                    or 'macos' in test and (not isinstance(test['macos'], bool) or test['kind'] != 'run')
                    or path in test_projects or path in INTEGRATION_TESTS):
                raise ValueError(f'Invalid or shared test project for {name}: {test}')
            claim(path)
            test_projects.add(path)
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
                  *(safe_path(pattern) for pattern in m.get('inputs', [])), *GLOBAL_INPUTS]
        source = index.select(inputs)
        deps = {result[d]['id']: result[d]['version'] for d in dependencies}
        fingerprint = digest({'module': m, 'files': source, 'dependencies': deps})
        result[key] = {**m, 'fingerprint': fingerprint,
                       'version': m['version'] + '-ci.h' + fingerprint[:32],
                       'resolved_dependencies': deps,
                       'submodules': submodules_of(source)}
        visiting.remove(key)

    for key in sorted(modules):
        visit(key)
    entries = list(result.values())
    contracts = []
    contract_ids = set()
    for test in registry.get('contracts', []):
        name = test['id']
        project = safe_path(test['project'])
        deps = test['dependencies']
        if (not re.fullmatch(r'[A-Za-z0-9_-]+', name) or name in contract_ids
                or project not in files or project in test_projects or project in INTEGRATION_TESTS
                or not project.endswith('.csproj') or not deps or len(set(d.lower() for d in deps)) != len(deps)
                or test['kind'] not in ('test', 'run')
                or any(d.lower() not in result for d in deps)):
            raise ValueError(f'Invalid inter-module contract: {name}')
        claim(project)
        contract_ids.add(name)
        test_projects.add(project)
        versions = {result[d.lower()]['id']: result[d.lower()]['version'] for d in deps}
        scope = [str(PurePosixPath(project).parent), *(safe_path(pattern) for pattern in test.get('inputs', [])), *GLOBAL_INPUTS]
        source = index.select(scope)
        contracts.append({**test, 'key': digest({'test': test, 'source': source, 'dependencies': versions}),
                          'submodules': submodules_of(source)})
    return {'schema': 1, 'key': digest(entries), 'modules': entries, 'contracts': contracts,
            'has_prebuilt_print': any(m['project'] == PRINT_PROJECT for m in entries)}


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
    for m in composition['modules']:
        project = "$([MSBuild]::NormalizePath('$(MSBuildThisFileDirectory)', '../../" + m['project'] + "'))"
        producing = "'$(BookProofBuildingModule)' == '" + m['id'] + "' And '$(MSBuildProjectFullPath)' == " + project
        # Global PackageId/PackageVersion also apply to project references during
        # NuGet graph discovery. Set them only on the project that owns the package.
        metadata = ET.SubElement(props, 'PropertyGroup', Condition=producing)
        ET.SubElement(metadata, 'PackageId').text = m['id']
        ET.SubElement(metadata, 'PackageVersion').text = m['version']
        ET.SubElement(metadata, 'RepositoryUrl').text = 'https://github.com/VasoliChatGPTOrg/BookProof'
        ET.SubElement(metadata, 'PackageReadmeFile').text = PurePosixPath(PACKAGE_DOCUMENTS[0]).name
        documents = ET.SubElement(props, 'ItemGroup', Condition=producing)
        for document in PACKAGE_DOCUMENTS:
            ET.SubElement(documents, 'None', Include='$(MSBuildThisFileDirectory)../../' + document, Pack='true', PackagePath='/')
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
        for contract in composition.get('contracts', []):
            if m['id'].lower() in [d.lower() for d in contract['dependencies']]:
                allowed.append("'$(BookProofBuildingModule)' == 'contract." + contract['id'] + "'")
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
        expected = "$([MSBuild]::NormalizePath('$(MSBuildThisFileDirectory)', '../../" + project + "'))"
        ET.SubElement(guard, 'Error', Condition="'%(ProjectReference.FullPath)' == " + expected,
                      Text='Use BookProofModuleReference instead of ProjectReference for ' + m['id'])
    write_xml(work / 'ModuleReferences.targets', targets)
    solution = ET.parse(root / 'BookProof.slnx').getroot()
    removed = {m['project'] for m in composition['modules']}
    removed.update(t['project'] for m in composition['modules'] for t in m['tests'])
    removed.update(t['project'] for t in composition.get('contracts', []))
    for parent in solution.iter():
        for node in list(parent):
            if node.tag == 'Project':
                path = node.attrib['Path'].replace('\\', '/')
                if path in removed:
                    parent.remove(node)
                else:
                    node.set('Path', '../../' + path)
    write_xml(work / 'BookProof.Integrated.slnx', solution)
    settings = root / 'BookProof.slnx.DotSettings'
    if settings.is_file():
        shutil.copy2(settings, work / 'BookProof.Integrated.slnx.DotSettings')


def package_document_error(archive, metadata):
    """Check the actual distribution files even when the package matches its receipt."""
    readmes = metadata.findall('{*}readme')
    if len(readmes) != 1 or readmes[0].text != PurePosixPath(PACKAGE_DOCUMENTS[0]).name:
        return 'expected one manifest readme pointing to the packaged README'

    licenses = metadata.findall('{*}license')
    expression = ET.parse(ROOT / 'Directory.Build.props').findtext('PropertyGroup/PackageLicenseExpression')
    if (not expression or len(licenses) != 1 or licenses[0].get('type') != 'expression'
            or licenses[0].text != expression):
        return 'expected the repository license expression in the manifest'

    for source in PACKAGE_DOCUMENTS:
        name = PurePosixPath(source).name
        entries = [item for item in archive.infolist() if item.filename.casefold() == name.casefold()]
        if len(entries) != 1 or entries[0].filename != name:
            return f'expected one root package document {name}'
        expected = (ROOT / source).read_bytes()
        if not expected or entries[0].file_size != len(expected) or archive.read(entries[0]) != expected:
            return f'package document {name} differs from {source}'
    return None


def package_matches(path, module, source_commit):
    with zipfile.ZipFile(path) as archive:
        members = archive.infolist()
        names = [member.filename for member in members if member.filename.lower().endswith('.nuspec')]
        if len(names) != 1:
            raise ValueError(f'Invalid NuGet package: {path}')
        for asset in module.get('assets', []):
            entries = [member for member in members if member.filename == asset]
            if len(entries) != 1 or entries[0].file_size == 0:
                print(f'{path.name}: expected one nonempty package asset {asset}', flush=True)
                return False
        metadata = ET.fromstring(archive.read(names[0])).find('{*}metadata')
        if (metadata is None
                or metadata.findtext('{*}id', '').lower() != module['id'].lower()
                or metadata.findtext('{*}version', '').lower() != module['version'].lower()):
            return False
        if error := package_document_error(archive, metadata):
            print(f'{path.name}: {error}', flush=True)
            return False
    repository = metadata.find('{*}repository')
    if (repository is None or repository.get('type') != 'git'
            or repository.get('url') != SOURCE_REPOSITORY or repository.get('commit') != source_commit):
        print(f'{path.name}: expected repository metadata for {source_commit}', flush=True)
        return False

    # Some declared dependencies are compile-time only (for example Generators).
    # Every inter-module dependency that ships in the manifest must be declared
    # and must bind exactly to the composition version, in every framework group.
    locked = {name.lower(): '[' + version.lower() + ']'
              for name, version in module['resolved_dependencies'].items()}
    for dependency in metadata.findall('{*}dependencies//{*}dependency'):
        name = dependency.get('id', '').lower()
        version = dependency.get('version', '').lower()
        if name.startswith('bookproof.module.') and locked.get(name) != version:
            return False
    return True


def verified_receipt(path, receipt, module, tested_dependencies):
    if not path.is_file() or not receipt.is_file():
        return None
    try:
        value = json.loads(receipt.read_text())
        if (SOURCE_COMMIT.fullmatch(value['source_commit'])
                and value == {'fingerprint': module['fingerprint'], 'sha256': file_sha(path),
                              'source_commit': value['source_commit'], 'tested_dependencies': tested_dependencies}
                and package_matches(path, module, value['source_commit'])):
            return value
    except (ValueError, OSError, KeyError, AttributeError, TypeError, zipfile.BadZipFile, ET.ParseError):
        pass
    return None


def invoke(root, *args):
    subprocess.run(args, cwd=root, check=True)


def inspect_projects(root, module, projects, kind, jb, report_dir, codeql=None):
    """Prepare the analysis model, then fail on any own-source finding."""
    work = root / WORK
    solution = work / ('Inspect.' + kind + '.slnx')
    tree = ET.Element('Solution')
    for project in projects:
        ET.SubElement(tree, 'Project', Path='../../' + project)
    write_xml(solution, tree)
    settings = root / 'BookProof.slnx.DotSettings'
    if settings.is_file():
        shutil.copy2(settings, solution.with_name(solution.name + '.DotSettings'))
    # A scoped cleanup must reach a fixed point on the immutable checkout before inspection.
    # Test projects resolve the candidate package; source projects use only prior dependencies.
    patch = report_dir / (kind + '.patch')
    report_dir.mkdir(parents=True, exist_ok=True)
    env_args = ['BookProofBuildingModule=' + module['id']]
    if kind == 'tests':
        env_args.append('BookProofModulePackageTest=true')
    with module_stage(module['id'], 'Cleanup and Debug build', kind):
        invoke(root, 'env', *env_args, 'python3', 'scripts/auto_cleanup.py', '--jb', jb,
               '--patch', str(patch), '--solution', str(solution.relative_to(root)),
               '--owner', module['id'], '--part', kind)
        if patch.stat().st_size:
            # Only successfully verified corrections may be committed by a separate
            # trusted publisher; an analysis of the old SHA cannot pass.
            patch.with_suffix('.ready').write_text('verified\n')
            raise RuntimeError(f'Apply verified module cleanup patch: {patch}')
        patch.unlink()
    with module_stage(module['id'], 'InspectCode', kind):
        inspect_code(root, jb, solution, kind, env_args, report_dir)
    if codeql:
        invoke(root, 'env', *env_args, 'python3', 'scripts/scoped_quality.py', 'module',
               '--solution', str(solution.relative_to(root)), '--owner', module['id'],
               '--part', kind, '--output', str(report_dir / kind), '--codeql', codeql)


def inspect_code(root, jb, solution, kind, env_args, report_dir):
    work = root / WORK
    # An empty cleanup patch means the preceding Debug build still describes this checkout.
    # Reuse its generator outputs and resolved references in InspectCode.
    report = report_dir / (kind + '.sarif')
    # Public API usage needs the downstream projects. The full-source periodic
    # job enables SWEA on the complete solution; this job checks local findings.
    invoke(root, jb, 'inspectcode', str(solution), '--no-build', '--no-swea',
           '--severity=HINT',
           '--exclude=**/external/**;**/bin/**;**/obj/**',
           '--properties=' + ';'.join(env_args),
           '--caches-home=' + str(work / ('inspect-cache-' + kind)),
           '--format=Sarif', '--output=' + str(report))
    invoke(root, 'node', '.github/actions/verification-summary/sarif.cjs', str(report))


def package_name(module):
    return module['id'] + '.' + module['version'] + '.nupkg'


def cache_tested_package(root, module, package, source_commit, tested_dependencies):
    cache = root / CACHE
    cache.mkdir(parents=True, exist_ok=True)
    destination = cache / package_name(module)
    shutil.copy2(package, destination)
    receipt = {'fingerprint': module['fingerprint'], 'sha256': file_sha(destination),
               'source_commit': source_commit, 'tested_dependencies': tested_dependencies}
    destination.with_suffix('.nupkg.json').write_text(json.dumps(receipt))
    return receipt


def cached_receipt(root, module, tested_dependencies):
    package = root / CACHE / package_name(module)
    return verified_receipt(package, package.with_suffix('.nupkg.json'), module, tested_dependencies)


def cached_modules(root, composition):
    """Verify cached modules in dependency order against the selected package bytes."""
    receipts = {}
    by_id = {module['id']: module for module in composition['modules']}
    for module in composition['modules']:
        dependencies = dependency_closure(module, by_id)
        if dependencies.issubset(receipts):
            hashes = {name: receipts[name]['sha256'] for name in dependencies}
            if (receipt := cached_receipt(root, module, hashes)) is not None:
                receipts[module['id']] = receipt
    return receipts


def module_summary(module_id, text):
    """Only the matrix job for this module owns the current Actions step summary."""
    path = os.environ.get('GITHUB_STEP_SUMMARY')
    if not path or os.environ.get('MODULE_ID') != module_id:
        return
    try:
        with open(path, 'a', encoding='utf-8') as stream:
            print(text, file=stream)
    except OSError as error:
        # A reporting error must not mask the original analyzer failure.
        print(f'{module_id}: could not append module timing summary: {error}', flush=True)


@contextmanager
def module_stage(module_id, stage, part=None):
    """Keep aggregate log markers and report only non-overlapping phases on the job's runner."""
    label = f'{part} {stage}' if part else stage
    print(f'{module_id}: start {label}', flush=True)
    start = time.monotonic()
    status = 'failed'
    try:
        yield
        status = 'finished'
    finally:
        seconds = time.monotonic() - start
        preposition = 'in' if status == 'finished' else 'after'
        print(f'{module_id}: {status} {label} {preposition} {seconds:.2f}s', flush=True)
        if part:
            module_summary(module_id, f'| {part} | {stage} | {seconds:.2f} | {seconds / 60:.3f} | {status} |')


def build_one(root, module, jb, report_dir, codeql=None, *, source_commit):
    """One shared sequential pipeline; a failed inspection cannot publish."""
    module_summary(module['id'], f"### {module['id']} timings\n\n"
                   "Each phase runs on one runner. Setup and cache operations are excluded.\n\n"
                   "| Scope | Phase | Seconds | Runner minutes | Outcome |\n"
                   "| --- | --- | ---: | ---: | --- |")
    feed = root / WORK / 'feed'
    with module_stage(module['id'], 'source quality'):
        inspect_projects(root, module, [module['project']], 'source', jb, report_dir, codeql)
    with_build = ('-c', 'Release', '-m:1', '-p:BookProofBuildingModule=' + module['id'])
    destination = feed / package_name(module)
    with module_stage(module['id'], 'candidate build and packaging'):
        with module_stage(module['id'], 'Release build', 'source'):
            invoke(root, 'dotnet', 'build', module['project'], *with_build)
        with module_stage(module['id'], 'Pack and verify', 'source'):
            invoke(root, 'dotnet', 'pack', module['project'], '--no-build', '-p:BuildProjectReferences=false',
                   '-p:RepositoryUrl=' + SOURCE_REPOSITORY, '-p:RepositoryType=git', '-p:RepositoryCommit=' + source_commit,
                   '-o', str(feed), *with_build)
            if not destination.is_file() or not package_matches(destination, module, source_commit):
                raise RuntimeError(f'Expected exact package {destination.name}')
    with module_stage(module['id'], 'test source quality'):
        inspect_projects(root, module, [t['project'] for t in module['tests']], 'tests', jb, report_dir, codeql)
    # Own tests consume the isolated candidate package. Only after they pass
    # may materialize() promote its exact bytes as a reusable module build.
    # No second, untested compilation is used for promotion.
    for index, test in enumerate(module['tests'], start=1):
        project = test['project']
        with module_stage(module['id'], 'package tests ' + project):
            with module_stage(module['id'], 'Release build', f'test project {index}'):
                invoke(root, 'dotnet', 'build', project, '-c', 'Release', '-m:1',
                       '-p:BookProofBuildingModule=' + module['id'], '-p:BookProofModulePackageTest=true')
            with module_stage(module['id'], 'Run tests', f'test project {index}'):
                if test['kind'] == 'run':
                    invoke(root, 'env', 'BookProofBuildingModule=' + module['id'], 'BookProofModulePackageTest=true',
                           'dotnet', 'run', '--project', project, '-c', 'Release', '--no-build')
                else:
                    invoke(root, 'dotnet', 'test', project, '-c', 'Release', '--no-build',
                           '-p:BookProofBuildingModule=' + module['id'], '-p:BookProofModulePackageTest=true')
    return destination


def dependency_closure(module, by_id):
    found = set()
    pending = list(module['resolved_dependencies'])
    while pending:
        name = pending.pop()
        if name not in found:
            found.add(name)
            pending.extend(by_id[name]['resolved_dependencies'])
    return found


def checkout_submodules(root, submodules):
    if submodules:
        invoke(root, 'git', 'submodule', 'update', '--init', '--recursive', '--', *submodules)


def build_isolated(root, composition, module, jb, report_dir, codeql=None, *, source_commit):
    """No shared MSBuild obj/bin directories or mutable feeds between workers."""
    by_id = {m['id']: m for m in composition['modules']}
    with tempfile.TemporaryDirectory(prefix='bookproof-module-') as tmp:
        checkout = Path(tmp) / 'checkout'
        # A standalone clone has a real .git directory that the Qodana Docker
        # container can access; worktree .git pointers refer outside the mount.
        invoke(root, 'git', 'clone', '--local', '--no-hardlinks', '--no-checkout', str(root), str(checkout))
        invoke(checkout, 'git', 'checkout', '--detach', source_commit)
        try:
            checkout_submodules(checkout, module['submodules'])
            write_references(checkout, composition)
            local_feed = checkout / WORK / 'feed'
            local_feed.mkdir(parents=True)
            for dep in dependency_closure(module, by_id):
                name = package_name(by_id[dep])
                shutil.copy2(root / WORK / 'feed' / name, local_feed / name)
            package = build_one(checkout, module, jb, report_dir, codeql, source_commit=source_commit)
            destination = root / WORK / 'feed' / package.name
            shutil.copy2(package, destination)
            return destination
        finally:
            # Qodana's container may leave root-owned output in the isolated clone.
            if os.environ.get('GITHUB_ACTIONS') == 'true':
                invoke(root, 'sudo', 'chown', '-R', f'{os.getuid()}:{os.getgid()}', str(checkout))


def materialize(root, composition, jb='jb', workers=1, codeql=None, cache_only=False, *, source_commit):
    if not SOURCE_COMMIT.fullmatch(source_commit):
        raise ValueError('A full source commit is required to build a module composition')
    work = root / WORK
    cache = root / CACHE
    feed = work / 'feed'
    cache.mkdir(parents=True, exist_ok=True)
    if feed.exists():
        shutil.rmtree(feed)
    feed.mkdir(parents=True)
    lock = work / 'composition.lock.json'
    lock.unlink(missing_ok=True)
    write_references(root, composition)
    pending = {m['id']: m for m in composition['modules']}
    dependencies = {m['id']: dependency_closure(m, pending) for m in pending.values()}
    finished = {}
    failures = {}
    running = {}

    def record(m, destination, evidence=None):
        name = package_name(m)
        reused = evidence is not None
        if not reused:
            evidence = cache_tested_package(root, m, destination, source_commit, tested_hashes(m['id']))
        finished[m['id']] = {'id': m['id'], 'version': m['version'],
                             'dependencies': m['resolved_dependencies'], 'package': name,
                             **evidence}
        print(f"{'Reused' if reused else 'Inspected, built and tested'} {m['id']} {m['version']}", flush=True)

    def tested_hashes(module_id):
        return {name: finished[name]['sha256'] for name in sorted(dependencies[module_id])}

    def execute(m):
        report_dir = root / REPORTS / m['id']
        if workers == 1:
            checkout_submodules(root, m['submodules'])
            return build_one(root, m, jb, report_dir, codeql, source_commit=source_commit)
        return build_isolated(root, composition, m, jb, report_dir, codeql, source_commit=source_commit)

    with ThreadPoolExecutor(max_workers=workers) as pool:
        while pending or running:
            for key, m in list(pending.items()):
                if not set(m['resolved_dependencies']).issubset(finished):
                    continue
                name = package_name(m)
                if (evidence := cached_receipt(root, m, tested_hashes(key))) is not None:
                    destination = feed / name
                    shutil.copy2(cache / name, destination)
                    record(m, destination, evidence)
                    del pending[key]
                elif cache_only:
                    raise RuntimeError(f'Verified cached module is missing or invalid: {name}')
                elif len(running) < workers:
                    running[pool.submit(execute, m)] = m
                    del pending[key]
            if running:
                ready, _ = wait(running, return_when=FIRST_COMPLETED)
                for future in ready:
                    m = running.pop(future)
                    try:
                        package = future.result()
                    except Exception as error:
                        failures[m['id']] = error
                        print(f"Module {m['id']} failed: {error}", flush=True)
                    else:
                        record(m, package)
            elif pending and not any(set(m['resolved_dependencies']).issubset(finished) for m in pending.values()):
                if failures:
                    break
                raise RuntimeError('No ready module; invalid dependency graph')

    # The workflow also saves partial results after a failed build. Only files
    # accepted for this composition should take space in that retry cache.
    keep = {entry['package'] for entry in finished.values()}
    keep |= {name + '.json' for name in keep}
    for path in cache.iterdir():
        if path.is_file() and path.name not in keep:
            path.unlink()
    if failures:
        failed = sorted(failures)
        for module_id in sorted(pending):
            blocked_by = sorted(dependencies[module_id].intersection(failures))
            print(f"{module_id}: blocked by failed modules {', '.join(blocked_by)}", flush=True)
        raise RuntimeError(f"Module verification failed: {', '.join(failed)}") from failures[failed[0]]
    locked = [finished[m['id']] for m in composition['modules']]
    lock.write_text(json.dumps({'schema': 1, 'modules': locked}, indent=2) + '\n')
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
    by_id = {m['id']: m for m in modules}
    planned_by_id = {m['id']: m for m in expected['modules']}
    for m, planned in zip(modules, expected['modules']):
        name = package_name(planned)
        path = work / 'feed' / name
        dependencies = {dep: by_id[dep]['sha256'] for dep in dependency_closure(planned, planned_by_id)}
        if (m['package'] != name or m['dependencies'] != planned['resolved_dependencies']
                or m.get('tested_dependencies') != dependencies
                or not SOURCE_COMMIT.fullmatch(m.get('source_commit', ''))
                or file_sha(path) != m['sha256'] or not package_matches(path, planned, m['source_commit'])):
            raise ValueError(f'Invalid composition package: {m["id"]}')
    # Regenerate the references from this checkout, rather than trusting
    # downloaded MSBuild XML.
    write_references(root, expected)


def locked_package_hashes(root, dependencies):
    """Read the verified lock's package hashes for the transitive dependency closure."""
    lock = json.loads((root / WORK / 'composition.lock.json').read_text())
    modules = {module['id'].lower(): module for module in lock['modules']}
    packages = {}
    pending = list(dependencies)
    while pending:
        module = modules[pending.pop().lower()]
        if module['id'] in packages:
            continue
        packages[module['id']] = module['sha256']
        pending.extend(module['dependencies'])
    return packages


def contract_evidence_key(root, contract):
    return digest({'contract': contract['key'], 'packages': locked_package_hashes(root, contract['dependencies'])})


def run_contract(root, contract):
    name = contract['id']
    key = contract_evidence_key(root, contract)
    receipt = root / '.bookproof/contract-results' / (name + '.json')
    if receipt.is_file():
        try:
            if json.loads(receipt.read_text()) == {'key': key}:
                print(f'Reused verified contract {name}')
                return
        except (OSError, ValueError):
            pass
    project = contract['project']
    owner = 'BookProofBuildingModule=contract.' + name
    checkout_submodules(root, contract['submodules'])
    invoke(root, 'dotnet', 'build', project, '-c', 'Release', '-m:1', '-p:' + owner)
    if contract['kind'] == 'run':
        invoke(root, 'env', owner, 'dotnet', 'run', '--project', project, '-c', 'Release', '--no-build')
    else:
        invoke(root, 'dotnet', 'test', project, '-c', 'Release', '--no-build', '-p:' + owner)
    receipt.parent.mkdir(parents=True, exist_ok=True)
    receipt.write_text(json.dumps({'key': key}))


def native_test_matrix(composition):
    """Carries the owned external inputs alongside each native package test."""
    return [{'module': module['id'], 'project': test['project'], 'submodules': module['submodules'],
             'key': digest({'module': module['fingerprint'], 'project': test['project']})}
            for module in composition['modules'] for test in module['tests'] if test.get('macos')]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('mode', choices=('plan', 'build', 'verify', 'contract', 'contract-key', 'package-set-key', 'cache-status'))
    parser.add_argument('--jb', default='jb')
    parser.add_argument('--codeql')
    parser.add_argument('--contract')
    parser.add_argument('--module')
    parser.add_argument('--workers', type=int, default=1)
    parser.add_argument('--cache-only', action='store_true', help='Materialize only verified cached packages')
    args = parser.parse_args()
    if args.workers < 1:
        parser.error('--workers must be positive')
    if args.mode == 'verify':
        verify(ROOT)
        return
    if args.mode == 'package-set-key':
        if not args.module:
            parser.error('--module is required for the package set key')
        print(digest(locked_package_hashes(ROOT, [args.module])))
        return
    files = tracked(ROOT)
    composition = plan(json.loads((ROOT / REGISTRY).read_text()), files)
    if args.mode in ('contract', 'contract-key'):
        contract = next((test for test in composition['contracts'] if test['id'] == args.contract), None)
        if contract is None:
            parser.error('--contract must name a declared contract')
        if args.mode == 'contract-key':
            print(contract_evidence_key(ROOT, contract))
        else:
            verify(ROOT)
            run_contract(ROOT, contract)
        return
    if args.mode == 'plan':
        macos = native_test_matrix(composition)
        outputs = {'has_modules': 'true' if composition['modules'] else 'false',
                   'has_prebuilt_print': 'true' if composition['has_prebuilt_print'] else 'false',
                   'key': composition['key'],
                   'has_macos_module_tests': 'true' if macos else 'false',
                   'macos_module_matrix': json.dumps(macos),
                   'has_contract_tests': 'true' if composition['contracts'] else 'false',
                   'contract_matrix': json.dumps([{'id': t['id']} for t in composition['contracts']]),
                   'solution': WORK + '/BookProof.Integrated.slnx' if composition['modules'] else 'BookProof.slnx'}
        print(f"{len(composition['modules'])} registered modules")
        if os.environ.get('GITHUB_OUTPUT'):
            with open(os.environ['GITHUB_OUTPUT'], 'a') as out:
                for name, value in outputs.items():
                    print(f'{name}={value}', file=out)
        return
    if args.mode == 'cache-status':
        complete = len(cached_modules(ROOT, composition)) == len(composition['modules'])
        status = 'true' if complete else 'false'
        print(f'all_verified={status}')
        if os.environ.get('GITHUB_OUTPUT'):
            with open(os.environ['GITHUB_OUTPUT'], 'a') as out:
                print(f'all_verified={status}', file=out)
        return
    if composition['modules']:
        if not args.cache_only and not args.codeql:
            parser.error('A real module build requires the CodeQL executable')
        source_commit = subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=ROOT, text=True).strip()
        materialize(ROOT, composition, args.jb, args.workers, args.codeql, cache_only=args.cache_only, source_commit=source_commit)
        paths = [p for p in files if p.startswith(('src/', 'tests/', 'tools/'))]
        filelist = ROOT / WORK / 'integration-format.txt'
        filelist.write_text('\n'.join(integration_format_paths(paths, composition)), encoding='utf-8')


if __name__ == '__main__':
    main()
