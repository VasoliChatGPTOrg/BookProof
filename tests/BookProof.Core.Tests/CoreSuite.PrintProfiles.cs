using System.Text.Json;
using Vipl.BookProof.Core.Localization;
using static Vipl.BookProof.Core.PrintSettingValue;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task PrintProfileChecks()
    {
        // Issue #444 (typed setting registry of the V17 fields), extended for Issue #594 ("per-chapter numbering",
        // "collected-note headings"; the V17 footnote options' Numbering field): the 138 settings of the V17 reference are
        // joined by footnoteNumbering and footnoteTitle, which the collected notes read. Issue #596 ("image DPI/quality"):
        // pdfImageQuality, the JPEG quality of a resampled image, joins them; V17 has the resolution field only. Issue #597
        // ("user-defined signatures, N-up beyond two", "offsets/calibration") adds gridColumns, gridRows, signaturePages and
        // the four printer offsets frontOffsetX, frontOffsetY, backOffsetX and backOffsetY, which imposition reads. Issue #595
        // open point "heading for an index without a section of its own" (owner decision 2026-12-09) adds indexTitle.
        await Test( "The print setting registry lists every V17 setting once with a default it accepts itself",
            () =>
            {
                var all = PrintSettingRegistry.All;
                Check( all.Length == 149 && all.Select( definition => definition.Key ).Distinct( StringComparer.Ordinal ).Count() == all.Length, "The registry does not hold the 149 distinct settings" );
                Check( all.All( definition => definition.Accepts( definition.Default ) ),
                    "A default is refused by its own setting: " + string.Join( ", ", all.Where( definition => !definition.Accepts( definition.Default ) ).Select( definition => definition.Key ) ) );
                Check( Enum.GetValues<PrintSettingCategory>().Where( category => category != PrintSettingCategory.TransformRules ).All( category => PrintSettingRegistry.In( category ).Any() )
                       && !PrintSettingRegistry.In( PrintSettingCategory.TransformRules ).Any(),
                    "A category has no setting, or the rule category holds one" );
                Check( all.Where( definition => definition.Kind == PrintSettingKind.Number ).All( definition => definition.Minimum < definition.Maximum && definition.Step > 0 )
                       && all.Where( definition => definition.Kind == PrintSettingKind.Choice ).All( definition => definition.Choices.Length > 1 ),
                    "A number has no range or a choice has no alternatives" );
                Check( all.SelectMany( definition => new[] { definition.YieldsToDocumentWhen, definition.YieldsToDeviceWhen } ).OfType<string>().All( toggle => PrintSettingRegistry.Find( toggle )?.Kind == PrintSettingKind.Toggle ),
                    "A hand-over names something that is not a toggle" );
                return Task.CompletedTask;
            } );

        await Test( "A print profile states only what it is told, tells an explicit zero from an inherited setting, refuses values out of range and resets a setting or a category",
            () =>
            {
                var empty = PrintProfiles.Create( "p1", "Novel" );
                Check( PrintProfiles.Value( empty, "gutter" ) == Of( 4m ) && !PrintProfiles.States( empty, "gutter" ) && !PrintProfiles.Modified( empty ).Any(), "An empty profile states a setting" );

                var zero = PrintProfiles.Set( empty, "gutter", Of( 0m ) );
                var same = PrintProfiles.Set( zero, "indent", Of( 0m ) );
                Check( PrintProfiles.Value( zero, "gutter" ) == Of( 0m ) && PrintProfiles.IsModified( zero, "gutter" ) && PrintProfiles.States( same, "indent" ) && !PrintProfiles.IsModified( same, "indent" )
                       && PrintProfiles.Modified( same ).SequenceEqual( [ "gutter" ] ) && !PrintProfiles.States( empty, "gutter" ),
                    "An explicit zero is not told from an inherited setting, or an edit changed the profile it started from" );

                Check( SetRefusal( empty, "gutter", Of( 50.5m ) ) == ErrorText.Format( ErrorText.PrintSettingValueNotAccepted, "gutter", "50.5" )
                       && SetRefusal( empty, "gutter", Of( "4" ) ).Length > 0 && SetRefusal( empty, "orientation", Of( "sideways" ) ).Length > 0
                       && SetRefusal( empty, "extraCss", Of( new string( 'x', PrintSettingDefinition.MaximumTextLength + 1 ) ) ).Length > 0,
                    "A value outside the range, of the wrong kind, outside the choices or too long was stated" );

                var typed = PrintProfiles.Set( PrintProfiles.Set( same, "font", Of( "Arial" ) ), "hyphenation", Of( true ) );
                var ruled = PrintProfiles.WithRules( typed, [ new( PrintRuleKind.Text, true, "--", "—" ) ] );
                var pageReset = PrintProfiles.Reset( ruled, PrintSettingCategory.PageSetup );
                Check( !PrintProfiles.States( pageReset, "gutter" ) && PrintProfiles.States( pageReset, "indent" ) && PrintProfiles.States( pageReset, "font" ) && pageReset.Rules.Length == 1
                       && !PrintProfiles.States( PrintProfiles.Reset( ruled, "font" ), "font" ) && PrintProfiles.Reset( ruled, PrintSettingCategory.TransformRules ) is { Rules.Length: 0, Values.Count: 4 },
                    "Reset reached another category, another setting or kept what it should remove" );
                Check( Refusal( () => PrintProfiles.WithRules( empty, [ .. Enumerable.Repeat( new PrintTransformRule( PrintRuleKind.Css, true, "p", "margin: 0" ), PrintProfiles.MaximumRules + 1 ) ] ) ) == ErrorText.ThePrintProfileRulesAreNotValid
                       && Refusal( () => PrintProfiles.ValidName( "  " ) ).Length > 0 && PrintProfiles.ValidName( "  Novel " ) == "Novel",
                    "Too many rules or an empty name were accepted" );
                return Task.CompletedTask;
            } );

        await Test( "A print setting resolves from the profile, then the book's CSS, then the device, then the default, and a hand-over toggle lets the document or device decide",
            () =>
            {
                var empty = PrintProfiles.Create( "p1", "Novel" );
                var leading = PrintSettingRegistry.Find( "leading" )!;
                var gutter = PrintSettingRegistry.Find( "gutter" )!;
                var margin = PrintSettingRegistry.Find( "margin" )!;
                var paper = PrintSettingRegistry.Find( "paper" )!;
                Check( PrintSettingResolver.Resolve( empty, leading ) == new ResolvedPrintSetting( Of( 1.45m ), PrintSettingOrigin.Default )
                       && PrintSettingResolver.Resolve( empty, leading, document: Of( 1.2m ), device: Of( 1.3m ) ) == new ResolvedPrintSetting( Of( 1.2m ), PrintSettingOrigin.Document )
                       && PrintSettingResolver.Resolve( empty, leading, device: Of( 1.3m ) ) == new ResolvedPrintSetting( Of( 1.3m ), PrintSettingOrigin.Device )
                       && PrintSettingResolver.Resolve( PrintProfiles.Set( empty, "leading", Of( 1m ) ), leading, Of( 1.2m ), Of( 1.3m ) ) == new ResolvedPrintSetting( Of( 1m ), PrintSettingOrigin.Profile ),
                    "The order profile, document, device, default is not kept" );
                // The gutter cannot come from the book's CSS, and a value the setting would refuse is not inherited.
                Check( PrintSettingResolver.Resolve( empty, gutter, document: Of( 9m ) ).Origin == PrintSettingOrigin.Default
                       && PrintSettingResolver.Resolve( empty, leading, document: Of( 99m ) ).Origin == PrintSettingOrigin.Default,
                    "A setting inherited a value it cannot take from the document" );

                var own = PrintProfiles.Set( empty, "margin", Of( "narrow" ) );
                var handed = PrintProfiles.Set( own, "docMargins", Of( true ) );
                var sized = PrintProfiles.Set( PrintProfiles.Set( empty, "paper", Of( "B5" ) ), "profileSize", Of( true ) );
                Check( PrintSettingResolver.Resolve( own, margin, document: Of( "page-rule" ) ) == new ResolvedPrintSetting( Of( "narrow" ), PrintSettingOrigin.Profile )
                       && PrintSettingResolver.Resolve( handed, margin, document: Of( "page-rule" ) ) == new ResolvedPrintSetting( Of( "page-rule" ), PrintSettingOrigin.Document )
                       && PrintSettingResolver.Resolve( handed, margin ) == new ResolvedPrintSetting( Of( "narrow" ), PrintSettingOrigin.Profile )
                       && PrintSettingResolver.Resolve( sized, paper, document: Of( "A4" ), device: Of( "custom:90000x120000" ) ) == new ResolvedPrintSetting( Of( "custom:90000x120000" ), PrintSettingOrigin.Device ),
                    "A hand-over toggle did not let the document or the device decide, or decided without a value" );
                return Task.CompletedTask;
            } );

        // Issue #444 (exact profile round-trip, since the profile file of 33ef8bb1): a profile file round-trips one stated
        // value of every category, an explicit zero, the ordered rules and the settings of a newer application, and refuses
        // a foreign, newer, oversized or unidentifiable file whole. Those settings are now UnknownSettings, beside the kept
        // fields of the file and of each rule that the next test covers. Issue #444 (invalid values) narrowed the refusal:
        // a known setting with a value it does not accept no longer refuses the file; the per-field test below covers it.
        await Test( "A print profile file round-trips every category, rules and settings of a newer application exactly, and refuses a foreign, newer, oversized or unidentifiable file whole",
            () =>
            {
                // One stated value per category, chosen to differ from the default where the kind allows.
                var profile = PrintProfiles.Create( "novel-a5", "Novel A5" );
                foreach ( var definition in Enum.GetValues<PrintSettingCategory>().SelectMany( category => PrintSettingRegistry.In( category ).Take( 3 ) ) )
                {
                    var value = definition.Kind switch
                    {
                        PrintSettingKind.Toggle => Of( !definition.Default.Flag ),
                        PrintSettingKind.Number => Of( definition.Maximum ),
                        PrintSettingKind.Choice => Of( definition.Choices[ ^ 1 ] ),
                        PrintSettingKind.Paper => Of( "custom:123456x234567" ),
                        PrintSettingKind.Device => Of( "kindle_pw" ),
                        _ => Of( definition.Key + " \"quoted\" ž" )
                    };
                    profile = PrintProfiles.Set( profile, definition.Key, value );
                }

                profile = PrintProfiles.WithRules( PrintProfiles.Set( profile, "spaceBefore", Of( 0m ) ),
                    [ new( PrintRuleKind.Text, true, @"(\w)-\n(\w)", "$1$2", true ), new( PrintRuleKind.Css, false, "p.note", "font-size: 9pt" ), new( PrintRuleKind.Html, true, "div.h", "h2" ) ] );
                profile = profile with
                {
                    UnknownSettings = profile.UnknownSettings.SetItem( "futureScale", "1.25" ).SetItem( "futureList", "[ \"a\", { \"b\": true } ]" )
                };
                var json = PrintProfileFile.Serialize( profile );
                var read = PrintProfileFile.Parse( json );
                Check( read.Equals( profile ) && PrintProfileFile.Serialize( read ) == json && read.Values.Count == profile.Values.Count && PrintProfiles.States( read, "spaceBefore" )
                       && read.UnknownSettings.Count == 2 && read.Rules.SequenceEqual( profile.Rules ) && json.Contains( "\"futureScale\": 1.25", StringComparison.Ordinal ),
                    "The file did not round-trip the stated settings, an explicit zero, the rules or the settings it does not know" );
                Check( PrintProfileFile.Parse( PrintProfileFile.Serialize( PrintProfiles.Create( "p", "Empty" ) ) ) is { Values.Count: 0, Rules.Length: 0, UnknownSettings.Count: 0 }, "An empty profile gained settings in a file" );

                Check( Refusal( () => PrintProfileFile.Parse( json.Replace( "\"version\": 1", "\"version\": 2", StringComparison.Ordinal ) ) ) == ErrorText.Format( ErrorText.UnsupportedPrintProfileVersion, 2 )
                       && Refusal( () => PrintProfileFile.Parse( json.Replace( PrintProfileFile.FormatName, "bookproof-workspace", StringComparison.Ordinal ) ) ) == ErrorText.ThePrintProfileFileCannotBeRead
                       && Refusal( () => PrintProfileFile.Parse( "{ not a profile" ) ) == ErrorText.ThePrintProfileFileCannotBeRead
                       && Refusal( () => PrintProfileFile.Parse( new string( ' ', PrintProfileFile.MaximumCharacters + 1 ) ) ) == ErrorText.Format( ErrorText.ThePrintProfileFileIsTooLarge, PrintProfileFile.MaximumCharacters ),
                    "A newer, foreign, malformed or oversized file was read" );
                const string gutter = "{ \"format\": \"bookproof-print-profile\", \"version\": 1, \"id\": \"p\", \"name\": \"P\", \"settings\": { \"gutter\": GUTTER } }";
                Check( PrintProfileFile.Parse( gutter.Replace( "GUTTER", "12.5", StringComparison.Ordinal ) ).Values[ "gutter" ] == Of( 12.5m )
                       && Refusal( () => PrintProfileFile.Parse( gutter.Replace( "\"name\": \"P\"", "\"name\": \"\"", StringComparison.Ordinal ) ) ).Length > 0
                       && Refusal( () => PrintProfileFile.Parse( gutter.Replace( "\"id\": \"p\"", "\"id\": \"../p\"", StringComparison.Ordinal ) ) ) == ErrorText.ThePrintProfileFileCannotBeRead,
                    "A stated gutter was not read, or an empty name or an unsafe identity did not refuse the file" );
                return Task.CompletedTask;
            } );

        // Issue #444 (invalid values): a known setting whose value the file states in a form or range it does not accept is
        // refused alone, so that one damaged or newer value no longer costs the whole profile. The field falls back to the
        // next precedence level (the book's CSS, then the default), it is reported with its place and written value, the
        // rest of the file loads, and an export gives the refused and unknown values back byte for byte. Stating or
        // resetting the field replaces its refused value in one undoable step; nothing else changes.
        await Test( "A known print setting with a value it does not accept is refused alone and inherits, while the rest of the file loads and its written value comes back byte for byte",
            () =>
            {
                const string damaged = """
                                       {
                                         "format": "bookproof-print-profile",
                                         "version": 1,
                                         "id": "novel",
                                         "name": "Novel",
                                         "settings": {
                                           "paper": "A13",
                                           "margin": { "top":10 },
                                           "gutter": 9.0E1,
                                           "columns": 2,
                                           "size": "big",
                                           "leading": 1.3,
                                           "align": "dijagonal\u0161no",
                                           "indent": 0,
                                           "hyphenation": 1,
                                           "widows": null,
                                           "futureScale": 1.25
                                         },
                                         "rules": []
                                       }
                                       """;
                var loaded = PrintProfileFile.Parse( damaged );
                Check( loaded.Values.Keys.Order( StringComparer.Ordinal ).SequenceEqual( [ "columns", "indent", "leading" ] ) && loaded.Values[ "indent" ] == Of( 0m )
                    && loaded.RefusedSettings.Keys.Order( StringComparer.Ordinal ).SequenceEqual( [ "align", "gutter", "hyphenation", "margin", "paper", "size", "widows" ] )
                    && loaded.RefusedSettings[ "gutter" ] == "9.0E1" && loaded.RefusedSettings[ "align" ] == "\"dijagonal\\u0161no\"" && loaded.UnknownSettings.ContainsKey( "futureScale" ),
                    "A refused value cost another field, was taken, or was not kept as written" );
                Check( PrintProfileFile.Findings( loaded ).Select( finding => ( finding.Kind, finding.Path, finding.WrittenValue ) ).SequenceEqual( [
                    ( PrintProfileFindingKind.RefusedValue, "settings.paper", "\"A13\"" ),
                    ( PrintProfileFindingKind.RefusedValue, "settings.margin", "{ \"top\":10 }" ),
                    ( PrintProfileFindingKind.RefusedValue, "settings.gutter", "9.0E1" ),
                    ( PrintProfileFindingKind.RefusedValue, "settings.size", "\"big\"" ),
                    ( PrintProfileFindingKind.RefusedValue, "settings.align", "\"dijagonal\\u0161no\"" ),
                    ( PrintProfileFindingKind.RefusedValue, "settings.hyphenation", "1" ),
                    ( PrintProfileFindingKind.RefusedValue, "settings.widows", "null" ),
                    ( PrintProfileFindingKind.UnsupportedSetting, "settings.futureScale", "1.25" ) ] )
                       && PrintProfileFile.Findings( loaded )[ 0 ].Setting == PrintSettingRegistry.Find( "paper" ),
                    "The refused values and the unsupported setting were not reported once each, in file order, with what the file wrote" );

                // Field by field, a refused value falls back to the book's CSS where it states the setting, then to the default.
                var author = PrintAuthorStyle.Read( [ "@page { size: B5 } body { font-size: 12pt; text-align: justify }" ] );
                Check( Status( loaded, "size" ) is { Effective: { Origin: PrintSettingOrigin.Document, Value.Number: 12m }, Stated: false, RefusedValue: "\"big\"", Resettable: true }
                       && Status( loaded, "align" ).Effective == new ResolvedPrintSetting( Of( "justify" ), PrintSettingOrigin.Document )
                       && Status( loaded, "gutter" ).Effective == new ResolvedPrintSetting( Of( 4m ), PrintSettingOrigin.Default )
                       && PrintPageSizes.Trim( loaded, author ) is { Format.Id: "B5", Origin: PrintSettingOrigin.Document } && PrintPageSizes.Trim( loaded ).Origin == PrintSettingOrigin.Default
                       && Status( loaded, "indent" ).Effective == new ResolvedPrintSetting( Of( 0m ), PrintSettingOrigin.Profile ) && Status( loaded, "columns" ).RefusedValue is null,
                    "A refused value did not fall back to the next precedence level, or it hid a value the file states validly" );

                // The export writes the refused and unknown values exactly as loaded, at their place, so the file comes back byte for byte.
                var written = PrintProfileFile.Serialize( loaded );
                Check( written.ReplaceLineEndings( "\n" ) == damaged.ReplaceLineEndings( "\n" ) && PrintProfileFile.Parse( written ).Equals( loaded ),
                    "An export changed a refused or unknown value:\n" + written );
                // Issue #444: one invalid string must be kept as written while the rest of the profile loads.
                var invalidUnicode = PrintProfileFile.Parse( damaged.Replace( """dijagonal\u0161no""", """\ud800""", StringComparison.Ordinal ) );
                Check( invalidUnicode.Values[ "columns" ] == Of( 2m ) && invalidUnicode.RefusedSettings[ "align" ] == "\"\\ud800\"" &&
                    PrintProfileFile.Parse( PrintProfileFile.Serialize( invalidUnicode ) ).Equals( invalidUnicode ),
                    "An invalid Unicode setting was applied, discarded or refused the whole profile" );

                var repeated = PrintProfileFile.Parse( damaged.Replace( "\"columns\": 2,", "\"columns\": \"x\", \"gutter\": 6, \"columns\": 2, \"size\": 10,", StringComparison.Ordinal ) );
                Check( repeated.Values[ "columns" ] == Of( 2m ) && repeated.Values[ "gutter" ] == Of( 6m ) && !repeated.RefusedSettings.ContainsKey( "gutter" )
                       && repeated.RefusedSettings[ "size" ] == "\"big\"" && !repeated.Values.ContainsKey( "size" ),
                    "Of a repeated setting the last value did not count, whether accepted or refused" );

                // Stating or resetting a field replaces its refused value as one step that undo returns; other refused values stay.
                var history = new PrintProfileHistory();
                var stated = PrintProfiles.Set( loaded, "gutter", Of( 6m ) );
                history.Record( loaded, stated, "Change Gutter", "gutter" );
                var reset = PrintProfiles.Reset( stated, "size" );
                history.Record( stated, reset, "Reset Size" );
                var typography = PrintProfiles.Reset( reset, PrintSettingGroup.Typography );
                Check( !stated.RefusedSettings.ContainsKey( "gutter" ) && stated.RefusedSettings.Count == 6 && !reset.RefusedSettings.ContainsKey( "size" )
                       && !PrintProfiles.Holds( reset, "size" ) && PrintProfiles.Holds( reset, "align" ) && typography.RefusedSettings.Keys.Order( StringComparer.Ordinal ).SequenceEqual( [ "margin", "paper" ] )
                       && typography.UnknownSettings.ContainsKey( "futureScale" ) && PrintProfileFile.Serialize( reset ).Contains( "\"margin\": { \"top\":10 }", StringComparison.Ordinal ),
                    "Stating or resetting a field did not replace its refused value alone" );
                Check( history.Undo() == stated && history.Undo() == loaded && history.Redo() == stated && loaded.RefusedSettings.Count == 7,
                    "Undo did not return the refused value as one step" );
                return Task.CompletedTask;
                PrintSettingStatus Status( PrintProfile profile, string key ) => PrintSettingStatuses.Of( profile, PrintSettingRegistry.Find( key )!, author );
            } );

        // Issue #444 (unknown and unsupported fields survive import/export with validation): a newer application's fields in
        // the settings, in a rule and beside the settings and rules are kept as written, are each reported as a finding
        // instead of being lost silently, and are exported as the same JSON; the canonical layout comes back byte for byte.
        // Issue #444 (findings in the inspector): each finding also says what kind of field it is and the JSON it kept.
        await Test( "A print profile file keeps the fields a newer application wrote at every level, reports each as unsupported and exports the same JSON",
            () =>
            {
                const string canonical = """
                                         {
                                           "format": "bookproof-print-profile",
                                           "version": 1,
                                           "id": "novel",
                                           "name": "Novel",
                                           "settings": {
                                             "paper": "A5",
                                             "size": 10.5,
                                             "indent": 0,
                                             "chapterXpath": "",
                                             "tocTitle": "",
                                             "pdfImageDpi": 600,
                                             "futureGrid": { "rows": [ 1, 2.50, "x" ], "on": true },
                                             "futureScale": 1.25
                                           },
                                           "rules": [
                                             {
                                               "kind": "css",
                                               "enabled": true,
                                               "match": "p",
                                               "replacement": "margin: 0",
                                               "regex": false,
                                               "priority": 2,
                                               "scope": "body"
                                             },
                                             {
                                               "kind": "text",
                                               "enabled": false,
                                               "match": "--",
                                               "replacement": "-",
                                               "regex": false
                                             }
                                           ],
                                           "assets": { "cover": "cover.jpg", "fonts": [ "a.otf", "b.otf" ] },
                                           "futureFlag": true,
                                           "zeta": null
                                         }
                                         """;
                var read = PrintProfileFile.Parse( canonical );
                Check( read.Values.Count == 6 && read.Values[ "indent" ] == Of( 0m ) && read.Values[ "tocTitle" ] == Of( "" ) && read.Rules.Length == 2
                       && read.UnknownSettings[ "futureGrid" ] == "{ \"rows\": [ 1, 2.50, \"x\" ], \"on\": true }" && read.Rules[ 0 ].UnknownFields.Count == 2
                       && read.Rules[ 1 ].UnknownFields.IsEmpty && read.UnknownFields.Count == 3,
                    "The settings, an explicit zero or empty text, or the fields of a newer application were not read" );
                var findings = PrintProfileFile.Findings( read );
                Check( findings.Select( field => field.Path ).SequenceEqual( [ "settings.futureGrid", "settings.futureScale", "rules[0].priority", "rules[0].scope", "assets", "futureFlag", "zeta" ] )
                       && findings[ 2 ] == new PrintProfileFinding( PrintProfileFindingKind.UnknownRuleField, "priority", "2", 0 )
                       && findings[ 0 ].Kind == PrintProfileFindingKind.UnsupportedSetting && findings[ 4 ] is { Kind: PrintProfileFindingKind.UnknownFileField, Setting: null },
                    "An unsupported field was not reported once with its place in the file" );

                const string shuffled = """{ "zeta": null, "rules": [ { "scope": "body", "regex": false, "replacement": "margin: 0", "kind": "css", "priority": 2, "match": "p", "enabled": true }, { "kind": "text", "enabled": false, "match": "--", "replacement": "-", "regex": false } ], "futureFlag": true, "settings": { "futureScale": 1.25, "pdfImageDpi": 600, "tocTitle": "", "indent": 0, "futureGrid": { "rows": [ 1, 2.50, "x" ], "on": true }, "chapterXpath": "", "size": 10.5, "paper": "A5" }, "id": "novel", "assets": { "cover": "cover.jpg", "fonts": [ "a.otf", "b.otf" ] }, "version": 1, "name": "Novel", "format": "bookproof-print-profile" }""";
                using var original = JsonDocument.Parse( shuffled );
                using var exported = JsonDocument.Parse( PrintProfileFile.Serialize( PrintProfileFile.Parse( shuffled ) ) );
                Check( PrintProfileFile.Serialize( read ).ReplaceLineEndings( "\n" ) == canonical.ReplaceLineEndings( "\n" ) && JsonElement.DeepEquals( original.RootElement, exported.RootElement )
                    && PrintProfileFile.Parse( shuffled ).Equals( read ),
                    "An export did not give back the JSON that was imported" );

                var edited = PrintProfiles.Set( read, "size", Of( 12m ) );
                Check( PrintProfileFile.Findings( edited ).SequenceEqual( findings ) && PrintProfileFile.Parse( PrintProfileFile.Serialize( edited ) ).Equals( edited ),
                    "Editing a setting dropped a field of a newer application" );
                return Task.CompletedTask;
            } );

        // Issue #444 (asset validation and reset): a refused image inherits the usual cover and round-trips until the cover is reset.
        await Test( "An unusable embedded cover stays in the profile as written without preventing other settings from loading",
            () =>
            {
                const string json = """
                    {"format":"bookproof-print-profile","version":1,"id":"novel","name":"Novel",
                     "settings":{"gutter":6},"embeddedCover":{"name":"cover.png","data":"not base64"}}
                    """;
                var read = PrintProfileFile.Parse( json );
                Check( read.EmbeddedCover is null && PrintProfiles.Value( read, "gutter" ) == Of( 6m ) &&
                       PrintProfileFile.Findings( read ) is [
                           {
                               Kind: PrintProfileFindingKind.RefusedEmbeddedCover, Path: "embeddedCover", Setting.Key: "coverFile",
                               WrittenValue: """{"name":"cover.png","data":"not base64"}"""
                           } ],
                    "An invalid embedded cover was applied, hid an unrelated setting, or lost its original data" );
                Check( PrintProfileFile.Restore( PrintProfileFile.Serialize( read ) ) == read, "Saving the profile lost the refused image" );
                const string coverKey = "coverFile";
                var fieldReset = PrintProfiles.Reset( read, coverKey );
                var categoryReset = PrintProfiles.Reset( read, PrintSettingCategory.CoverAndMetadata );
                Check( PrintProfiles.Holds( read, coverKey ) && !PrintProfiles.Holds( fieldReset, coverKey ) &&
                       PrintProfileFile.Findings( fieldReset ).IsEmpty && fieldReset == categoryReset && PrintProfiles.Value( fieldReset, "gutter" ) == Of( 6m ),
                    "Resetting the cover did not discard its refused asset independently of unrelated settings" );
                return Task.CompletedTask;
            } );

        // Issue #444 (portable profile assets): JSON escaping changes the written size of a base64 string without changing
        // its data. The profile file still has its own limit, and the decoded image still has its smaller asset limit.
        await Test( "A profile reads an embedded cover with JSON-escaped base64 and still refuses oversize image data",
            () =>
            {
                var bytes = new byte[ 192 * 1024 ];
                "GIF89a"u8.CopyTo( bytes );
                var escaped = Convert.ToBase64String( bytes ).Replace( "A", "\\u0041", StringComparison.Ordinal );
                var profile = PrintProfileFile.Parse( FileWithCover( escaped ) );
                Check( profile.EmbeddedCover is { Name: "cover.gif" } cover && cover.Bytes.AsSpan().SequenceEqual( bytes ) &&
                    PrintProfileFile.Findings( profile ).IsEmpty && PrintProfileFile.Parse( PrintProfileFile.Serialize( profile ) ) == profile,
                    "JSON escapes prevented a recognized cover from loading or changed its bytes on export" );

                var oversized = new byte[ PrintProfileCoverAsset.MaximumBytes + 1 ];
                "GIF89a"u8.CopyTo( oversized );
                var refused = PrintProfileFile.Parse( FileWithCover( Convert.ToBase64String( oversized ) ) );
                Check( refused.EmbeddedCover is null && PrintProfileFile.Findings( refused ) is [ { Kind: PrintProfileFindingKind.RefusedEmbeddedCover } ],
                    "The profile applied embedded cover data larger than the asset limit" );
                return Task.CompletedTask;

                static string FileWithCover( string base64 ) => $$"""
                    {"format":"bookproof-print-profile","version":1,"id":"novel","name":"Novel",
                     "embeddedCover":{"name":"cover.gif","data":"{{base64}}"} }
                    """;
            } );

        // Issue #444 (typed profile rules): only a single rule name may select the operation executed on the output copy.
        await Test( "Print profile rule kinds reject numeric and combined names",
            () =>
            {
                Check( PrintProfileFile.Parse( Profile( " CsS " ) ).Rules is [ { Kind: PrintRuleKind.Css } ] );
                foreach ( var kind in new[]
                {
                    "0", "1", "text, css", "text, html", "future-kind"
                } )
                {
                    var source = Profile( kind );
                    Check( Refusal( () => PrintProfileFile.Parse( source ) ) == ErrorText.ThePrintProfileRulesAreNotValid &&
                        PrintProfileFile.Restore( source ) is null, "The profile interpreted an invalid rule kind as an executable rule" );
                }
                return Task.CompletedTask;

                static string Profile( string kind ) => $$"""
                    { "format": "bookproof-print-profile", "version": 1, "id": "novel", "name": "Novel",
                      "rules": [{ "kind": "{{kind}}", "match": "p", "replacement": "margin: 0" }] }
                    """;
            } );

        // Issue #444 (typed profile rules): malformed flags must not silently enable a rule or change its matching mode.
        await Test( "Print profile rule flags must be booleans when stated",
            () =>
            {
                const string minimal = """
                    {"format":"bookproof-print-profile","version":1,"id":"novel","name":"Novel",
                     "rules":[{"kind":"text","match":"x","replacement":"y"}]}
                    """;
                Check( PrintProfileFile.Parse( minimal ).Rules is [ { Enabled: true, Regex: false } ], "A rule without optional flags lost its defaults" );
                foreach ( var flags in new[] { ", \"enabled\":\"false\"", ", \"enabled\":null", ", \"regex\":1" } )
                {
                    var malformed = minimal.Replace( "\"replacement\":\"y\"", "\"replacement\":\"y\"" + flags, StringComparison.Ordinal );
                    Check( Refusal( () => PrintProfileFile.Parse( malformed ) ) == ErrorText.ThePrintProfileRulesAreNotValid &&
                           PrintProfileFile.Restore( malformed ) is null, "An invalid rule flag silently used a default" );
                }
                return Task.CompletedTask;
            } );

        // Issue #444: file import preserves the original UTF-8 text and refuses damaged bytes without replacing them.
        await Test( "Print profile files accept the UTF-8 encoding marker and refuse invalid UTF-8",
            () =>
            {
                const string profile = """{"format":"bookproof-print-profile","version":1,"id":"novel","name":"Čitanje"}""";
                var bytes = Encoding.UTF8.GetBytes( profile );
                byte[] marked = [ .. Encoding.UTF8.Preamble, .. bytes ];
                Check( PrintProfileFile.ParseUtf8( bytes ).Name == "Čitanje" && PrintProfileFile.ParseUtf8( marked ) == PrintProfileFile.Parse( profile ),
                    "The UTF-8 file marker changed the decoded profile" );
                var prefix = """
                    {"format":"bookproof-print-profile","version":1,"id":"novel","name":"
                    """u8;
                byte[] damaged = [ .. prefix, 0xff, .. "\"}"u8 ];
                Check( Refusal( () => PrintProfileFile.ParseUtf8( damaged ) ) == ErrorText.ThePrintProfileFileCannotBeRead,
                    "An invalid UTF-8 byte silently changed the profile name" );
                return Task.CompletedTask;
            } );

        // Issue #444: the rule limit applies before decoding individual records, also when restoring a saved profile.
        await Test( "The print profile reader refuses excess rules before decoding them",
            () =>
            {
                const string rule = """{"kind":"text","match":"x","replacement":"y"}""";
                var allowed = string.Join( ',', Enumerable.Repeat( rule, PrintProfiles.MaximumRules ) );
                const string incompleteText = """{"kind":"text","match":"\uD800","replacement":"y"}""";
                var oversized = Profile( allowed + "," + incompleteText );
                Check( PrintProfileFile.Parse( Profile( allowed ) ).Rules.Length == PrintProfiles.MaximumRules,
                    "A profile at the rule limit was refused" );
                Check( Refusal( () => PrintProfileFile.Parse( oversized ) ) == ErrorText.ThePrintProfileRulesAreNotValid &&
                       PrintProfileFile.Restore( oversized ) is null, "The reader decoded rules beyond the array limit" );
                return Task.CompletedTask;

                static string Profile( string rules ) => $$"""
                    {"format":"bookproof-print-profile","version":1,"id":"novel","name":"Novel","rules":[{{rules}}]}
                    """;
            } );

        // Issue #444 (saved profiles stay readable): a file in the layout 33ef8bb1 introduced, written before the fields of
        // a newer application were kept beside the settings and in rules, reads as before and is written back byte for byte.
        await Test( "A version 1 print profile file written before kept file and rule fields existed reads the same and is written back unchanged",
            () =>
            {
                const string earlier = """
                                       {
                                         "format": "bookproof-print-profile",
                                         "version": 1,
                                         "id": "novel",
                                         "name": "Novel",
                                         "settings": {
                                           "gutter": 6,
                                           "hyphenation": true,
                                           "futureScale": 1.25
                                         },
                                         "rules": [
                                           {
                                             "kind": "text",
                                             "enabled": true,
                                             "match": "--",
                                             "replacement": "-",
                                             "regex": false
                                           }
                                         ]
                                       }
                                       """;
                var read = PrintProfileFile.Parse( earlier );
                Check( read.Values.Count == 2 && read.Rules is [ { Kind: PrintRuleKind.Text, Match: "--", UnknownFields.Count: 0 } ] && read.UnknownFields.IsEmpty
                       && PrintProfileFile.Findings( read ).Select( field => field.Path ).SequenceEqual( [ "settings.futureScale" ] )
                       && PrintProfileFile.Serialize( read ).ReplaceLineEndings( "\n" ) == earlier.ReplaceLineEndings( "\n" ),
                    "A file of the earlier layout was read differently or written back changed" );
                return Task.CompletedTask;
            } );

        // Issue #444 (typed preparation, typography, metadata and output settings; reset): every category belongs to one
        // group, so resetting a group returns exactly its settings to inheriting (and removes the rules for preparation),
        // while what a newer application wrote stays with the profile.
        await Test( "Print settings form typed page layout, typography, preparation, book matter and output groups, and resetting a group returns exactly its settings to their defaults",
            () =>
            {
                var groups = Enum.GetValues<PrintSettingGroup>();
                Check( groups.Sum( group => PrintSettingRegistry.In( group ).Count() ) == PrintSettingRegistry.All.Length && groups.All( group => PrintSettingRegistry.In( group ).Any() )
                    && Enum.GetValues<PrintSettingCategory>().All( category => groups.Count( group => PrintSettingGroups.Categories( group ).Contains( category ) ) == 1 ),
                    "A setting or a category belongs to no group or to two" );
                Check( PrintSettingGroups.Of( PrintSettingCategory.PageSetup ) == PrintSettingGroup.PageLayout && PrintSettingGroups.Of( PrintSettingCategory.Css ) == PrintSettingGroup.Typography
                    && PrintSettingGroups.Of( PrintSettingCategory.TransformRules ) == PrintSettingGroup.Preparation && PrintSettingGroups.Of( PrintSettingCategory.CoverAndMetadata ) == PrintSettingGroup.BookMatter
                    && PrintSettingGroups.Of( PrintSettingCategory.Diagnostics ) == PrintSettingGroup.Output,
                    "A category is in the wrong group" );

                var stated = new Dictionary<string, PrintSettingValue>
                {
                    [ "gutter" ] = Of( 6m ),
                    [ "size" ] = Of( 10.5m ),
                    [ "extraCss" ] = Of( "p { margin: 0 }" ),
                    [ "punctuation" ] = Of( "smart-punctuation" ),
                    [ "chapterXpath" ] = Of( "" ),
                    [ "metaTitle" ] = Of( "Novel" ),
                    [ "tocTitle" ] = Of( "" ),
                    [ "pdfImageDpi" ] = Of( 600m ),
                    [ "sheetPaper" ] = Of( "A3" )
                };
                var built = PrintProfiles.WithRules( stated.Aggregate( PrintProfiles.Create( "novel", "Novel" ), ( growing, entry ) => PrintProfiles.Set( growing, entry.Key, entry.Value ) ),
                    [ new( PrintRuleKind.Text, true, "--", "-" ) ] );
                var profile = built with
                {
                    UnknownSettings = built.UnknownSettings.SetItem( "futureScale", "1.25" ),
                    UnknownFields = built.UnknownFields.SetItem( "assets", "{}" )
                };
                Check( StatedKeys( PrintProfiles.Reset( profile, PrintSettingGroup.Typography ) ).SequenceEqual( [ "chapterXpath", "gutter", "metaTitle", "pdfImageDpi", "punctuation", "sheetPaper", "tocTitle" ] )
                       && PrintProfiles.Reset( profile, PrintSettingGroup.Typography ).Rules.Length == 1
                       && PrintProfiles.Reset( profile, PrintSettingGroup.Preparation ) is { Rules.Length: 0, Values.Count: 7 } prepared && !PrintProfiles.States( prepared, "chapterXpath" )
                       && StatedKeys( PrintProfiles.Reset( profile, PrintSettingGroup.BookMatter ) ).SequenceEqual( [ "chapterXpath", "extraCss", "gutter", "pdfImageDpi", "punctuation", "sheetPaper", "size" ] ),
                    "Resetting a group reached another group or kept one of its own settings or rules" );

                var cleared = groups.Aggregate( profile, PrintProfiles.Reset );
                Check( cleared.Values.IsEmpty && cleared.Rules.IsEmpty && cleared.UnknownSettings.Count == 1 && cleared.UnknownFields.Count == 1
                       && PrintSettingRegistry.All.All( definition => PrintSettingResolver.Resolve( cleared, definition ) == new ResolvedPrintSetting( definition.Default, PrintSettingOrigin.Default ) ),
                    "Resetting every group did not return each setting to its default, or dropped a field of a newer application" );
                return Task.CompletedTask;
                static string[] StatedKeys( PrintProfile reset ) => [ .. reset.Values.Keys.Order( StringComparer.Ordinal ) ];
            } );

        await Test( "Kept print profiles replace or keep both on a collision, duplicate under a numbered name, and never change the list they start from",
            () =>
            {
                var novel = PrintProfiles.Set( PrintProfiles.Create( "novel", "Novel" ), "gutter", Of( 6m ) );
                ImmutableArray<PrintProfile> kept = [ novel, PrintProfiles.Create( "poetry", "Poetry" ) ];
                var incoming = PrintProfiles.Create( "other", "NOVEL" );
                var replaced = PrintProfileLibrary.Add( kept, incoming, PrintProfileCollision.Replace );
                var both = PrintProfileLibrary.Add( kept, incoming, PrintProfileCollision.KeepBoth );
                Check( PrintProfileLibrary.Collisions( kept, incoming ).SequenceEqual( [ novel ] ) && replaced.Select( profile => profile.Id ).SequenceEqual( [ "poetry", "other" ] )
                    && both is [ _, _, { Name: "NOVEL 2", Id: not ( "other" or "novel" ) } ] && kept.Length == 2,
                    "A collision was not replaced or kept beside under a numbered name" );
                var doubled = PrintProfileLibrary.Duplicate( both, "novel" );
                Check( doubled is [ _, { Name: "Novel 3" }, _, _ ] && doubled[ 1 ].Values[ "gutter" ] == Of( 6m ) && doubled[ 1 ].Id != "novel"
                       && PrintProfileLibrary.Duplicate( kept, "missing" ) == kept && PrintProfileLibrary.Remove( kept, "novel" ).Select( profile => profile.Id ).SequenceEqual( [ "poetry" ] ),
                    "Duplicate did not copy the settings under the next free name, or Remove took the wrong profile" );
                ImmutableArray<PrintProfile> full = [ .. Enumerable.Range( 0, PrintProfileLibrary.MaximumCount ).Select( number => PrintProfiles.Create( "p" + number, "Profile " + number ) ) ];
                Check( Refusal( () => PrintProfileLibrary.Add( full, incoming, PrintProfileCollision.KeepBoth ) ) == ErrorText.Format( ErrorText.TooManyPrintProfiles, PrintProfileLibrary.MaximumCount )
                       && Refusal( () => PrintProfileLibrary.Duplicate( full, "p0" ) ).Length > 0 && full.Length == PrintProfileLibrary.MaximumCount,
                    "A full list accepted another profile" );

                // Issue #444 (preset identity and exact round-trip): a numbered name must not cut a supplementary character in half.
                var prefix = new string( 'a', PrintProfiles.MaximumNameLength - 3 );
                var longNamed = novel with
                {
                    Name = prefix + "\U0001F4DAz"
                };
                var copy = PrintProfileLibrary.Duplicate( [ longNamed ], longNamed.Id )[ 1 ];
                var keptBoth = PrintProfileLibrary.Add( [ longNamed ], longNamed, PrintProfileCollision.KeepBoth )[ 1 ];
                Check( copy.Name == prefix + " 2" && keptBoth.Name == copy.Name &&
                    PrintProfileFile.Parse( PrintProfileFile.Serialize( copy ) ) == copy &&
                    PrintProfileFile.Parse( PrintProfileFile.Serialize( keptBoth ) ) == keptBoth,
                    "Numbering a long preset name cut a Unicode character or changed the profile on reopen" );
                return Task.CompletedTask;
            } );

        await Test( "A project's workspace state carries its print profile as a profile file and drops one that is no longer a profile",
            () =>
            {
                var profile = PrintProfiles.Set( PrintProfiles.Create( "novel", "Novel" ), "gutter", Of( 6m ) );
                var restored = WorkspaceState.Restore( new()
                {
                    PrintProfile = PrintProfileFile.Serialize( profile )
                }, null, null, false );
                Check( PrintProfileFile.Restore( restored.PrintProfile ) == profile, "The profile did not come back with the workspace state" );
                foreach ( var damaged in new[] { "{", "", "{\"format\":\"something-else\"}" } )
                {
                    Check( WorkspaceState.Restore( new()
                    {
                        PrintProfile = damaged
                    }, null, null, false ).PrintProfile is null && PrintProfileFile.Restore( damaged ) is null, "A damaged profile was kept: " + damaged );
                }

                return Task.CompletedTask;
            } );

        // Issue #444 (profile persistence): compact Unicode rules from an accepted profile can grow past the file import
        // limit once the application writes indentation and Unicode escapes into its embedded profile.
        await Test( "A print profile survives workspace restore when its Unicode escapes exceed the import limit",
            () =>
            {
                var text = new string( 'к', 4096 );
                var rule = $$"""{ "kind": "text", "match": "{{text}}", "replacement": "{{text}}" }""";
                var rules = string.Join( ',', Enumerable.Repeat( rule, 50 ) );
                var imported = PrintProfileFile.Parse( $$"""{ "format": "bookproof-print-profile", "version": 1, "id": "novel", "name": "Novel", "rules": [{{rules}}] }""" );
                var stored = PrintProfileFile.Serialize( imported );
                Check( stored.Length > PrintProfileFile.MaximumCharacters );
                var workspace = WorkspaceState.Restore( new()
                {
                    PrintProfile = stored
                }, null, null, false );
                Check( workspace.PrintProfile == stored && PrintProfileFile.Restore( workspace.PrintProfile ) == imported,
                    "Restoring the workspace lost the imported print profile" );
                Check( Refusal( () => PrintProfileFile.Parse( stored ) ) == ErrorText.Format( ErrorText.ThePrintProfileFileIsTooLarge, PrintProfileFile.MaximumCharacters ) );
                return Task.CompletedTask;
            } );

        // Issue #444 (versioned validation and field-level refusal): malformed versions, names and field names refuse
        // the profile. A malformed known setting value is kept in the profile, and the workspace still reopens.
        await Test( "Malformed print profile identity refuses the profile while malformed setting text only refuses its value",
            () =>
            {
                foreach ( var version in new[]
                {
                    "\"1\"", "true", "null", "[]", "{}", "1.5", "2147483648"
                } )
                {
                    var json = $$"""{ "format": "bookproof-print-profile", "version": {{version}}, "id": "novel", "name": "Novel" }""";
                    CheckRefused( json );
                }

                CheckRefused( """{ "format": "bookproof-print-profile", "version": 1, "id": "novel", "name": "\uD800" }""" );
                CheckRefused( """{ "format": "bookproof-print-profile", "version": 1, "id": "novel", "name": "Novel", "settings": { "\uD800": true } }""" );
                const string refusedCover = """{ "format": "bookproof-print-profile", "version": 1, "id": "novel", "name": "Novel", "settings": { "coverFile": "\uD800" } }""";
                var reopened = WorkspaceState.Restore( new()
                {
                    PrintProfile = refusedCover,
                    RibbonCollapsed = true
                }, null, null, false );
                var profile = PrintProfileFile.Restore( reopened.PrintProfile );
                Check( reopened.RibbonCollapsed && profile is not null && !profile.Values.ContainsKey( "coverFile" ) &&
                       profile.RefusedSettings[ "coverFile" ] == "\"\\uD800\"",
                    "Restoring the workspace applied or lost the malformed cover setting" );
                return Task.CompletedTask;

                void CheckRefused( string json )
                {
                    Check( Refusal( () => PrintProfileFile.Parse( json ) ) == ErrorText.ThePrintProfileFileCannotBeRead,
                        "The malformed profile did not get the profile-file refusal: " + json );
                    var workspace = WorkspaceState.Restore( new()
                    {
                        PrintProfile = json,
                        RibbonCollapsed = true
                    }, null, null, false );
                    Check( workspace.PrintProfile is null && workspace.RibbonCollapsed, "The malformed profile interfered with restoring the workspace" );
                }
            } );

        // Issue #444 (profile import and export): individual valid rules can exceed the file limit together. Reject
        // that export before replacing an existing readable file, using the same size limit as the reader.
        await Test( "Export refuses an oversized print profile before replacing an existing readable file",
            async () =>
            {
                var profile = PrintProfiles.Create( "novel", "Novel" );
                var text = new string( 'a', 4096 );
                var rule = new PrintTransformRule( PrintRuleKind.Text, true, text, text );
                var large = PrintProfiles.WithRules( profile, [ .. Enumerable.Repeat( rule, PrintProfiles.MaximumRules ) ] );
                var folder = Directory.CreateTempSubdirectory( "bookproof-profile-limit" );
                try
                {
                    var destination = Path.Combine( folder.FullName, "novel" + PrintProfileFile.FileExtension );
                    await PrintProfileFile.WriteAsync( profile, destination, [] );
                    var before = await File.ReadAllBytesAsync( destination );
                    try
                    {
                        await PrintProfileFile.WriteAsync( large, destination, [] );
                        Check( false, "Export accepted a profile larger than the reader supports" );
                    }
                    catch ( InvalidDataException error )
                    {
                        Check( error.Message == ErrorText.Format( ErrorText.ThePrintProfileFileIsTooLarge, PrintProfileFile.MaximumCharacters ) );
                    }

                    var after = await File.ReadAllBytesAsync( destination );
                    Check( before.SequenceEqual( after ), "The refused export changed the existing profile file" );
                    Check( PrintProfileFile.Parse( await File.ReadAllTextAsync( destination ) ) == profile );
                }
                finally
                {
                    folder.Delete( recursive: true );
                }
            } );

        // Issue #444 (per-profile settings apart from user presets): a project carries its own copy of the profile, so
        // replacing or removing the preset it started from never changes the project, a change to the project's copy never
        // reaches the preset, and both copies keep what a newer application wrote.
        await Test( "A project's print profile is its own copy: replacing or removing the preset it came from never changes it, and neither copy drops fields of a newer application",
            () =>
            {
                var preset = PrintProfileFile.Parse( """{ "format": "bookproof-print-profile", "version": 1, "id": "novel", "name": "Novel", "settings": { "gutter": 6, "futureScale": 1.25 }, "rules": [], "assets": { "cover": "cover.jpg" } }""" );
                ImmutableArray<PrintProfile> kept = [ preset ];
                var project = new WorkspaceState
                {
                    PrintProfile = PrintProfileFile.Serialize( preset )
                };
                var presets = PrintProfileLibrary.Add( kept, PrintProfiles.Set( preset, "gutter", Of( 8m ) ), PrintProfileCollision.Replace );
                var copy = PrintProfileFile.Restore( WorkspaceState.Restore( project, null, null, false ).PrintProfile );
                Check( presets[ 0 ].Values[ "gutter" ] == Of( 8m ) && PrintProfileLibrary.Remove( presets, "novel" ).IsEmpty && copy == preset && PrintProfileFile.Findings( copy ).Length == 2,
                    "Replacing or removing the preset changed the project's copy, or the project dropped a field of a newer application" );
                var edited = PrintProfiles.Set( copy!, "gutter", Of( 10m ) );
                Check( kept[ 0 ].Values[ "gutter" ] == Of( 6m ) && edited.UnknownFields.Count == 1
                                                                && PrintProfileLibrary.Add( kept, edited, PrintProfileCollision.KeepBoth ) is [ { Name: "Novel" }, { Name: "Novel 2" } ] added && added[ 1 ].Values[ "gutter" ] == Of( 10m ),
                    "A change to the project's copy reached the preset, or keeping it beside the preset lost the change" );
                return Task.CompletedTask;
            } );

        // Issue #444 (view state and preview selection kept separate): the V17 reference keeps the previewed page, page
        // count, zoom, actual size, sheet view, sheet index and guides as view state beside the profile fields; none is a
        // setting, a profile file holds only its own fields, and the workspace's view choices never reach it.
        await Test( "A print profile holds no view state: the previewed page, zoom, sheet view and guides are no settings, and the workspace's view choices never change the profile it carries",
            () =>
            {
                string[] viewState = [ "page", "count", "zoom", "actual", "sheet", "sheetIndex", "guides" ];
                var every = PrintSettingRegistry.All.Aggregate( PrintProfiles.Create( "novel", "Novel" ), ( profile, definition ) => PrintProfiles.Set( profile, definition.Key, definition.Default ) );
                var stored = PrintProfileFile.Serialize( every );
                using var file = JsonDocument.Parse( stored );
                Check( viewState.All( key => PrintSettingRegistry.Find( key ) is null )
                       && file.RootElement.EnumerateObject().Select( field => field.Name ).SequenceEqual( [ "format", "version", "id", "name", "settings", "rules" ] )
                       && file.RootElement.GetProperty( "settings" ).EnumerateObject().Count() == PrintSettingRegistry.All.Length,
                    "A view state is a print setting, or a profile file holds more than its own fields" );
                var viewed = WorkspaceState.Restore( new()
                {
                    PrintProfile = stored,
                    RibbonTab = StudioRibbonTab.PrintOutput
                }, null, null, false );
                Check( viewed.PrintProfile == stored && viewed.RibbonTab == StudioRibbonTab.PrintOutput, "A view choice of the workspace changed the profile it carries" );
                return Task.CompletedTask;
            } );
    }

    /// <summary>The message a print model operation is refused with, or an empty text when it is accepted.</summary>
    private static string Refusal( Action action )
    {
        try
        {
            action();
            return "";
        }
        catch ( InvalidDataException refused )
        {
            return refused.Message;
        }
    }

    /// <summary>The message stating <paramref name="value"/> in <paramref name="profile"/> is refused with, or an empty text.</summary>
    private static string SetRefusal( PrintProfile profile, string key, PrintSettingValue value ) => Refusal( () => PrintProfiles.Set( profile, key, value ) );
}
