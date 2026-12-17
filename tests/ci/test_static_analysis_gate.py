"""Owner request of 2026-12-06 and #543: all analyzers gate the build; InspectCode permits no warning.

A later owner request of the same day (#543) moves InspectCode to the hint level: a warning stays forbidden, and suggestions
and hints are permitted up to one committed number, starting at 10,000, that may only shrink.
Owner decision of 2026-12-07 (#543): once the count reaches zero, zero is hardcoded. The full inspection of main
reached zero suggestions and hints on 2026-12-07, so the workflow now runs the gate without a baseline and any
InspectCode finding fails the build; the committed baseline file is gone.
"""
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
from check_sarif import annotations, findings, ratchet


def sarif(results):
    return {'version': '2.1.0', 'runs': [{'tool': {'driver': {'name': 'test'}}, 'results': results}]}


class SarifGateTests(unittest.TestCase):
    def test_zero_findings_pass(self):
        self.assertEqual(0, findings(sarif([])))

    def test_warnings_errors_and_findings_count_across_runs(self):
        report = sarif([{'level': 'warning'}, {'level': 'error'}])
        report['runs'].extend(sarif([{'ruleId': 'security'}])['runs'])
        self.assertEqual(3, findings(report))

    # #543: run 807's InspectCode gate printed only "12 findings" and the SARIF artifact could not be read, so a
    # failed gate names every finding (bounded) as an annotation with its rule, file and line.
    def test_each_finding_is_annotated_with_its_location(self):
        report = sarif([{'ruleId': 'UnusedMember.Local', 'message': {'text': 'Unused\n  method'},
                         'locations': [{'physicalLocation': {'artifactLocation': {'uri': 'src/A.cs'}, 'region': {'startLine': 4}}}]},
                        {'ruleId': 'Other'}])
        self.assertEqual(['::error file=src/A.cs,line=4::src/A.cs:4: UnusedMember.Local: Unused method', '::error::Other:'], annotations(report))
        self.assertEqual(1, len(annotations(report, limit=1)))

    def test_missing_or_failed_analysis_is_not_clean(self):
        for report in ({}, {'version': '2.1.0', 'runs': []}, {'version': '2.1.0', 'runs': [{}]}):
            with self.subTest(report=report), self.assertRaises(ValueError):
                findings(report)
        report = sarif([])
        report['runs'][0]['invocations'] = [{'executionSuccessful': False}]
        with self.assertRaises(ValueError):
            findings(report)


class ModularInspectionTests(unittest.TestCase):
    # #670, build 1161: Rider reads namespace settings beside the project. The SDK
    # also included them as project files, so Qodana treated its own settings as application XML.
    @unittest.skipUnless(shutil.which('dotnet'), 'MSBuild requires the repository SDK')
    def test_rider_settings_stay_outside_the_evaluated_project_items(self):
        for settings in sorted((ROOT / 'src').glob('*/*.csproj.DotSettings')):
            project = settings.with_suffix('')
            with self.subTest(project=project.name):
                result = subprocess.check_output(
                    ['dotnet', 'msbuild', str(project), '-nologo', '-getItem:None,Compile,Content,EmbeddedResource'],
                    cwd=ROOT, text=True)
                items = json.loads(result)['Items']
                self.assertTrue(items['Compile'])
                paths = {Path(item['FullPath']) for group in items.values() for item in group}
                self.assertNotIn(settings, paths)

    # #670, build 938: a package's source-only solution cannot see downstream
    # callers. Keep local hints strict and check global usage on the whole graph.
    def test_solution_wide_usage_analysis_has_a_full_source_job(self):
        builder = (ROOT / 'scripts/module_build.py').read_text()
        review = (ROOT / '.github/workflows/code-quality-review.yml').read_text()
        self.assertIn("'--no-build', '--no-swea',\n           '--severity=HINT'", builder)
        self.assertIn('scripts/check_sarif.py', builder)
        self.assertIn('inspectcode BookProof.slnx --no-build --swea --severity=HINT', review)
        self.assertIn('scripts/check_sarif.py artifacts/inspectcode-global/inspectcode.sarif', review)


