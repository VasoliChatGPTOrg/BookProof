#!/usr/bin/env python3
"""Measure a single module matrix from GitHub jobs and optional per-job logs (#670)."""
import argparse
from collections import Counter, defaultdict
from datetime import datetime, timedelta
import json
from pathlib import Path
import re
import subprocess

from module_build import REGISTRY, ROOT, SOURCE_COMMIT, SOURCE_REPOSITORY

JOB_TIME_RESOLUTION = timedelta(seconds=1)
JOB = re.compile(r'(BookProof\.Module\.[A-Za-z0-9_.-]+) / Cleanup, quality, tests and package')
# Keep only module_stage leaf timers from module_build.py and scoped_quality.py.
QUALITY = ('Cleanup and Debug build', 'InspectCode', 'Qodana', 'CodeQL traced build', 'CodeQL analysis')
PHASES = (*QUALITY, 'Release build', 'Pack and verify', 'Run tests')
PHASE = re.compile(
    r'(?P<end>\S+Z) (?P<owner>BookProof\.Module\.[A-Za-z0-9_.-]+): (?P<result>finished|failed) '
    r'(?P<scope>source|tests|test project \d+) (?P<phase>' + '|'.join(map(re.escape, PHASES)) + r') '
    r'(?:in|after) (?P<seconds>\d+\.\d+)s')


def timestamp(value):
    return datetime.fromisoformat(value.replace('Z', '+00:00'))


def measured_time(intervals):
    """Count parallel intervals once for elapsed activity and once per runner for work."""
    elapsed = work = 0.0
    latest = None
    for start, end in sorted(intervals):
        if end < start:
            raise ValueError('Negative job duration')
        work += (end - start).total_seconds()
        if latest is None or end > latest:
            elapsed += (end - max(start, latest or start)).total_seconds()
            latest = end
    return elapsed, work / 60


def origin(job):
    if job['conclusion'] != 'success':
        return job['conclusion'] or 'unfinished'
    steps = {step['name']: step['conclusion'] for step in job['steps']}
    check = steps.get('Clean, inspect, build and test the module')
    if check == 'success':
        return 'built'
    if (check == 'skipped' and steps.get('Verify cached package and its tested dependencies') == 'success'
            and steps.get('Publish verified package for dependent modules') == 'success'):
        return 'reused'
    return 'unknown'


def phases(folder, job_id, owner):
    if folder is None:
        return
    path = folder / f'{job_id}.log'
    if not path.is_file():
        return
    with path.open(encoding='utf-8-sig') as stream:
        for line in stream:
            match = PHASE.fullmatch(line.rstrip())
            if not match or match['owner'] != owner:
                continue
            end = timestamp(match['end'])
            start = end - timedelta(seconds=float(match['seconds']))
            yield match['scope'], match['phase'], (start, end), match['result']


def complete_phases(events):
    """A source timer cannot stand in for a missing test inspection or test build."""
    observed = Counter((scope, phase) for scope, phase, _, result in events if result == 'finished')
    expected = Counter((scope, phase) for scope in ('source', 'tests') for phase in QUALITY)
    expected.update([('source', 'Release build'), ('source', 'Pack and verify')])
    projects = {scope for scope, _ in observed if scope.startswith('test project ')}
    for number in range(1, len(projects) + 1):
        expected.update((f'test project {number}', phase) for phase in ('Release build', 'Run tests'))
    return bool(projects) and observed == expected


def matrix_jobs(pages):
    jobs = [job for page in pages for job in page['jobs']]
    if len({job['id'] for job in jobs}) != len(jobs) or any(page['total_count'] != len(jobs) for page in pages):
        raise ValueError('Provide each jobs page exactly once')
    matrix = [(match[1], job) for job in jobs if (match := JOB.fullmatch(job['name']))]
    if not matrix:
        raise ValueError('No module verification jobs')
    identity = {(job['run_id'], job['run_attempt'], job['head_sha']) for _, job in matrix}
    if len(identity) != 1 or len({owner for owner, _ in matrix}) != len(matrix):
        raise ValueError('Expected one matrix from a single run attempt')
    return matrix


def longest_phase(events):
    """Attribute a measured interval to its scope, without treating missing logs as zero work."""
    if not events:
        return '—', '—'
    intervals = ((end - start, scope, phase, result) for scope, phase, (start, end), result in events)
    duration, scope, phase, result = max(intervals, key=lambda interval: interval[0])
    suffix = ' (failed)' if result == 'failed' else ''
    return f'{scope} {phase}{suffix}', f'{duration.total_seconds():.2f}'


def module_table(rows):
    yield ''
    yield '| Module | Outcome | Job seconds | Longest recorded phase | Phase seconds |'
    yield '| --- | --- | ---: | --- | ---: |'
    for duration, owner, url, outcome, phase, seconds in sorted(rows, key=lambda row: (-row[0], row[1])):
        yield f'| [{owner}]({url}) | {outcome} | {duration:.1f} | {phase} | {seconds} |'


