"""Keep the mobile heads' minimum OS versions within what their SDKs build and equal to the shared code's claim."""
from pathlib import Path
import plistlib
import re
import unittest
import xml.etree.ElementTree as ElementTree

ROOT = Path(__file__).resolve().parents[2]
ASSEMBLY_INFO = ROOT / 'src' / 'BookProof.SingleView' / 'AssemblyInfo.cs'

# The iOS SDK for net11.0 (Microsoft.iOS.Sdk 27.x) refuses a SupportedOSPlatformVersion below 15.0.
IOS_SDK_MINIMUM = (15, 0)
IOS_PDFIUM_MINIMUM = (17, 0)

HEADS = {
    'ios': ROOT / 'src' / 'BookProof.iOS' / 'BookProof.iOS.csproj',
    'android': ROOT / 'src' / 'BookProof.Android' / 'BookProof.Android.csproj',
}


def version(text):
    """A version as (major, minor), so 31 and 31.0 compare equal."""
    parts = [int(part) for part in text.split('.')]
    return tuple(parts + [0] * (2 - len(parts)))[:2]


def head_minimum(path):
    values = [element.text.strip() for element in ElementTree.parse(path).getroot().iter('SupportedOSPlatformVersion')]
    if len(values) != 1:
        raise AssertionError(f'{path.name} must state one SupportedOSPlatformVersion, found {values}')
    return version(values[0])


def claimed_minimum(platform):
    claims = re.findall(rf'SupportedOSPlatform\( "{platform}([0-9.]+)" \)', ASSEMBLY_INFO.read_text(encoding='utf-8'))
    if len(claims) != 1:
        raise AssertionError(f'AssemblyInfo.cs must claim {platform} once, found {claims}')
    return version(claims[0])


class MobileTargetTests(unittest.TestCase):
    # Issue #575 requires the Android emulator to open the demo without changing ordinary launcher behavior.
    def test_android_activity_reads_the_demo_request_before_creating_the_view(self):
        source = HEADS['android'].with_name('MainActivity.cs').read_text(encoding='utf-8')
        setup, _, _ = source.partition('base.OnCreate(')
        self.assertIn('base.OnCreate(', source)
        self.assertRegex(setup, r'\bBookProofApp\.StartupArguments\s*=\s*Intent\?\.GetBooleanExtra\(\s*'
                                 r'"org\.bookproof\.app\.demo",\s*false\s*\)\s*==\s*true\s*\?\s*'
                                 r'\[\s*"--demo"\s*\]\s*:\s*\[\s*\]')

    # Issue #575, mobile run 104: Avalonia's AppCompatActivity crashed when the launcher
    # selected a platform Material theme instead of an AppCompat theme.
    def test_android_launcher_uses_an_appcompat_theme_without_an_action_bar(self):
        source = HEADS['android'].with_name('MainActivity.cs').read_text(encoding='utf-8')
        activity = re.search(r'\[\s*Activity\s*\((.*?)\)\s*\]', source, re.DOTALL)
        self.assertIsNotNone(activity, 'MainActivity has no activity declaration')
        self.assertRegex(activity[1], r'Theme\s*=\s*"@style/Theme\.AppCompat\.[^"]*NoActionBar"')

    # Issue #518 (validate the new iOS workload): the owner's mobile run 54 failed the iOS simulator build because the
    # head stated 13.6, below the SDK minimum, and nothing outside a macOS runner caught it.
    def test_the_ios_head_targets_at_least_the_sdk_minimum(self):
        self.assertGreaterEqual(head_minimum(HEADS['ios']), IOS_SDK_MINIMUM)

    # Issues #516 and #518: mobile run 59 linked PDFium 160.0.8193, whose device and simulator binaries require iOS 17.
    def test_the_ios_head_targets_at_least_the_linked_pdfium_minimum(self):
        self.assertGreaterEqual(head_minimum(HEADS['ios']), IOS_PDFIUM_MINIMUM)

    # Issue #518: mobile run 55 reached the iOS 27 SDK's scene lifecycle check and failed with MT7199.
    def test_ios_enables_the_uikit_scene_lifecycle_for_one_workspace(self):
        info = plistlib.loads(HEADS['ios'].with_name('Info.plist').read_bytes())
        scene_manifest = info['UIApplicationSceneManifest']
        self.assertIsInstance(scene_manifest, dict)
        self.assertIs(scene_manifest['UIApplicationSupportsMultipleScenes'], False)

    # Issue #518 (validate the new runtime on every head): the shared code's platform claim follows each head's minimum,
    # so the analyzer checks API use against the version the app actually requires.
    def test_the_shared_code_claims_each_head_minimum(self):
        for platform, path in HEADS.items():
            with self.subTest(platform=platform):
                self.assertEqual(claimed_minimum(platform), head_minimum(path))


if __name__ == '__main__':
    unittest.main()