class InspectionRatchetTests(unittest.TestCase):
    """#543, owner request of 2026-12-06: suggestions and hints are counted against a number that cannot grow."""

    def test_a_count_within_the_baseline_passes(self):
        problems, hints = ratchet([{'ruleId': 'A', 'level': 'note'}], 2)
        self.assertEqual(([], 1), (problems, hints))

    def test_a_larger_count_fails(self):
        problems, _ = ratchet([{'ruleId': 'A', 'level': 'note'}, {'ruleId': 'C', 'level': 'note'}], 1)
        self.assertEqual(1, len(problems))

    def test_a_warning_fails_whatever_the_baseline_permits(self):
        problems, _ = ratchet([{'ruleId': 'A', 'level': 'warning'}], 5)
        self.assertEqual(1, len(problems))

    # Superseded 2026-12-07 (#543): the shrinking baseline reached zero and zero is hardcoded, so no baseline file
    # may bring a tolerance back.
    def test_no_baseline_file_permits_any_hint(self):
        self.assertFalse((ROOT / 'scripts/inspectcode-baseline.json').exists())


class WorkflowGateTests(unittest.TestCase):
    # #543, owner request of 2026-12-08 ("inspekt traje predugo"): run 808 hit the 90 minute job limit while still in
    # solution-wide analysis, which cannot be split by project. The inspection keeps solution-wide analysis, reuses
    # ReSharper's caches from the previous run, saves them even after a failure, and has well over the longest
    # completed run (75 minutes) instead of a limit at the threshold.
    def test_inspection_keeps_solution_wide_analysis_with_caches_and_room_to_finish(self):
        workflow = (ROOT / '.github/workflows/build.yml').read_text(encoding='utf-8')
        job = workflow[workflow.index('  inspectcode:'):workflow.index('  codeql:')]
        self.assertIn('--swea', job)
        # Run 809: the parallel Debug solution build raced on BookProof.Generators.deps.json, as the tool's own build
        # did in runs 791 and 792; every build job builds one project at a time.
        self.assertIn('dotnet build BookProof.slnx -c Debug -m:1', job)
        self.assertIn('--caches-home="$RUNNER_TEMP/inspectcode-caches"', job)
        self.assertIn('uses: actions/cache/restore@', job)
        self.assertIn("if: ${{ always() && steps.inspect.outcome != 'skipped' }}", job)
        self.assertIn('timeout-minutes: 150', job)
        self.assertIn('timeout-minutes: 180', job)

    # #543, run 819: a successful build was followed by hundreds of unresolved StudioClasses references.
    # Project and shared symbol changes must invalidate the cache without disabling the zero-finding gate.
    def test_inspection_cache_follows_shared_symbols_and_project_inputs(self):
        workflow = (ROOT / '.github/workflows/build.yml').read_text(encoding='utf-8')
        job = workflow[workflow.index('  inspectcode:'):workflow.index('  codeql:')]
        inputs = next(line for line in job.splitlines() if 'INPUT_HASH: ' in line)
        for path in ('BookProof.slnx', 'Directory.Build.props', 'src/**/*.csproj', 'src/**/*.csproj.DotSettings', 'src/**/GlobalUsings.cs',
                     'src/BookProof.UI/Themes/StudioClasses.cs'):
            self.assertIn(f"'{path}'", inputs)
        self.assertIn('restore-keys: ${{ steps.inspect-cache.outputs.prefix }}', job)

    # #682, build 1588. A move out of Core left the reviewed XPath and CSL paths pointing at deleted files.
    def test_qodana_policy_follows_moved_source_and_test_files(self):
        policy = (ROOT / 'qodana.yaml').read_text(encoding='utf-8')
        paths = re.findall(r'^      - ((?:src|tests)/\S+)$', policy, re.MULTILINE)
        self.assertTrue(paths)
        self.assertEqual([], [path for path in paths if not (ROOT / path).exists()])

    # #543, run 819: the Qodana bootstrap must build the external PeachPDF references in the configuration
    # the linter reads, including their base types used by BookProof.Print overrides.
    def test_qodana_builds_external_references_in_its_release_configuration(self):
        qodana = (ROOT / 'qodana.yaml').read_text(encoding='utf-8')
        self.assertIn('configuration: Release', qodana)
        self.assertIn('build /data/project/BookProof.slnx -c Release -m:1 -p:ShouldUnsetParentConfigurationAndPlatform=false', qodana)

    def test_platform_builds_wait_for_prebuild_quality(self):
        workflow = (ROOT / '.github/workflows/build.yml').read_text(encoding='utf-8')
        self.assertIn('needs: [prepare, module-builds, module-macos, intermodule-tests, autofix, qodana, inspectcode, codeql]', workflow)
        # #667: Core keeps its native test coverage against the locked package.
        self.assertIn('dotnet run --project "$TEST_PROJECT" -c Release', workflow)
        self.assertIn('test "$NATIVE_RESULT" = success', workflow)
        self.assertEqual(4, workflow.count('needs: [prepare, prebuild-quality]'))
        self.assertEqual(3, workflow.count('needs: [prepare, prebuild-quality, integration-tests]'))
        self.assertIn("needs.prebuild-quality.result == 'success'", workflow)
        self.assertIn('test "$MODULE_RESULT" = skipped', workflow)
        self.assertIn('test "$MODULE_RESULT" = success', workflow)

    def test_required_checks_and_publication_dependencies(self):
        workflow = (ROOT / '.github/workflows/build.yml').read_text(encoding='utf-8')
        self.assertIn('needs: [prepare, prebuild-quality, test, test-macos, browser, qodana, inspectcode, codeql]', workflow)
        self.assertIn('needs: [checks, desktop, prepare-release, android, ios]', workflow)
        self.assertIn('needs: [prepare, prepare-release, desktop, quality-gate]', workflow)
        self.assertIn('needs: [prepare, quality-gate]', workflow)
        self.assertIn('PACKAGES_RESULT: ${{ needs.quality-gate.result }}', workflow)
        # The owner raised the inspection from WARNING to HINT with a shrinking baseline on 2026-12-06 (#543).
        self.assertIn('--severity=HINT', workflow)
        # Zero is hardcoded since 2026-12-07 (#543): the inspection report is checked without a baseline.
        self.assertIn('scripts/check_sarif.py artifacts/inspectcode/inspectcode.sarif', workflow)
        self.assertNotIn('check_sarif.py --baseline', workflow)
        self.assertIn('scripts/check_sarif.py artifacts/codeql/*.sarif', workflow)
        self.assertIn('uses: ./.github/workflows/qodana.yml', workflow)
        qodana = (ROOT / '.github/workflows/qodana.yml').read_text(encoding='utf-8')
        self.assertIn('  workflow_call:', qodana)
        self.assertNotIn('  workflow_dispatch:', qodana)


