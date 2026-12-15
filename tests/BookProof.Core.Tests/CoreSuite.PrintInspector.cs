using System.Globalization;
using Vipl.BookProof.Core.Localization;
using static Vipl.BookProof.Core.PrintSettingValue;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task PrintInspectorChecks()
    {
        // Issue #443 (units/default/inherited/modified/unsupported status): the inspector tells for each field whether the
        // default applies, the book's CSS or the device supplies it, the profile sets it, or the profile sets an explicit
        // zero or empty value, and what resetting would bring back. The status must be the resolver's own answer, so that
        // the inspector cannot show a value a print would not use.
        await Test( "Each print setting's status says whether the default, the book's CSS and its rule, the device, the profile or an explicit zero or empty value decides it, and what it inherits",
            () =>
            {
                var author = PrintAuthorStyle.Read( [ "@page { size: A4 } body { font-size: 12pt; text-indent: 16px; hyphens: auto }" ] );
                var empty = PrintProfiles.Create( "novel", "Novel" );
                var profile = PrintProfiles.Set( PrintProfiles.Set( PrintProfiles.Set( PrintProfiles.Set( empty, "size", Of( 10m ) ), "indent", Of( 0m ) ), "tocTitle", Of( "" ) ),
                    "gutter",
                    Of( 7m ) );

                Check( Status( empty, "gutter" ) is { Kind: PrintSettingStatusKind.Default, Stated: false, Overrides: false, BookCss: null }
                       && Status( empty, "size" ) is { Kind: PrintSettingStatusKind.BookCss, BookCss.Source: PrintAuthorSource.StyleRule, Effective.Value.Number: 12m }
                       && Status( empty, "paper" ) is { Kind: PrintSettingStatusKind.BookCss, BookCss.Source: PrintAuthorSource.PageRule, Effective.Value.Text: "A4" },
                    "An unstated setting did not report the default, or the book's CSS with its rule" );
                Check( Status( profile, "size" ) is { Kind: PrintSettingStatusKind.Profile, Overrides: true, Inherited: { Origin: PrintSettingOrigin.Document, Value.Number: 12m } }
                       && Status( profile, "gutter" ) is { Kind: PrintSettingStatusKind.Profile, ProfileValue.Number: 7m, Inherited.Origin: PrintSettingOrigin.Default }
                       && Status( profile, "indent" ) is { Kind: PrintSettingStatusKind.ExplicitEmpty, Inherited: { Origin: PrintSettingOrigin.Document, Value.Number: 16m } }
                       && Status( profile, "tocTitle" ) is { Kind: PrintSettingStatusKind.ExplicitEmpty, Inherited: { Origin: PrintSettingOrigin.Default, Value.Text: "Contents" } }
                       && Status( PrintProfiles.Set( empty, "size", Of( 12m ) ), "size" ) is { Kind: PrintSettingStatusKind.Profile, Stated: true, Overrides: false },
                    "A stated value, an explicit zero or empty text, or a value equal to the inherited one was not reported as the profile's with what it replaces" );

                // A profile that hands its page to the output device keeps its own paper, which then waits.
                var sized = PrintProfiles.Set( PrintProfiles.Set( PrintProfiles.Set( empty, "paper", Of( "B5" ) ), "outputProfile", Of( "kindle_pw" ) ), "profileSize", Of( true ) );
                Check( Status( sized, "paper" ) is { Kind: PrintSettingStatusKind.Device, ProfileYields: true, ProfileValue.Text: "B5", Effective.Value.Text: var devicePaper }
                       && devicePaper == PrintPageSizes.DevicePaper( "kindle_pw" )!.Id && PrintPageSizes.Trim( sized, author ).Origin == PrintSettingOrigin.Device
                       && Status( PrintProfiles.Reset( sized, "paper" ), "paper" ) is { Kind: PrintSettingStatusKind.Device, ProfileYields: false },
                    "A paper handed to the device did not report the device's page and the profile's waiting paper" );

                Check( PrintSettingRegistry.All.All( definition => PrintSettingStatuses.Of( profile, definition, author ).Effective
                                                                   == PrintSettingResolver.Resolve( profile, definition, author, PrintPageSizes.DeviceOffer( profile, definition ) ) )
                       && PrintSettingStatuses.StatedByBookCss( author ).Select( definition => definition.Key ).SequenceEqual( [ "paper", "orientation", "size", "indent", "hyphenation" ] )
                       && !PrintSettingStatuses.StatedByBookCss( PrintAuthorStyle.None ).Any(),
                    "A status disagrees with the resolver, or the settings the book's CSS states are not listed in registry order" );
                return Task.CompletedTask;

                PrintSettingStatus Status( PrintProfile stated, string key ) => SettingStatus( stated, key, author );
            } );

        // Issue #443 (engine-not-applied status; no fake effect): a field the print does not apply must say so and name the
        // issue that builds it, and a field it applies must not. The registry's marks are checked against the keys the
        // existing engine mappings read, less those they read only to report as not applied, so a mark cannot drift from
        // what a print does when a mapping gains or loses a setting. Issue #595 (printIndex applied, no fake effect): the
        // printed index reads printIndex, so the setting is applied and its notice is gone.
        // Issue #593 (coverFile, coverAspect, preferSourceCover, sort and rating fields), changing this check of 7a2514ab:
        // the front matter applies every cover setting it reads, so it no longer lists keys read only to report them.
        // Issue #588 (columns/columnGap engine mapping): the column style reads columns and columnGap, so both are applied
        // and their notices are gone.
        // Issue #690 (output-copy pipeline, transferred from #451/#452): PrintPreparation applies punctuation, transliterate and
        // every heuristic setting to the output copy, so their notices are gone; encoding then still waited for #451. Issue #690
        // (transferred #453 structure items): PrintOutputStructure and PrintOutputAlternateText apply chapterMark, breakXpath,
        // removeFirstImage and altFromMetadata, and PrintOutputFakeMargins fakeMargins, to the output copy; startXpath still
        // waits for #453. PrintInputEncoding applies the encoding override (#451) to the output copy.
        await Test( "Every print setting is marked as applied exactly when an engine mapping applies it, and each one the print does not apply yet names its issue",
            () =>
            {
                ImmutableArray<string>[] mappings =
                [
                    PrintMargins.SettingKeys,
                    PrintPreparation.SettingKeys,
                    PrintOutputStructure.SettingKeys,
                    [ PrintOutputAlternateText.SettingKey ],
                    [ PrintOutputFakeMargins.SettingKey ],
                    [ PrintInputEncoding.SettingKey ],
                    PrintPageSizes.SettingKeys,
                    PrintStylePolicy.SettingKeys,
                    [ PrintExtraCss.SettingKey ],
                    PrintFontStyle.SettingKeys,
                    PrintParagraphStyle.SettingKeys,
                    PrintBreakStyle.SettingKeys,
                    PrintColumnStyle.SettingKeys,
                    PrintFrontMatter.SettingKeys,
                    PrintOutputMetadata.SettingKeys,
                    PrintContentsSettings.SettingKeys,
                    PrintIndex.SettingKeys,
                    PrintNoteSettings.SettingKeys,
                    PrintRunningSettings.SettingKeys,
                    PrintPdfSettings.SettingKeys,
                    PrintImpositionSettings.SettingKeys
                ];
                var applied = mappings
                    .SelectMany( keys => keys )
                    .Except( PrintPdfSettings.UnappliedKeys, StringComparer.Ordinal )
                    .ToHashSet( StringComparer.Ordinal );

                // A toggle that hands an applied setting to the book or the device takes effect through the resolver.
                applied.UnionWith( PrintSettingRegistry.All
                    .Where( definition => applied.Contains( definition.Key ) )
                    .SelectMany( definition => new[] { definition.YieldsToDocumentWhen, definition.YieldsToDeviceWhen } )
                    .OfType<string>() );
                var marked = PrintSettingRegistry.All.Where( definition => definition.Printed ).Select( definition => definition.Key ).ToHashSet( StringComparer.Ordinal );
                Check( marked.SetEquals( applied ),
                    "Marked as applied but read by no mapping: " + string.Join( ", ", marked.Except( applied ) ) + "; applied but marked otherwise: " + string.Join( ", ", applied.Except( marked ) ) );
                Check( PrintSettingRegistry.All.Where( definition => !definition.Printed ).All( definition => definition.NotAppliedIssue is > 0 != definition.InterfaceOnly )
                       && PrintSettingRegistry.All.Where( definition => definition.InterfaceOnly ).Select( definition => definition.Key ).SequenceEqual( [ "unit" ] )
                       && PrintSettingRegistry.Find( "startXpath" ) is { NotAppliedIssue: 453, Printed: false } && PrintSettingRegistry.Find( "fakeMargins" ) is { NotAppliedIssue: null, Printed: true } && PrintSettingRegistry.Find( "heuristics" ) is { NotAppliedIssue: null, Printed: true } && PrintSettingRegistry.Find( "hyphenation" ) is { NotAppliedIssue: null, Printed: true },
                    "A setting the print does not apply names no issue, or is marked both as waiting and as changing only the interface" );
                Check( PrintRibbons.Commands.All( command => command.Setting is not { InterfaceOnly: true } ), "A print ribbon command states a setting that changes only the interface" );
                return Task.CompletedTask;
            } );

        // Issue #443 (contextual dependencies) and #448 (mutually exclusive no-space and blank-line modes): an edit that switches
        // one spacing mode on switches the other off in the same change, so a person never asks the print for both; a profile
        // file that states both keeps them and both fields report the conflict the print itself reports. A setting that takes
        // effect only under a toggle says which toggle holds it back, matching what the engine mappings read.
        await Test( "Switching on one paragraph spacing mode switches the other off in one edit, a profile stating both reports the print's conflict, and a setting names the toggle it waits for",
            () =>
            {
                var author = PrintAuthorStyle.Read( [ "p { margin: 0 0 1em }" ] );
                var empty = PrintProfiles.Create( "pasusi", "Pasusi" );

                var blank = PrintProfiles.Edit( empty, "blankLine", Of( true ) );
                var none = PrintProfiles.Edit( blank, "noParaSpace", Of( true ) );
                var back = PrintProfiles.Edit( none, "blankLine", Of( true ) );
                Check( PrintProfiles.Value( none, "noParaSpace" ).Flag && !PrintProfiles.States( none, "blankLine" )
                                                                       && PrintProfiles.Value( back, "blankLine" ).Flag && !PrintProfiles.States( back, "noParaSpace" )
                                                                       && PrintProfiles.Edit( blank, "noParaSpace", Of( false ) ) == PrintProfiles.Set( blank, "noParaSpace", Of( false ) )
                                                                       && PrintProfiles.Edit( empty, "gutter", Of( 5m ) ) == PrintProfiles.Set( empty, "gutter", Of( 5m ) ),
                    "Switching on one spacing mode did not switch the other off, or an edit that excludes nothing changed more than its setting" );

                var both = PrintProfiles.Set( blank, "noParaSpace", Of( true ) );
                Check( Status( both, "noParaSpace" ).Conflict?.Key == "blankLine" && Status( both, "blankLine" ).Conflict?.Key == "noParaSpace"
                    && PrintParagraphStyle.Read( both, author ).SpacingModesConflict
                    && Status( blank, "blankLine" ).Conflict is null && Status( none, "noParaSpace" ).Conflict is null && !PrintParagraphStyle.Read( none, author ).SpacingModesConflict,
                    "A profile stating both spacing modes does not report the conflict the print reports, or a single mode reports one" );
                Check( PrintSettingRegistry.All.Where( definition => definition.Excludes is not null )
                           .All( definition => definition.Kind == PrintSettingKind.Toggle && PrintSettingRegistry.Find( definition.Excludes! ) is { Kind: PrintSettingKind.Toggle } other && other.Excludes == definition.Key )
                       && PrintSettingRegistry.All.Where( definition => definition.AppliesWhen is not null ).All( definition => PrintSettingRegistry.Find( definition.AppliesWhen! ) is { Kind: PrintSettingKind.Toggle } ),
                    "An exclusion is not mutual between toggles, or a setting waits for something that is no toggle" );

                // The blank line size takes effect only with the blank line, as the paragraph mapping reads it.
                Check( Status( empty, "blankLineSize" ).WaitingFor?.Key == "blankLine" && Status( blank, "blankLineSize" ).WaitingFor is null
                    && PrintParagraphStyle.Read( Stating( empty, "blankLineSize", 2 ), author ).Css == PrintParagraphStyle.Read( empty, author ).Css
                    && PrintParagraphStyle.Read( Stating( blank, "blankLineSize", 2 ), author ).Css != PrintParagraphStyle.Read( blank, author ).Css,
                    "The blank line size does not report the blank line it waits for, or the print does not ignore it without one" );

                // The heuristic rules take effect only with heuristic processing, and the unwrap factor only with unwrapping too.
                var unwrapping = Stating( empty, "unwrap", true );
                var processing = Stating( Stating( empty, "heuristics", true ), "unwrap", false );
                Check( Status( unwrapping, "unwrapFactor" ).WaitingFor?.Key == "heuristics" && Status( processing, "unwrapFactor" ).WaitingFor?.Key == "unwrap"
                    && Status( Stating( processing, "unwrap", true ), "unwrapFactor" ).WaitingFor is null && Status( unwrapping, "dehyphenate" ).WaitingFor?.Key == "heuristics"
                    && !OcrHeuristicOptions.FromProfile( unwrapping ).AnyEnabled && OcrHeuristicOptions.FromProfile( Stating( processing, "unwrap", true ) ).Unwrap,
                    "A heuristic setting does not report the toggle that holds it back, or the heuristics read differ" );
                return Task.CompletedTask;

                PrintSettingStatus Status( PrintProfile stated, string key ) => SettingStatus( stated, key, author );

                PrintProfile Stating( PrintProfile profile, string key, object value ) =>
                    PrintProfiles.Set( profile, key, value is bool flag ? Of( flag ) : Of( Convert.ToDecimal( value, CultureInfo.InvariantCulture ) ) );
            } );

        // Issue #443 (errors at the field) and #450 (inspector diagnostics for print-only CSS and filter names): the fields
        // whose text the print reads in parts list exactly what the print reports for the stated value, so a person sees a
        // refused @import, a resource or a name that is no property where they typed it, not only in a print's findings.
        await Test( "The print-only CSS and further property fields list exactly the problems the print reports for their stated values",
            () =>
            {
                var empty = PrintProfiles.Create( "stil", "Stil" );
                var profile = PrintProfiles.Set( PrintProfiles.Set( empty, "extraCss", Of( "@import 'x.css';\np { color: red }\nh1 { background: url(a.png) }" ) ), "otherCss",
                    Of( "margin-left, 1bad, color" ) );

                Check( Status( profile, "extraCss" ).Problems.SequenceEqual( PrintExtraCss.Read( profile ).Problems.Select( problem => problem.Message ) )
                       && Status( profile, "extraCss" ).Problems.SequenceEqual( [ ErrorText.Format( ErrorText.PrintOnlyCssImportRefused, 1 ), ErrorText.Format( ErrorText.PrintOnlyCssResourceRefused, 3, "background" ) ] )
                       && Status( profile, "otherCss" ).Problems.SequenceEqual( [ ErrorText.Format( ErrorText.PrintStylePropertyNameNotValid, "1bad" ) ] )
                       && Status( profile, "otherCss" ).Problems.SequenceEqual( PrintStylePolicy.Read( profile ).UnusablePropertyMessages ),
                    "The CSS fields do not list the print's own problems: " + string.Join( " | ", Status( profile, "extraCss" ).Problems.Concat( Status( profile, "otherCss" ).Problems ) ) );
                Check( Status( empty, "extraCss" ).Problems.IsEmpty && Status( empty, "otherCss" ).Problems.IsEmpty && Status( profile, "gutter" ).Problems.IsEmpty
                       && Status( PrintProfiles.Set( empty, "extraCss", Of( "p { color: red" ) ), "extraCss" ).Problems.SequenceEqual( [ ErrorText.PrintOnlyCssNotClosed ] ),
                    "A field without problems lists some, or CSS that does not close is not reported at its field" );
                return Task.CompletedTask;

                PrintSettingStatus Status( PrintProfile stated, string key ) => SettingStatus( stated, key, PrintAuthorStyle.None );
            } );

        // Issue #443 (bind canonical typed print setting registry, inherited status): the inspector resolves the fields
        // with the CSS a print of the open book uses. The stylesheets come in reading order, each once where it is first
        // linked, with the documents' own style elements; remote links and the styles added for display take no part, and
        // the book's bytes stay as they were.
        await Test( "The book's CSS for print is read from the stylesheets its documents link in reading order, each once, with their style elements, and the book is left unchanged",
            async () =>
            {
                const string package = "<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest>"
                                       + "<item id='a' href='Text/a.xhtml' media-type='application/xhtml+xml'/><item id='b' href='Text/b.xhtml' media-type='application/xhtml+xml'/>"
                                       + "<item id='base' href='Styles/base.css' media-type='text/css'/><item id='late' href='Styles/late.css' media-type='text/css'/></manifest>"
                                       + "<spine><itemref idref='a'/><itemref idref='b'/></spine></package>";
                var bytes = await EpubBytes( "package.opf",
                    new Dictionary<string, string>
                    {
                        [ "package.opf" ] = package,
                        [ "Text/a.xhtml" ] = Document( "<link rel='stylesheet' href='../Styles/base.css'/><link rel='stylesheet' href='https://example.invalid/remote.css'/><style>body { font-size: 14pt }</style>" ),
                        [ "Text/b.xhtml" ] = Document( "<link rel='stylesheet' href='../Styles/base.css'/><link rel='stylesheet' href='../Styles/late.css'/>" ),
                        [ "Styles/base.css" ] = "@page { size: A4 } body { font-size: 12pt; text-align: left }",
                        [ "Styles/late.css" ] = "body { text-align: center }"
                    } );
                var original = bytes.ToArray();
                var book = await Book.LoadBytesAsync( "linked.epub", bytes );
                var resources = book.Resources.Snapshot();
                var read = PrintAuthorStyle.Read( book );
                Check( read.Value( "size" ) == Of( 14m ) && read.Value( "align" ) == Of( "center" ) && read.Value( "paper" ) == Of( "A4" ),
                    "The linked stylesheets and style elements were not read in reading order, each sheet once where it is first linked: "
                    + string.Join( ", ", read.Values.Select( value => value.Key + "=" + value.Value.Value ) ) );
                book.AttachStyles();
                Check( PrintAuthorStyle.Read( book ).Values.Count == read.Values.Count && PrintAuthorStyle.Read( book ).Value( "size" ) == Of( 14m ),
                    "The styles added for display were read as the book's CSS" );
                using var cancelled = new CancellationTokenSource();
                await cancelled.CancelAsync();
                var refused = false;
                try
                {
                    PrintAuthorStyle.Read( book, cancelled.Token );
                }
                catch ( OperationCanceledException )
                {
                    refused = true;
                }

                Check( refused && bytes.SequenceEqual( original ) && book.OriginalContent.SequenceEqual( original ) && ReferenceEquals( book.Resources.Snapshot(), resources ),
                    "Reading the book's CSS was not cancellable, or it changed the book" );
                return;
                static string Document( string head ) => $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Č</title>{head}</head><body><p>Šđ</p></body></html>";
            } );

        // Issue #443 (reset per group and per field; persistence): a field edit, a field, category or group reset and a
        // profile taken into the project are each one step that undo returns exactly, fields a newer file wrote included.
        // Typing a number gives one step, not one per digit, and the history is bounded.
        await Test( "Each print profile change is one undo step that returns exactly the profile before it, successive edits of one field merge, and only the latest steps are kept",
            () =>
            {
                var history = new PrintProfileHistory();
                var newer = PrintProfileFile.Parse( PrintProfileFile.Serialize( PrintProfiles.Set( PrintProfiles.Create( "novel", "Novel" ), "size", Of( 10m ) ) )
                    .Replace( "\"settings\": {", "\"settings\": {\"laterSetting\": \"kept\",", StringComparison.Ordinal ) );
                var typed = PrintProfiles.Set( newer, "gutter", Of( 5m ) );
                var retyped = PrintProfiles.Set( typed, "gutter", Of( 6.5m ) );
                history.Record( newer, typed, "Change Gutter", "gutter" );
                history.Record( typed, retyped, "Change Gutter", "gutter" );
                var reset = PrintProfiles.Reset( retyped, PrintSettingGroup.Typography );
                history.Record( retyped, reset, "Reset Typography" );
                history.Record( reset, reset, "Nothing" );
                Check( history is { UndoCount: 2, NextUndo.Description: "Reset Typography" } && reset.UnknownSettings.ContainsKey( "laterSetting" )
                    && !PrintProfiles.States( reset, "size" ) && PrintProfiles.Value( reset, "gutter" ) == Of( 6.5m ),
                    "The field edits did not merge, the group reset was not one step, or a change that changes nothing was recorded" );
                Check( history.Undo() == retyped && history.Undo() == newer && history.Undo() is null && history.NextRedo is { Description: "Change Gutter" }
                       && history.Redo() == retyped && history.Redo() == reset && history.Redo() is null,
                    "Undo and redo did not return exactly the profiles before and after each step" );
                history.Undo();
                history.Record( retyped, PrintProfiles.Reset( retyped, "gutter" ), "Reset Gutter" );
                Check( history.NextRedo is null && history is { UndoCount: 2, NextUndo: { Description: "Reset Gutter", Before: var before } } && before == retyped,
                    "A new change after an undo kept the redo steps" );
                history.Record( newer, typed, "Change Gutter", "gutter" );
                history.Record( typed, newer, "Change Gutter", "gutter" );
                Check( history is { UndoCount: 2, NextUndo.Description: "Reset Gutter" },
                    "An edit after a reset merged into it, or edits of one field that end where they began left a step" );

                for ( var step = 0; step < PrintProfileHistory.MaximumSteps + 5; step ++ )
                {
                    history.Record( PrintProfiles.Set( newer, "gutter", Of( step / 10m ) ), PrintProfiles.Set( newer, "gutter", Of( ( step + 1 ) / 10m ) ), "Step" );
                }

                Check( history.UndoCount == PrintProfileHistory.MaximumSteps, "The history kept more than its bounded number of steps: " + history.UndoCount );
                history.Clear();
                Check( history.NextUndo is null && history.NextRedo is null && history.Undo() is null, "A cleared history still had steps" );
                return Task.CompletedTask;
            } );
    }
}
