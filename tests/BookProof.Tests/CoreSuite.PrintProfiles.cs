using System.Text.Json;
using Vipl.BookProof.Core.Localization;
using static Vipl.BookProof.Core.PrintSettingValue;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task PrintProfileChecks()
    {
        await Test( "The print setting registry lists every V17 setting once with a default it accepts itself",
            () =>
        {
            var all = PrintSettingRegistry.All;
            Check( all.Length == 138 && all.Select( definition => definition.Key ).Distinct( StringComparer.Ordinal ).Count() == all.Length, "The registry does not hold the 138 distinct settings" );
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

        // Issue #444 (introduced with the profile file in 33ef8bb1): a profile file round-trips one stated value of every
        // category, an explicit zero, the ordered rules and the settings of a newer application, and refuses a foreign,
        // newer, oversized or contradictory file whole. Those settings are now UnknownSettings, beside the kept fields of the
        // file and of each rule that the next test covers.
        await Test( "A print profile file round-trips every category, rules and settings of a newer application exactly, and refuses a foreign, newer, oversized or contradictory file whole",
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
            var gutter = "{ \"format\": \"bookproof-print-profile\", \"version\": 1, \"id\": \"p\", \"name\": \"P\", \"settings\": { \"gutter\": GUTTER } }";
            Check( PrintProfileFile.Parse( gutter.Replace( "GUTTER", "12.5", StringComparison.Ordinal ) ).Values[ "gutter" ] == Of( 12.5m )
                && Refusal( () => PrintProfileFile.Parse( gutter.Replace( "GUTTER", "90", StringComparison.Ordinal ) ) ) == ErrorText.Format( ErrorText.PrintSettingValueNotAccepted, "gutter", "90" )
                && Refusal( () => PrintProfileFile.Parse( gutter.Replace( "GUTTER", "\"wide\"", StringComparison.Ordinal ) ) ) == ErrorText.Format( ErrorText.PrintSettingValueNotAccepted, "gutter", "\"wide\"" )
                && Refusal( () => PrintProfileFile.Parse( gutter.Replace( "\"name\": \"P\"", "\"name\": \"\"", StringComparison.Ordinal ) ) ).Length > 0
                && Refusal( () => PrintProfileFile.Parse( gutter.Replace( "\"id\": \"p\"", "\"id\": \"../p\"", StringComparison.Ordinal ) ) ) == ErrorText.ThePrintProfileFileCannotBeRead,
                "A known setting with a refused value, an empty name or an unsafe identity did not refuse the file" );
            return Task.CompletedTask;
        } );

        // Issue #444: unknown and unsupported fields survive import and export, with validation instead of silent loss. A newer
        // application's fields in the settings, in a rule and beside the settings and rules are kept as written, are each
        // reported as a finding, and are exported as the same JSON; the canonical layout comes back byte for byte.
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
            var findings = PrintProfileFile.Unsupported( read );
            Check( findings.Select( field => field.Path ).SequenceEqual( [ "settings.futureGrid", "settings.futureScale", "rules[0].priority", "rules[0].scope", "assets", "futureFlag", "zeta" ] )
                && findings[ 2 ] == new UnsupportedPrintField( PrintFieldLocation.Rule, "priority", 0 ),
                "An unsupported field was not reported once with its place in the file" );

            const string shuffled = """{ "zeta": null, "rules": [ { "scope": "body", "regex": false, "replacement": "margin: 0", "kind": "css", "priority": 2, "match": "p", "enabled": true }, { "kind": "text", "enabled": false, "match": "--", "replacement": "-", "regex": false } ], "futureFlag": true, "settings": { "futureScale": 1.25, "pdfImageDpi": 600, "tocTitle": "", "indent": 0, "futureGrid": { "rows": [ 1, 2.50, "x" ], "on": true }, "chapterXpath": "", "size": 10.5, "paper": "A5" }, "id": "novel", "assets": { "cover": "cover.jpg", "fonts": [ "a.otf", "b.otf" ] }, "version": 1, "name": "Novel", "format": "bookproof-print-profile" }""";
            using var original = JsonDocument.Parse( shuffled );
            using var exported = JsonDocument.Parse( PrintProfileFile.Serialize( PrintProfileFile.Parse( shuffled ) ) );
            Check( PrintProfileFile.Serialize( read ).ReplaceLineEndings( "\n" ) == canonical.ReplaceLineEndings( "\n" ) && JsonElement.DeepEquals( original.RootElement, exported.RootElement )
                && PrintProfileFile.Parse( shuffled ).Equals( read ),
                "An export did not give back the JSON that was imported" );

            var edited = PrintProfiles.Set( read, "size", Of( 12m ) );
            Check( PrintProfileFile.Unsupported( edited ).SequenceEqual( findings ) && PrintProfileFile.Parse( PrintProfileFile.Serialize( edited ) ).Equals( edited ),
                "Editing a setting dropped a field of a newer application" );
            return Task.CompletedTask;
        } );

        // Issue #444: saved profiles stay readable. A file in the layout 33ef8bb1 introduced, written before the fields of a
        // newer application were kept beside the settings and in rules, reads as before and is written back byte for byte.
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
                && PrintProfileFile.Unsupported( read ).Select( field => field.Path ).SequenceEqual( [ "settings.futureScale" ] )
                && PrintProfileFile.Serialize( read ).ReplaceLineEndings( "\n" ) == earlier.ReplaceLineEndings( "\n" ),
                "A file of the earlier layout was read differently or written back changed" );
            return Task.CompletedTask;
        } );

        // Issue #444: the profile has typed preparation, typography, metadata and output settings, and resets to its
        // defaults. Every category belongs to one group, so resetting a group returns exactly its settings to inheriting
        // (and removes the rules for preparation), while what a newer application wrote stays with the profile.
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
            static string[] StatedKeys( PrintProfile profile ) => [ .. profile.Values.Keys.Order( StringComparer.Ordinal ) ];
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
                && both.Length == 3 && both[ 2 ] is { Name: "NOVEL 2" } && both[ 2 ].Id is not ( "other" or "novel" ) && kept.Length == 2,
                "A collision was not replaced or kept beside under a numbered name" );
            var doubled = PrintProfileLibrary.Duplicate( both, "novel" );
            Check( doubled.Length == 4 && doubled[ 1 ] is { Name: "Novel 3" } && doubled[ 1 ].Values[ "gutter" ] == Of( 6m ) && doubled[ 1 ].Id != "novel"
                && PrintProfileLibrary.Duplicate( kept, "missing" ) == kept && PrintProfileLibrary.Remove( kept, "novel" ).Select( profile => profile.Id ).SequenceEqual( [ "poetry" ] ),
                "Duplicate did not copy the settings under the next free name, or Remove took the wrong profile" );
            ImmutableArray<PrintProfile> full = [ .. Enumerable.Range( 0, PrintProfileLibrary.MaximumCount ).Select( number => PrintProfiles.Create( "p" + number, "Profile " + number ) ) ];
            Check( Refusal( () => PrintProfileLibrary.Add( full, incoming, PrintProfileCollision.KeepBoth ) ) == ErrorText.Format( ErrorText.TooManyPrintProfiles, PrintProfileLibrary.MaximumCount )
                && Refusal( () => PrintProfileLibrary.Duplicate( full, "p0" ) ).Length > 0 && full.Length == PrintProfileLibrary.MaximumCount,
                "A full list accepted another profile" );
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

        // Issue #444: per-profile settings stay apart from the person's presets. A project carries its own copy of the
        // profile, so replacing or removing the preset it started from never changes the project, a change to the project's
        // copy never reaches the preset, and both copies keep what a newer application wrote.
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
            Check( presets[ 0 ].Values[ "gutter" ] == Of( 8m ) && PrintProfileLibrary.Remove( presets, "novel" ).IsEmpty && copy == preset && PrintProfileFile.Unsupported( copy! ).Length == 2,
                "Replacing or removing the preset changed the project's copy, or the project dropped a field of a newer application" );
            var edited = PrintProfiles.Set( copy!, "gutter", Of( 10m ) );
            Check( kept[ 0 ].Values[ "gutter" ] == Of( 6m ) && edited.UnknownFields.Count == 1
                && PrintProfileLibrary.Add( kept, edited, PrintProfileCollision.KeepBoth ) is [ { Name: "Novel" }, { Name: "Novel 2" } ] added && added[ 1 ].Values[ "gutter" ] == Of( 10m ),
                "A change to the project's copy reached the preset, or keeping it beside the preset lost the change" );
            return Task.CompletedTask;
        } );

        // Issue #444: view state and the preview selection stay out of the profile. The V17 reference keeps the previewed
        // page, page count, zoom, actual size, sheet view, sheet index and guides as view state beside the profile fields;
        // none is a setting, a profile file holds only its own fields, and the workspace's view choices never reach it.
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
