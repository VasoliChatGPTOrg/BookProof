#!/usr/bin/env python3
"""Check agreement between the source projects and the package graph before scheduling jobs (#675)."""
import json
from pathlib import Path
import xml.etree.ElementTree as ET

from module_build import ROOT, REGISTRY


FOUNDATIONS = {'BookProof.Module.Core', 'BookProof.Module.Composition'}
GENERATORS = 'BookProof.Module.Generators'


def check_foundation(owner, source, document):
    """Keep both foundations independent, including their isolated tests and shared fixtures."""
    if owner not in FOUNDATIONS:
        return
    for item in document.iter():
        name = item.get('Include', '')
        if item.tag == 'PackageReference' and name.startswith('BookProof.Module.'):
            raise ValueError(f'{source.name}: direct package reference bypasses the package graph: {name}')
        if item.tag != 'BookProofModuleReference' or name == owner:
            continue
        if name == GENERATORS and item.get('OutputItemType') == 'Analyzer' and item.get('ReferenceOutputAssembly') == 'false':
            continue
        raise ValueError(f'{owner}: {source.name} cannot depend on {name}. Register contributions in the feature module.')


def dependencies(root, projects, owner, files):
    """Include test-only dependencies, shared fixtures and edition imports in the verification graph."""
    inputs = owner.get('inputs', [])
    visited = set()
    required = set()
    while files:
        source = files.pop().resolve()
        if source in visited:
            continue
        visited.add(source)
        document = ET.parse(source)
        check_foundation(owner['id'], source, document)
        for reference in document.iter('BookProofModuleReference'):
            name = reference.get('Include')
            if not name:
                continue
            path = reference.get('ProjectPath', '').replace('$(MSBuildThisFileDirectory)', '')
            if name not in projects or (source.parent / path).resolve() != projects[name]:
                raise ValueError(f'{source.name}: source and package targets differ for {name}')
            required.add(name)
        for item in document.iter('ProjectReference'):
            if not (include := item.get('Include')):
                continue
            target = (source.parent / include).resolve()
            relative = target.relative_to(root)
            if relative.parts[0] == 'external':
                continue
            if target in projects.values() or relative.parts[0] == 'src':
                raise ValueError(f'{source.name}: source reference bypasses the package graph: {relative}')
            if relative.parent.as_posix() not in inputs:
                raise ValueError(f'{source.name}: untracked fixture input {relative.parent}')
            files.append(target)
        for item in document.iter('Import'):
            target = (source.parent / item.get('Project')).resolve()
            if target.is_relative_to(root / 'build/editions'):
                files.append(target)
    return required


def check_boundaries(root, registry):
    projects = {m['id']: (root / m['project']).resolve() for m in registry['modules']}
    for module in registry['modules']:
        sources = [root / module['project'], *(root / test['project'] for test in module['tests'])]
        actual = dependencies(root, projects, module, sources)
        if module['id'] not in actual:
            raise ValueError(f"{module['id']}: tests must reference the package under test")
        actual.remove(module['id'])
        require_exact(module, actual)
    for contract in registry.get('contracts', []):
        actual = dependencies(root, projects, contract, [root / contract['project']])
        require_exact(contract, actual)


def require_exact(owner, actual):
    declared = set(owner.get('dependencies', []))
    if actual != declared:
        raise ValueError(f"{owner['id']}: missing dependencies {sorted(actual - declared)}, "
                         f"unused dependencies {sorted(declared - actual)}")


if __name__ == '__main__':
    check_boundaries(ROOT, json.loads((ROOT / REGISTRY).read_text()))