def owner_summary(matrix):
    """Match verification jobs to the tested revision, even while newer changes are on main."""
    commit = matrix[0][1]['head_sha']
    if not SOURCE_COMMIT.fullmatch(commit):
        raise ValueError('Expected a full commit ID for the module registry')
    source = subprocess.run(['git', 'show', f'{commit}:{REGISTRY}'], cwd=ROOT, capture_output=True)
    if source.returncode:
        raise ValueError(f'Cannot read {REGISTRY} at {commit}. Fetch the tested revision first.')
    registry = json.loads(source.stdout)
    packages = {item['id'] for item in registry['modules']}
    owners = registry['functional_owners']
    outcomes = {package: origin(job) for package, job in matrix}
    unexpected = outcomes.keys() - packages
    if unexpected:
        raise ValueError(f'Unregistered module jobs at {commit}: {sorted(unexpected)}')
    verified = {name for name, outcome in outcomes.items() if outcome in ('built', 'reused')}
    covered = [owner for owner, required in owners.items() if required and set(required) <= verified]
    yield ''
    yield f'**{len(verified)}/{len(packages)}** packages verified. ' \
          f'**{len(covered)}/{len(owners)}** functional areas have all listed packages verified.'
    yield 'This measures package checks only. Feature scope and integration require separate evidence.'
    if covered:
        yield 'All listed packages passed for ' + ', '.join(covered) + '.'
    missing = packages - outcomes.keys()
    if missing:
        yield 'No verification job reported for ' + ', '.join(sorted(missing)) + '.'


def report(pages, folder=None, *, split_scopes=False, owners=False):
    matrix = matrix_jobs(pages)
    first = matrix[0][1]
    counts = Counter()
    durations = []
    modules = []
    activity = defaultdict(list)
    failures = Counter()
    unmeasured = []
    missing_times = []
    problems = []
    for owner, job in matrix:
        outcome = origin(job)
        counts[outcome] += 1
        url = f"{SOURCE_REPOSITORY}/actions/runs/{job['run_id']}/job/{job['id']}"
        if outcome not in ('built', 'reused', 'unfinished'):
            problems.append(f'- [{owner}]({url}) ({outcome})')
        if outcome in ('skipped', 'unfinished'):
            continue
        if not job.get('started_at') or not job.get('completed_at'):
            missing_times.append(owner)
            continue
        started, completed = timestamp(job['started_at']), timestamp(job['completed_at'])
        durations.append((started, completed))
        events = [] if outcome == 'reused' else list(phases(folder, job['id'], owner))
        modules.append(((completed - started).total_seconds(), owner, url, outcome, *longest_phase(events)))
        if outcome == 'reused':
            continue
        if any(start < started - JOB_TIME_RESOLUTION or end > completed + JOB_TIME_RESOLUTION
               for _, _, (start, end), _ in events):
            raise ValueError(f'Phase outside the job interval for {owner}')
        if not events or (outcome == 'built' and not complete_phases(events)):
            unmeasured.append(owner)
        for scope, phase, interval, result in events:
            name = f'{scope} {phase}' if split_scopes else phase
            activity[name].append(interval)
            failures[name] += result == 'failed'

    lines = [f"### Module matrix for run {first['run_id']} attempt {first['run_attempt']} at {first['head_sha'][:8]}",
             '', ', '.join(f'{count} {key}' for key, count in sorted(counts.items())) + '.']
    if durations:
        span = (max(end for _, end in durations) - min(start for start, _ in durations)).total_seconds()
        _, work = measured_time(durations)
        lines.append(f'Completed jobs spanned {span:.1f} seconds and used {work:.2f} runner minutes.')
    if owners:
        lines.extend(owner_summary(matrix))
    if missing_times:
        lines.append('No job duration for ' + ', '.join(sorted(missing_times)) + '.')
    if problems:
        lines.extend(['', *problems])
    if unmeasured:
        lines.extend(['', 'Missing or partial phase data for ' + ', '.join(sorted(unmeasured)) + '.'])
    if activity:
        lines.extend(phase_table(activity, failures))
    if modules:
        lines.extend(module_table(modules))
    return '\n'.join(lines)


def phase_table(activity, failures):
    yield ''
    yield 'Only recorded phases are included. Parallel activity counts once within each row.'
    yield ''
    yield '| Phase | Active seconds | Runner minutes | Failed phases |'
    yield '| --- | ---: | ---: | ---: |'
    for name, intervals in sorted(activity.items()):
        elapsed, work = measured_time(intervals)
        yield f'| {name} | {elapsed:.2f} | {work:.3f} | {failures[name]} |'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('pages', type=Path, nargs='+', help='JSON pages from the GitHub Actions jobs endpoint')
    parser.add_argument('--logs', type=Path, help='Directory of raw GitHub logs named <job ID>.log')
    parser.add_argument('--owners', action='store_true',
                        help='Compare package jobs with the functional inventory at the tested Git commit')
    parser.add_argument('--split-scopes', action='store_true',
                        help='Separate source analysis, test analysis and each test project in the phase table')
    args = parser.parse_args()
    try:
        pages = [json.loads(path.read_text(encoding='utf-8-sig')) for path in args.pages]
        print(report(pages, args.logs, split_scopes=args.split_scopes, owners=args.owners))
    except (OSError, KeyError, ValueError) as error:
        parser.error(str(error))


if __name__ == '__main__':
    main()
