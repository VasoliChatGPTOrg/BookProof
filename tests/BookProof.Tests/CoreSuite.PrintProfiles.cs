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
                Unknown = profile.Unknown.SetItem( "futureScale", "1.25" ).SetItem( "futureList", "[ \"a\", { \"b\": true } ]" )
            };
            var json = PrintProfileFile.Serialize( profile );
            var read = PrintProfileFile.Parse( json );
            Check( read.Equals( profile ) && PrintProfileFile.Serialize( read ) == json && read.Values.Count == profile.Values.Count && PrintProfiles.States( read, "spaceBefore" )
                && read.Unknown.Count == 2 && read.Rules.SequenceEqual( profile.Rules ) && json.Contains( "\"futureScale\": 1.25", StringComparison.Ordinal ),
                "The file did not round-trip the stated settings, an explicit zero, the rules or the settings it does not know" );
            Check( PrintProfileFile.Parse( PrintProfileFile.Serialize( PrintProfiles.Create( "p", "Empty" ) ) ) is { Values.Count: 0, Rules.Length: 0, Unknown.Count: 0 }, "An empty profile gained settings in a file" );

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
