"""Write the licences and notices the heads embed from other projects into a package, as the licence dialog shows them.

Specification: issue #522. src/BookProof.Print/PeachPDF.Notices.props lists the PeachPDF fork's licence and the notices
of its libraries by their place in the external/PeachPDF submodule. A notice bundled in parts, named `NAME#PART`, is
written as one file NAME with its parts in the ordinal order of their names, as BundledAssets.License joins them.
"""
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
PROPS = ROOT / 'src/BookProof.Print/PeachPDF.Notices.props'
PREFIX = 'BookProof.Bundled.'
PART_SEPARATOR = '#'


def sources(props=PROPS):
    """Each bundled name with its source files in the order the notice joins them."""
    project = ET.parse(props).getroot()
    root = project.findtext('.//PeachPdfRoot').replace('$(MSBuildThisFileDirectory)', '')
    parts = {}
    for item in project.iter('EmbeddedResource'):
        logical = item.get('LogicalName').removeprefix(PREFIX)
        name, _, part = logical.partition(PART_SEPARATOR)
        path = (props.parent / item.get('Include').replace('$(PeachPdfRoot)', root)).resolve()
        parts.setdefault(name, []).append((part, path))
    return {name: [path for _, path in sorted(files)] for name, files in parts.items()}


def text(files):
    """A notice from its parts, joined as the licence dialog joins them; a single file stays as it is."""
    if len(files) == 1:
        return files[0].read_text(encoding='utf-8')
    return '\n\n'.join(path.read_text(encoding='utf-8').strip() for path in files) + '\n'


def write(destination):
    """Writes every bundled notice into the destination folder and returns the names written."""
    for name, files in sources().items():
        (destination / name).write_text(text(files), encoding='utf-8', newline='\n')
    return sorted(sources())
