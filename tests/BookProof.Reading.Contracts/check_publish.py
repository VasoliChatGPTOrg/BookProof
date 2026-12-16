"""#672. Validate the trimmed Reading contract executable independently of the full desktop host."""
import os
from pathlib import Path
import subprocess
import sys
import time


def check_publish(directory):
    for name in ('LICENSE', 'THIRD-PARTY-NOTICES.md', 'FONT-LICENSE.txt'):
        if (directory / name).stat().st_size == 0:
            raise ValueError(f'Empty notice: {name}')
    files = [path for path in directory.rglob('*') if path.is_file()]
    size = sum(path.stat().st_size for path in files)
    native = sorted(p.name for p in files if '.so' in p.suffixes or p.suffix == '.dylib')
    started = time.perf_counter()
    subprocess.run([directory / 'BookProof.Reading.Contracts'], check=True, timeout=120)
    elapsed = time.perf_counter() - started
    summary = [
        '### Trimmed Reading contract (Linux x64)',
        '',
        f'- Self-contained output including runtime and test fixtures — {size:,} bytes',
        f'- Process launch through the last assertion — {elapsed:.3f} s',
        '- Native libraries — ' + ', '.join(native),
    ]
    with Path(os.environ['GITHUB_STEP_SUMMARY']).open('a', encoding='utf-8') as stream:
        print('\n'.join(summary), file=stream)


if __name__ == '__main__':
    check_publish(Path(sys.argv[1]).resolve())
