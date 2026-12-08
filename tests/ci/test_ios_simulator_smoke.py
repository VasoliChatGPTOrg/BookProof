"""Check the iOS smoke test mechanics without requiring Xcode."""

from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from scripts import smoke_ios


class IosSimulatorSmokeTests(unittest.TestCase):
    # Issue #575 requires coverage of both form factors. Simulator selection uses the installed iOS
    # runtimes, ignores unavailable and non-iOS devices, and can choose a different runtime for each.
    def test_selects_a_simulator_for_each_family(self):
        def device(name, identifier, available=True):
            return {'name': name, 'udid': identifier, 'isAvailable': available, 'state': 'Shutdown'}

        inventory = {'devices': {
            'com.apple.CoreSimulator.SimRuntime.iOS-9-3': [device('iPhone 6', 'old')],
            'com.apple.CoreSimulator.SimRuntime.iOS-27-1': [device('iPad Air', 'tablet')],
            'com.apple.CoreSimulator.SimRuntime.iOS-27-2': [
                device('iPhone 18', 'phone'), device('iPad Air', 'unavailable', available=False),
            ],
            'com.apple.CoreSimulator.SimRuntime.tvOS-27-2': [device('Apple TV', 'tv')],
        }}
        self.assertEqual(smoke_ios.simulator_for(inventory, 'iPhone').identifier, 'phone')
        tablet = smoke_ios.simulator_for(inventory, 'iPad')
        self.assertEqual((tablet.identifier, tablet.runtime), ('tablet', (27, 1)))
        with self.assertRaisesRegex(RuntimeError, 'No available iPad simulator'):
            smoke_ios.simulator_for({'devices': {}}, 'iPad')

    # Issue #575 requires proof that the app started. A running SpringBoard, another process, or a stale
    # service registration must never make a failed launch pass.
    def test_requires_the_launched_pid_and_bundle(self):
        bundle = 'org.bookproof.app'
        self.assertEqual(smoke_ios.launched_pid(f'{bundle}: 42\n', bundle), '42')
        for output in ('other.app: 42', f'{bundle}: 0', f'{bundle}: invalid'):
            with self.subTest(output=output), self.assertRaisesRegex(RuntimeError, 'returned no process ID'):
                smoke_ios.launched_pid(output, bundle)
        service = f'UIKitApplication:{bundle}[ab12]'
        self.assertTrue(smoke_ios.application_is_running(f'42\t0\t{service}', bundle, '42'))
        self.assertFalse(smoke_ios.application_is_running(f'-\t0\t{service}', bundle, '42'))
        self.assertFalse(smoke_ios.application_is_running(f'41\t0\t{service}', bundle, '42'))
        self.assertFalse(smoke_ios.application_is_running('42\t0\tcom.apple.SpringBoard', bundle, '42'))

    # Issue #575 requires a screenshot and logs from the installed build. Use simctl with the actual
    # bundle identity and demo argument, save evidence on success and release simulators we booted.
    def test_installs_launches_and_captures_the_demo(self):
        device = smoke_ios.Simulator('iPhone 18', 'phone', (27, 2), False)
        bundle = 'org.bookproof.app'
        service = f'42\t0\tUIKitApplication:{bundle}[ab12]\n'
        statuses = iter(['', service, service])

        def run(*args, **_):
            if args[0] == 'launch':
                return f'{bundle}: 42\n'
            if args[:4] == ('spawn', 'phone', 'launchctl', 'list'):
                return next(statuses)
            if args[0] == 'io':
                Path(args[-1]).write_bytes(b'screenshot fixture')
            return ''

        with (TemporaryDirectory() as directory, patch.object(smoke_ios, 'simctl', side_effect=run) as simctl,
              patch.object(smoke_ios.time, 'monotonic', side_effect=[0, 0, 1, 1 + smoke_ios.STABILITY_SECONDS]),
              patch.object(smoke_ios.time, 'sleep')):
            output = Path(directory)
            smoke_ios.smoke(Path('BookProof.app'), bundle, 'BookProof', device, output)
            simctl.assert_any_call('install', 'phone', 'BookProof.app')
            simctl.assert_any_call('launch', '--terminate-running-process', 'phone', bundle, '--demo')
            self.assertTrue((output / 'demo.png').is_file())
            self.assertIn('42', (output / 'launch.log').read_text(encoding='utf-8'))
            self.assertTrue((output / 'simulator.log').is_file())
            self.assertEqual(simctl.call_args.args, ('shutdown', 'phone'))

    # Issue #575 requires credible failure evidence. Keep the diagnostic log for an app that exits
    # during startup and preserve any simulator already booted before the check.
    def test_keeps_diagnostics_when_the_process_exits(self):
        device = smoke_ios.Simulator('iPad Air', 'tablet', (27, 2), True)
        bundle = 'org.bookproof.app'
        statuses = iter([f'42\t0\tUIKitApplication:{bundle}[ab12]\n', ''])

        def run(*args, **_):
            if args[:4] == ('spawn', 'tablet', 'launchctl', 'list'):
                return next(statuses)
            return f'{bundle}: 42\n' if args[0] == 'launch' else ''

        with (TemporaryDirectory() as directory, patch.object(smoke_ios, 'simctl', side_effect=run) as simctl,
              patch.object(smoke_ios.time, 'sleep')):
            output = Path(directory)
            with self.assertRaisesRegex(RuntimeError, 'exited during startup'):
                smoke_ios.smoke(Path('BookProof.app'), bundle, 'BookProof', device, output)
            self.assertTrue((output / 'simulator.log').is_file())
            self.assertFalse((output / 'demo.png').exists())
            self.assertNotIn('shutdown', [call.args[0] for call in simctl.call_args_list])


if __name__ == '__main__':
    unittest.main()
