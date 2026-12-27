namespace Vipl.BookProof.App.Tests;

/// <summary>Renders the documented surfaces for review. Each capture runs on its own instance of the checks that own it.</summary>
internal sealed class GuiCaptures
{
    private readonly GuiCaptureReport _report;
    private readonly string? _only;
    private int _passed;
    private int _failed;

    private GuiCaptures( string output, string? only = null ) => ( _report, _only ) = ( new( output ), only );

    /// <summary>Renders the ribbon, its galleries and the definition editors.</summary>
    internal static int RenderRibbon( string output )
    {
        GuiCaptures captures = new( output );
        captures.RibbonSurfaces();
        return captures.Complete();
    }

    /// <summary>
    /// Renders the documented surfaces and every ribbon tab with a manifest and control reports; with <paramref name="only"/>, for a look
    /// at one surface while it is worked on, just the captures whose description holds that text.
    /// </summary>
    internal static int RenderAll( string output, string? only = null )
    {
        GuiCaptures captures = new( output, only );
        captures.RibbonSurfaces();
        captures.Capture<ShellChecks>( "The component catalog renders every shared control in each state and application theme", ( checks, report ) => checks.CaptureComponentCatalog( report ) );
        captures.Capture<ShellChecks>( "Every visible ribbon tab renders at narrow, normal and wide widths in each application theme", ( checks, report ) => checks.CaptureRibbonTabs( report ) );
        captures.Capture<ShellChecks>( "Selected objects expose the Table, Image, Link, Footnote and Source ribbons", ( checks, report ) => checks.CaptureContextRibbons( report ) );
        captures.Capture<ShellChecks>( "Edit and Print compare the desktop zoom target at two window sizes", ( checks, report ) => checks.CaptureDesktopDensity( report ) );
        captures.Capture<ShellChecks>( "Each of the twelve workspaces renders as it opens in each application theme and in a narrow window", ( checks, report ) => checks.CaptureWorkspaces( report ) );
        captures.Capture<ReferenceChecks>( "The reference import preview renders at the documented workspace widths and themes", ( checks, report ) => checks.CaptureReferenceImport( report ) );
        captures.Capture<ReferenceChecks>( "The Add citation dialog renders a composed cluster with its placement choice and preview in each application theme", ( checks, report ) => checks.CaptureCitationInsertion( report ) );
        captures.Capture<ReferenceChecks>( "The Sources pane renders a chosen record with its places, a lost citation and the bibliography in each application theme", ( checks, report ) => checks.CaptureReferenceSources( report ) );
        captures.Capture<NavigationChecks>( "The Structure pane renders the structure of a book below the text in each application theme", ( checks, report ) => checks.CaptureStructure( report ) );
        captures.Capture<ProofingChecks>( "The dictionary renders the articles of a word beside the text in each application theme", ( checks, report ) => checks.CaptureDictionary( report ) );
        captures.Capture<ReferenceChecks>( "The Index pane renders the places of a chosen term beside the text in each application theme", ( checks, report ) => checks.CaptureIndex( report ) );
        captures.Capture<ReferenceChecks>( "The Zotero web API connection dialog renders a refused key in each application theme", ( checks, report ) => checks.CaptureZoteroWebConnection( report ) );
        captures.Capture<ReferenceChecks>( "The source coordinates dialog renders imported, misread and ambiguous scan markers in each application theme", ( checks, report ) => checks.CaptureSourceCoordinates( report ) );
        captures.Capture<ReferenceChecks>( "The reference locators dialog renders a found range and a quotation with its locators in each application theme", ( checks, report ) => checks.CaptureReferenceLocators( report ) );
        captures.Capture<ReferenceChecks>( "Inline reference labels render beside the Code line and in the Design margin in each application theme", ( checks, report ) => checks.CaptureReferenceInlineMarkers( report ) );
        captures.Capture<ReferenceChecks>( "The edition comparison dialog renders A19 matched across the A and B editions in each application theme", ( checks, report ) => checks.CaptureEditionComparison( report ) );
        captures.Capture<PrintChecks>( "The print inspector's page setup with its paper and device pickers renders in each application theme", ( checks, report ) => checks.CapturePrintPageSetup( report ) );
        captures.Capture<PrintChecks>( "The print preview renders two typeset columns in each application theme and width", ( checks, report ) => checks.CapturePrintColumns( report ) );
        captures.Capture<PrintChecks>( "The print inspector's margin presets and editable edges render beside the page they set in each application theme", ( checks, report ) => checks.CapturePrintMargins( report ) );
        captures.Capture<PrintChecks>( "The ribbon's margin presets render with their sketches and exact edges in each application theme and in a narrow window", ( checks, report ) => checks.CapturePrintMarginGallery( report ) );
        captures.Capture<PrintChecks>( "The ribbon's size menu and the paper catalog render in each application theme and in a narrow window", ( checks, report ) => checks.CapturePrintPaper( report ) );
        captures.Capture<PreparationChecks>( "The text transform rule editor renders a dry run with a rejected change and its compare in each application theme", ( checks, report ) => checks.CaptureTransformRules( report ) );
        captures.Capture<PreparationChecks>( "The text normalization review renders a Cyrillic to Latin preview with a rejected word and its compare in each application theme", ( checks, report ) => checks.CaptureTextNormalization( report ) );
        captures.Capture<PreparationChecks>( "The OCR heuristics review renders a preview of four rules with a rejected join and a compared heading in each application theme", ( checks, report ) => checks.CaptureOcrHeuristics( report ) );
        captures.Capture<PreparationChecks>( "The structure detection review renders a preview of anchored matches with a page break shown in its source in each application theme", ( checks, report ) => checks.CaptureStructureReview( report ) );
        captures.Capture<PrintChecks>( "The print inspector's profile findings with a refused value selected render in each application theme", ( checks, report ) => checks.CapturePrintProfileFindings( report ) );
        captures.Capture<PrintChecks>( "The print inspector's paragraph fields with their computed line height and spacing render in each application theme", ( checks, report ) => checks.CapturePrintParagraphPreview( report ) );
        captures.Capture<PrintChecks>( "The print inspector's paragraph spacing fields with the blank line's computed effect render in each application theme", ( checks, report ) => checks.CapturePrintSpacingPreview( report ) );
        captures.Capture<PrintChecks>( "The print inspector's font fields with a stated family that is not installed render in each application theme", ( checks, report ) => checks.CapturePrintFontFamilies( report ) );
        captures.Capture<PrintChecks>( "The print inspector's cover fields with a replacement cover and its preview render in each application theme", ( checks, report ) => checks.CapturePrintCoverPreview( report ) );
        captures.Capture<PrintChecks>( "The print inspector's running matter page map with a statement it leaves out renders in each application theme", ( checks, report ) => checks.CapturePrintPageMap( report ) );
        captures.Capture<PrintChecks>( "The print inspector's footnote fields with collected notes under a localized heading render in each application theme", ( checks, report ) => checks.CapturePrintCollectedNotes( report ) );
        captures.Capture<PrintChecks>( "The print sheet view with pages set to fit their sheet states their scale beside the inspector's field in each application theme", ( checks, report ) => checks.CapturePrintFittedSheets( report ) );
        captures.Capture<PrintChecks>( "Before and after renders the print of the Original beside the print of the Revision in each application theme and width", ( checks, report ) => checks.CapturePrintComparison( report ) );
        captures.Capture<PrintChecks>( "What preparing a print changed is listed below its pages and in its dialog in each application theme and width", ( checks, report ) => checks.CapturePrintChanges( report ) );
        captures.Capture<PrintChecks>( "The facing pages of a right-to-left book render beside its binding edge in each application theme", ( checks, report ) => checks.CapturePrintRightToLeft( report ) );
        captures.Capture<PrintChecks>( "The print preview marks the pages outside the output range beside the inspector's fields for it in each application theme", ( checks, report ) => checks.CapturePrintOutputRange( report ) );
        captures.Capture<ProofingChecks>( "The proofing findings panel with statuses and suggestion choices renders in each application theme", ( checks, report ) => checks.CaptureProofingFindings( report ) );
        captures.Capture<ProofingChecks>( "The shared Problems table renders accessibility and validation rows across themes and widths", ( checks, report ) => checks.CaptureAccessibilityProblems( report ) );
        captures.Capture<ReferenceChecks>( "The citation style dialog with a note style preview and its findings renders in each application theme", ( checks, report ) => checks.CaptureCitationStyle( report ) );
        captures.Capture<ReferenceChecks>( "The bibliography dialog with its heading, cited entries and findings renders in each application theme", ( checks, report ) => checks.CaptureBibliography( report ) );
        captures.Capture<ReferenceChecks>( "The bibliography settings dialog with its preview and the style's citation format renders in each application theme", ( checks, report ) => checks.CaptureBibliographySettings( report ) );
        captures.Capture<ReferenceChecks>( "The citation refresh preview with its changes, kept linked text and findings renders in each application theme", ( checks, report ) => checks.CaptureCitationRefresh( report ) );
        captures.Capture<StyleChecks>( "The Classes pane with a class of every origin beside the text renders in each application theme", ( checks, report ) => checks.CaptureStyleInventory( report ) );
        captures.Capture<ReadingChecks>( "Ink over the text and in the margin beside the list of marks, the ink settings and the clean screen render in each application theme", ( checks, report ) => checks.CaptureReadingInk( report ) );
        captures.Capture<ReadingChecks>( "Contents with levels beside the text, in the picker of the Reading ribbon and on the clean screen render in each application theme", ( checks, report ) => checks.CaptureReadingContents( report ) );
        return captures.Complete();
    }

    private void RibbonSurfaces() => Capture<ShellChecks>( "The live StudioWindow renders the ribbon, galleries, appearance and definition editors", ( checks, report ) => checks.CaptureRibbonSurfaces( report ) );

    private void Capture<TChecks>( string description, Action<TChecks, GuiCaptureReport> render ) where TChecks : GuiSuite, new()
    {
        if ( _only is not null && !description.Contains( _only, StringComparison.OrdinalIgnoreCase ) )
            return;

        try
        {
            using ( TChecks checks = new() )
            {
                render( checks, _report );
            }
            _passed ++;
            Console.WriteLine( "PASS " + description );
        }
        catch ( Exception error )
        {
            _failed ++;
            Console.WriteLine( "FAIL " + description + ": " + error );
        }
    }

    private int Complete()
    {
        _report.Save();
        if ( _passed + _failed == 0 )
        {
            Console.WriteLine( "No capture is described with: " + _only );
        }

        return _failed == 0 && _passed > 0 ? 0 : 1;
    }
}