class AnalyzerPolicyTests(unittest.TestCase):
    # #542 (TD-42), closing verification "CA1849 enabled for BookProof.Core and clean": an async archive, dictionary
    # or provider path must await its ZIP and stream calls, because on the single-threaded browser head a blocking
    # call holds the thread that paints. The build treats warnings as errors, so the entry keeps Core clean.
    # #539 (TD-39): Directory.Build.props owns the analyzer policy like the language and nullable policy. The SDK's
    # Recommended set runs in every first-party project with warnings as errors; tests turn off only the Performance
    # category (TD-47); the trim and AOT analyzers wait for TD-75 (#620), named beside the setting.
    def test_shared_build_properties_own_the_recommended_analyzer_policy(self):
        props = (ROOT / 'Directory.Build.props').read_text(encoding='utf-8')
        self.assertIn('<AnalysisMode>Recommended</AnalysisMode>', props)
        self.assertIn('<TreatWarningsAsErrors>true</TreatWarningsAsErrors>', props)
        # #543: put the test-only condition on the MSBuild property group.
        self.assertRegex(props, r'<PropertyGroup Condition="[^"]*/tests/[^"]*">\s*'
                                r'<AnalysisModePerformance>None</AnalysisModePerformance>\s*</PropertyGroup>')
        self.assertIn('#620', props)

    # TD-75 (#621), acceptance "enable trim, single-file and AOT analyzers ... with narrowly justified exceptions only;
    # no blanket suppressions": every first-party net11.0 project under src/ and tools/ runs the three analyzers, so a
    # reflection-based JSON call or lookup fails the build. Directory.Build.targets owns the switch because the target
    # framework is not yet known in Directory.Build.props; no IL rule is lowered in .editorconfig.
    def test_first_party_net11_projects_run_the_trim_single_file_and_aot_analyzers(self):
        targets = (ROOT / 'Directory.Build.targets').read_text(encoding='utf-8')
        for name in ('EnableTrimAnalyzer', 'EnableSingleFileAnalyzer', 'EnableAotAnalyzer'):
            self.assertIn(f'<{name}>true</{name}>', targets)
        self.assertIn("'$(TargetFramework)' == 'net11.0'", targets)
        self.assertIn("StartsWith('src/')", targets)
        self.assertIn("StartsWith('tools/')", targets)
        self.assertIn('#621', targets)
        self.assertNotIn('NoWarn', targets)
        editorconfig = (ROOT / '.editorconfig').read_text(encoding='utf-8')
        self.assertNotRegex(editorconfig, r'dotnet_diagnostic\.IL\d+\.severity')

    # TD-75 (#621), same acceptance; the remaining measured sites were in the test projects (Core 68, GUI 8, SingleView 4
    # diagnostics on 8 December 2026). The test projects run the analyzers too, and a check that uses reflection on purpose
    # suppresses an IL warning only on a named helper with a written justification, never in a whole file or project.
    def test_test_projects_run_the_analyzers_and_suppress_only_on_justified_helpers(self):
        targets = (ROOT / 'Directory.Build.targets').read_text(encoding='utf-8')
        self.assertIn("StartsWith('tests/')", targets)
        suppression = re.compile(r'UnconditionalSuppressMessage\(\s*"[^"]+",\s*"IL\d+:[A-Za-z]+",\s*Justification\s*=')
        for path in sorted((ROOT / 'tests').rglob('*.cs')):
            if 'bin' in path.parts or 'obj' in path.parts:
                continue
            text = path.read_text(encoding='utf-8')
            with self.subTest(path=str(path.relative_to(ROOT))):
                self.assertNotRegex(text, r'#pragma warning disable\s+IL\d+')
                self.assertNotIn('assembly: UnconditionalSuppressMessage', text)
                self.assertNotIn('assembly: System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage', text)
                self.assertEqual(text.count('UnconditionalSuppressMessage('), len(suppression.findall(text)))
        for name in ('BookProof.Tests', 'BookProof.App.Tests', 'BookProof.SingleView.Tests'):
            project = (ROOT / 'tests' / name / f'{name}.csproj').read_text(encoding='utf-8')
            with self.subTest(project=name):
                self.assertNotIn('NoWarn', project)
                self.assertNotIn('EnableTrimAnalyzer', project)
                self.assertNotIn('EnableAotAnalyzer', project)

    # TD-75 (#621), same acceptance ("no blanket suppressions"): the modular split (#644) turned a handful of projects into
    # more than a hundred, and the check above names only three of them. A project file or shared MSBuild file that turned
    # an analyzer off, marked a library untrimmable or lowered an IL diagnostic would silence every site in that package,
    # and a source file outside tests is held to the same named, justified suppression as the test helpers.
    def test_no_first_party_project_or_source_turns_the_trim_single_file_or_aot_analysis_off(self):
        switch_off = re.compile(r'<(EnableTrimAnalyzer|EnableSingleFileAnalyzer|EnableAotAnalyzer|IsTrimmable|IsAotCompatible)'
                                r'(?:\s[^>]*)?>\s*false\s*</\1>', re.IGNORECASE)
        lowered = re.compile(r'<(NoWarn|WarningsNotAsErrors|WarningsAsMessages)(?:\s[^>]*)?>[^<]*\bIL\d{4}', re.IGNORECASE)
        projects = [ROOT / 'Directory.Build.props', ROOT / 'Directory.Build.targets',
                    *(path for root in ('src', 'tools', 'tests') for pattern in ('*.csproj', '*.props', '*.targets')
                      for path in (ROOT / root).rglob(pattern) if not {'bin', 'obj'} & set(path.parts))]
        self.assertGreater(len(projects), 100)
        for path in projects:
            text = path.read_text(encoding='utf-8')
            with self.subTest(project=str(path.relative_to(ROOT))):
                self.assertIsNone(switch_off.search(text))
                self.assertIsNone(lowered.search(text))
                self.assertNotIn('SuppressTrimAnalysisWarnings', text)
        suppression = re.compile(r'UnconditionalSuppressMessage\(\s*"[^"]+",\s*"IL\d+:[A-Za-z]+",\s*Justification\s*=')
        for root in ('src', 'tools'):
            for path in sorted((ROOT / root).rglob('*.cs')):
                if {'bin', 'obj'} & set(path.parts):
                    continue
                text = path.read_text(encoding='utf-8')
                with self.subTest(path=str(path.relative_to(ROOT))):
                    self.assertNotRegex(text, r'#pragma warning disable\s+IL\d+')
                    self.assertNotRegex(text, r'assembly:\s*(?:System\.Diagnostics\.CodeAnalysis\.)?UnconditionalSuppressMessage')
                    self.assertEqual(text.count('UnconditionalSuppressMessage('), len(suppression.findall(text)))

    # Issue #576 (restored #406), acceptance "the browser build publishes with full trimming and zero trim warnings":
    # the browser head trims every assembly, the application's own included, and roots none of them by hand. With
    # warnings as errors a single trim warning fails the publish, and the browser build of the shared sources runs the
    # same analyzers at compile time, although the solution does not build it, so reflection cannot return unnoticed.
    def test_the_browser_head_publishes_fully_trimmed_without_hand_rooted_assemblies(self):
        project = (ROOT / 'src/BookProof.Browser/BookProof.Browser.csproj').read_text(encoding='utf-8')
        self.assertIn('<PublishTrimmed>true</PublishTrimmed>', project)
        self.assertIn('<TrimMode>full</TrimMode>', project)
        self.assertNotIn('TrimmerRootAssembly', project)
        self.assertNotIn('TreatWarningsAsErrors', project)
        targets = (ROOT / 'Directory.Build.targets').read_text(encoding='utf-8')
        self.assertIn("'$(TargetFramework)' == 'net11.0-browser'", targets)

    # Issue #576, acceptance "the remaining reflection bindings are compiled bindings": a {Binding} in AXAML compiles to
    # Avalonia's ReflectionBindingExtension, which the trimmer reports (IL2026) and may break once members are trimmed.
    # The trimmed browser publish of 8 December 2026 found exactly one, in Themes/StudioLayout.axaml.
    def test_axaml_bindings_are_compiled(self):
        reflection_binding = re.compile(r'\{(?:Binding|ReflectionBinding)[\s}]')
        offenders = [
            f'{path.relative_to(ROOT)}:{number}'
            for path in sorted((ROOT / 'src').rglob('*.axaml'))
            if 'bin' not in path.parts and 'obj' not in path.parts
            for number, line in enumerate(path.read_text(encoding='utf-8').splitlines(), 1)
            if reflection_binding.search(line)
        ]
        self.assertEqual([], offenders)

    def test_core_reports_blocking_calls_in_asynchronous_code(self):
        editorconfig = (ROOT / '.editorconfig').read_text(encoding='utf-8')
        core = editorconfig.split('[src/BookProof.Core/**.cs]')[1:]
        self.assertTrue(any('dotnet_diagnostic.CA1849.severity = warning' in section.split('\n[')[0] for section in core))


if __name__ == '__main__':
    unittest.main()
