"""Launch the BookProof demo on an iPhone and an iPad simulator and keep the evidence."""

import argparse
from dataclasses import asdict, dataclass
import json
from pathlib import Path
import plistlib
import re
import subprocess
import time


IOS_RUNTIME = re.compile(r'com\.apple\.CoreSimulator\.SimRuntime\.iOS-(\d+(?:-\d+)*)')
COMMAND_TIMEOUT_SECONDS = 45
BOOT_TIMEOUT_SECONDS = 300
INSTALL_TIMEOUT_SECONDS = 120
MAX_SETUP_ATTEMPTS = 2
START_TIMEOUT_SECONDS = 15
STABILITY_SECONDS = 10
POLL_SECONDS = 1
DEVICE_FAMILIES = ('iPhone', 'iPad')
PNG_SIGNATURE = b'\x89PNG\r\n\x1a\n'


@dataclass(frozen=True)
class Simulator:
    name: str
    identifier: str
    runtime: tuple[int, ...]
    booted: bool


class SimulatorSetupTimeout(RuntimeError):
    """CoreSimulator timed out before the application could start."""


def simulators_for(inventory, family):
    """Choose one device per available iOS runtime, newest first."""
    candidates = []
    for runtime, devices in inventory['devices'].items():
        match = IOS_RUNTIME.fullmatch(runtime)
        if match is None:
            continue
        version = tuple(int(part) for part in match[1].split('-'))
        for device in devices:
            if device['isAvailable'] and device['name'].startswith(family):
                candidates.append(Simulator(device['name'], device['udid'], version, device['state'] == 'Booted'))

    if not candidates:
        raise RuntimeError(f'No available {family} simulator in an installed iOS runtime.')
    by_runtime = {}
    for device in sorted(candidates, key=lambda item: (item.runtime, item.booted, item.name, item.identifier), reverse=True):
        by_runtime.setdefault(device.runtime, device)
    return list(by_runtime.values())


def simctl(*args, timeout=COMMAND_TIMEOUT_SECONDS):
    result = subprocess.run(['xcrun', 'simctl', *args], capture_output=True, text=True, timeout=timeout)
    if result.returncode:
        raise RuntimeError(f'simctl {args[0]} exited {result.returncode}: {result.stderr.strip()} {result.stdout.strip()}')
    return result.stdout


def launched_pid(output, bundle):
    match = re.search(rf'^{re.escape(bundle)}:\s+([1-9]\d*)$', output, re.MULTILINE)
    if match is None:
        raise RuntimeError(f'simctl returned no process ID for {bundle}: {output.strip()}')
    return match[1]


def application_is_running(services, bundle, pid):
    expected_label = f'UIKitApplication:{bundle}['
    for line in services.splitlines():
        fields = line.split(maxsplit=2)
        if len(fields) == 3 and fields[0] == pid and fields[2].startswith(expected_label):
            return True
    return False


def wait_for_application(identifier, bundle, pid, device_name):
    registered_by = time.monotonic() + START_TIMEOUT_SECONDS
    running_since = None
    while True:
        services = simctl('spawn', identifier, 'launchctl', 'list')
        now = time.monotonic()
        if application_is_running(services, bundle, pid):
            if running_since is None:
                running_since = now
            if now - running_since >= STABILITY_SECONDS:
                return
        elif running_since is not None:
            raise RuntimeError(f'{bundle} (PID {pid}) exited during startup on {device_name}.')
        elif now >= registered_by:
            raise RuntimeError(f'{bundle} (PID {pid}) did not register on {device_name}.')
        time.sleep(POLL_SECONDS)


def smoke(app, bundle, executable, device, output):
    output.mkdir(parents=True, exist_ok=True)
    identifier = device.identifier
    screenshot = output / 'demo.png'
    candidate = output / 'demo-partial.png'
    screenshot.unlink(missing_ok=True)
    candidate.unlink(missing_ok=True)
    (output / 'device.json').write_text(json.dumps(asdict(device), indent=2) + '\n', encoding='utf-8')
    try:
        try:
            simctl('bootstatus', identifier, '-b', timeout=BOOT_TIMEOUT_SECONDS)
            simctl('install', identifier, str(app), timeout=INSTALL_TIMEOUT_SECONDS)
        except subprocess.TimeoutExpired as error:
            raise SimulatorSetupTimeout(str(error)) from error
        launch = simctl('launch', '--terminate-running-process', identifier, bundle, '--demo')
        (output / 'launch.log').write_text(launch, encoding='utf-8')
        wait_for_application(identifier, bundle, launched_pid(launch, bundle), device.name)
        simctl('io', identifier, 'screenshot', str(candidate))
        if not candidate.is_file():
            raise RuntimeError(f'{device.name} did not produce a screenshot.')
        with candidate.open('rb') as capture:
            if capture.read(len(PNG_SIGNATURE)) != PNG_SIGNATURE:
                raise RuntimeError(f'{device.name} did not produce a PNG screenshot. See {candidate.name}.')
        candidate.replace(screenshot)
    finally:
        try:
            logs = simctl('spawn', identifier, 'log', 'show', '--last', '5m', '--style', 'compact',
                          '--predicate', f'process == {json.dumps(executable)}')
            (output / 'simulator.log').write_text(logs, encoding='utf-8')
        except (RuntimeError, subprocess.TimeoutExpired) as error:
            (output / 'log-error.txt').write_text(str(error) + '\n', encoding='utf-8')
        if not device.booted:
            try:
                simctl('shutdown', identifier)
            except (RuntimeError, subprocess.TimeoutExpired) as error:
                (output / 'shutdown-error.txt').write_text(str(error) + '\n', encoding='utf-8')


def smoke_family(app, bundle, executable, inventory, family, output):
    devices = simulators_for(inventory, family)[:MAX_SETUP_ATTEMPTS]
    for index, device in enumerate(devices, start=1):
        attempt = output / f'attempt-{index}'
        try:
            smoke(app, bundle, executable, device, attempt)
            return device
        except SimulatorSetupTimeout as error:
            (attempt / 'failure.txt').write_text(str(error) + '\n', encoding='utf-8')
            if index == len(devices):
                raise


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('app', type=Path)
    parser.add_argument('--output', type=Path, required=True)
    arguments = parser.parse_args()
    with (arguments.app / 'Info.plist').open('rb') as info:
        bundle = plistlib.load(info)
    arguments.output.mkdir(parents=True, exist_ok=True)
    devices = simctl('list', 'devices', 'available', '-j')
    (arguments.output / 'devices.json').write_text(devices, encoding='utf-8')
    inventory = json.loads(devices)
    failures = []
    for family in DEVICE_FAMILIES:
        output = arguments.output / family.lower()
        try:
            device = smoke_family(arguments.app, bundle['CFBundleIdentifier'], bundle['CFBundleExecutable'], inventory, family, output)
            print(f'PASS {device.name} on iOS {".".join(str(part) for part in device.runtime)}')
        except (RuntimeError, subprocess.TimeoutExpired) as error:
            output.mkdir(parents=True, exist_ok=True)
            (output / 'failure.txt').write_text(str(error) + '\n', encoding='utf-8')
            failures.append(f'{family}: {error}')

    for failure in failures:
        print(f'FAIL {failure}')
    return int(bool(failures))


if __name__ == '__main__':
    raise SystemExit(main())
