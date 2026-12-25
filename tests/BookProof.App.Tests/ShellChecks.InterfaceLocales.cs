using System.Collections;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Automation;
using Avalonia.Media;
using Vipl.BookProof.Modules;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    /// <summary>Opens the language selector of a workspace as its command does.</summary>
    private static ( Window Dialog, ListBox Languages, TextBox Search, Task Command ) OpenLanguageSelector( StudioWindow studio )
    {
        var ( dialog, command ) = OpenViewDialog<InterfaceLanguageDialog>( studio, "interface-language" );
        return ( dialog, Find<ListBox>( dialog, "InterfaceLanguages" ), Find<TextBox>( dialog, "InterfaceLanguageSearch" ), command );
    }

    /// <summary>The caption of the first ribbon page, which the interface language gives.</summary>
    private static string HomeCaption( StudioWindow studio ) => ( string ) studio.Ribbon.Items.OfType<TabItem>().Single( item => item.Tag is StudioRibbonTab.Home ).Header!;

    private static string[] ListedLanguages( ListBox list ) =>
        [ .. list.Items.OfType<ListBoxItem>().Select( item => AutomationProperties.GetName( item )! ) ];

    /// <summary>Finds a language in the selector by what a reader types, applies the first match and returns the window that took over.</summary>
    private static StudioWindow ChooseLanguage( StudioWindow studio, string search )
    {
        var ( dialog, languages, field, command ) = OpenLanguageSelector( studio );
        field.Text = search;
        Dispatcher.UIThread.RunJobs();
        Assert.Single( languages.Items );
        Find<Button>( dialog, "InterfaceLanguageApply" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( command );
        Assert.True( studio.Successor is not null, "The chosen language did not take over the workspace: " + studio.GlobalStatus.Text );
        Pump( studio.Successor!.AdoptionTask );
        return studio.Successor;
    }

    // #521, docs/design/localization.md "Fonts of the interface": the application carries a font for every script, so no language
    // depends on the fonts of the device. Owner, 2026-12-25: everything that has text must be translated; a translation that is
    // drawn as empty boxes is not shown. Every character of every language file is therefore drawn by a carried font.
    [ AvaloniaFact( DisplayName = "A carried font draws every character of every interface language" ) ]
    public void CarriedFontsDrawEveryLanguage() => WithInterfaceLanguageRestored( () =>
    {
        List<string> undrawn = [];
        foreach ( var file in Directory.EnumerateFiles( Path.Combine( RepositoryRoot, "languages" ), "*" + InterfaceLanguageText.Extension ).Order( StringComparer.Ordinal ) )
        {
            var locale = InterfaceLocales.All.Single( locale => locale.Catalog == Path.GetFileNameWithoutExtension( file ) );
            InterfacePresentation.Apply( Application.Current!, locale );
            Assert.True( InterfaceFonts.IsReady( locale ), locale.Tag );
            var family = InterfaceFonts.Family( locale.Script );
            using StreamReader reader = new( file );
            var missing = InterfaceLanguageText.Read( reader )
                .Select( entry => entry.Value )
                .Append( locale.Name )
                .SelectMany( text => text.EnumerateRunes() )
                .Where( rune => !rune.IsAscii && !Rune.IsWhiteSpace( rune ) && !Rune.IsControl( rune ) && Rune.GetUnicodeCategory( rune ) is not UnicodeCategory.Format )
                .Distinct()
                .Where( rune => !DrawnByCarriedFont( family, rune ) )
                .Select( rune => $"U+{rune.Value:X4}" )
                .ToArray();
            if ( missing.Length > 0 )
            {
                undrawn.Add( $"{locale.Tag}: {string.Join( ' ', missing )}" );
            }
        }
        Assert.True( undrawn.Count == 0, string.Join( '\n', undrawn ) );
    } );

    private static bool DrawnByCarriedFont( FontFamily family, Rune rune ) =>
        FontManager.Current.TryMatchCharacter( rune.Value, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal, family, null, out var match )
        && FontManager.Current.TryGetGlyphTypeface( match, out var face )
        && face.CharacterToGlyphMap.ContainsGlyph( rune.Value )
        && CarriedFamilyPrefixes.Any( prefix => face.FamilyName.StartsWith( prefix, StringComparison.Ordinal ) );

    /// <summary>The families of the fonts that the application carries for its interface.</summary>
    private static readonly string[] CarriedFamilyPrefixes = [ "Inter", "Noto ", "DejaVu Sans Mono" ];

    // #521: "Include searchable autonyms and script labels in the selector"; only complete languages are offered, and an
    // alias says that it is not a translation and appears only with its target.
    [ AvaloniaFact( DisplayName = "The language selector offers only languages with text, finds them by their own and English names and marks the Italian alias" ) ]
    public void LanguageSelectorOffersLanguagesWithText()
    {
        var studio = OpenStudio();
        var ( dialog, languages, search, command ) = OpenLanguageSelector( studio );
        // The check counts what this build ships, so that it holds while translations arrive.
        var available = InterfaceLanguageSetting.Available;
        var all = ListedLanguages( languages );
        var alias = "Italiano, " + ControlsText.Format( ShellText.InterfaceLanguageAliasNote, "Italian", "Latina vulgaris" );
        Assert.StartsWith( "System (", all[ 0 ], StringComparison.Ordinal );
        Assert.Equal( available.Select( locale => $"{locale.Name}, {locale.EnglishName}" ).Append( alias ).Order( StringComparer.Ordinal ),
            all.Skip( 1 ).Order( StringComparer.Ordinal ) );
        foreach ( var ( text, expected ) in new[]
        {
            ( "ЋИРИЛИЦА", "Српски (ћирилица), Serbian (Cyrillic)" ),
            ( "serbian (l", "Srpski (latinica), Serbian (Latin)" ),
            ( "עבר", "עברית, Modern Hebrew" ),
            ( "modern hebrew", "עברית, Modern Hebrew" ),
            ( "italian", alias ),
            ( "no such language", "" )
        } )
        {
            search.Text = text;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal( expected, string.Join( " | ", ListedLanguages( languages ) ) );
            Assert.Equal( expected.Length > 0, Find<Button>( dialog, "InterfaceLanguageApply" ).IsEnabled );
        }
        dialog.Close();
        Pump( command );
        Assert.Null( studio.Successor );
        studio.CloseTestSession();
    }

    // #521: "English fallback remains available for unsupported/corrupt locales". The build refuses a partial catalog; should one
    // reach a reader all the same, each missing entry shows its English text and no entry shows its key.
    [ AvaloniaFact( DisplayName = "A partial catalog falls back to English entry by entry and never shows a key" ) ]
    public void PartialCatalogFallsBackPerEntry()
    {
        var partial = CultureInfo.GetCultureInfo( PseudoLanguage.Partial );
        var catalogs = FullStudioModules.Modules.OfType<ILocalizedModule>().Select( module => module.Texts ).Append( UiText.Resources ).Append( ControlsText.Resources );
        foreach ( var catalog in catalogs )
        {
            var translated = catalog.GetResourceSet( partial, true, false )!;
            var ( kept, fallbacks ) = ( 0, 0 );
            foreach ( DictionaryEntry entry in catalog.GetResourceSet( CultureInfo.InvariantCulture, true, false )! )
            {
                var ( key, english ) = ( ( string ) entry.Key, ( string ) entry.Value! );
                var own = translated.GetString( key );
                Assert.Equal( own ?? english, catalog.GetString( key, partial ) );
                kept += own is null ? 0 : 1;
                fallbacks += own is null ? 1 : 0;
            }
            Assert.True( kept > 0 && fallbacks >= kept - 1, $"{catalog.BaseName}: {kept} of its own, {fallbacks} from English" );
        }
        Assert.DoesNotContain( InterfaceLanguageSetting.Available, locale => locale.Catalog == PseudoLanguage.Partial );
    }

    // #521: "Mirror layout where semantically appropriate; do not blindly mirror document content ... or editing panes", and
    // #212: the change is immediate and keeps the session, the draft and the selection.
    [ AvaloniaFact( DisplayName = "A right-to-left interface mirrors the workspace at once and leaves the book, its source and the draft as they were" ) ]
    public void RightToLeftInterfaceMirrorsWorkspace() => WithInterfaceLanguageRestored( () =>
    {
        var ( studio, buffer ) = StudioWithRevisionDraft();
        var ( session, state, draft ) = ( studio.Session, studio.State, buffer.Draft );
        var translated = ChooseLanguage( studio, "Modern Hebrew" );
        Assert.True( translated.FlowDirection == FlowDirection.RightToLeft && ReferenceEquals( translated.Session, session ) && ReferenceEquals( translated.State, state )
            && buffer.Draft == draft && buffer.Modified );
        Pump( translated.LoadBookAsync( BookSide.Original, Sample( "original.html" ) ) );
        foreach ( var mode in new[] { "edit", "compare" } )
        {
            Execute( translated, "mode-" + mode, "view-split" );
            Dispatcher.UIThread.RunJobs();
            var surfaces = translated.GetVisualDescendants().OfType<Control>().Where( control => control is TextEditor or DocumentFlowPanel or SourceOverview ).ToArray();
            Assert.NotEmpty( surfaces );
            Assert.All( surfaces, surface => Assert.Equal( FlowDirection.LeftToRight, surface.FlowDirection ) );
            Assert.Equal( FlowDirection.RightToLeft, translated.Ribbon.FlowDirection );
            LanguageCaptures.Add( translated, "rtl-" + mode );
        }
        foreach ( var ( icon, direction ) in new[]
        {
            ( "undo", FlowDirection.RightToLeft ), ( "bold", FlowDirection.LeftToRight ), ( "align-left", FlowDirection.LeftToRight )
        } )
        {
            var glyph = StudioControls.Glyph( icon );
            var host = new Decorator
            {
                FlowDirection = FlowDirection.RightToLeft,
                Child = glyph
            };
            Assert.True( glyph.FlowDirection == direction && host.Child == glyph, icon );
        }
        var ( dialog, languages, _, command ) = OpenLanguageSelector( translated );
        Assert.True( dialog.FlowDirection == FlowDirection.RightToLeft && ListedLanguages( languages )[ languages.SelectedIndex ].StartsWith( "עברית", StringComparison.Ordinal ) );
        LanguageCaptures.Add( dialog, "rtl-languages" );
        dialog.Close();
        Pump( command );
        translated.CloseTestSession();
    } );

    /// <summary>What a reader sees of the book, its source and its scan, and where: drawn pixels, text, selection and scroll offsets.</summary>
    private static string[] ShownEvidence( StudioWindow studio )
    {
        Pump( studio.WhenIdleAsync() );
        // A blinking caret and the application's own caption of a chapter boundary are no part of the page.
        Find<Button>( studio, "StudioApplicationMenu" ).Focus();
        foreach ( var caption in studio.GetVisualDescendants().OfType<TextBlock>().Where( text => text.Classes.Contains( StudioClasses.DesignResourceBoundary ) ) )
        {
            caption.Opacity = 0;
        }
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        return
        [
            .. studio.GetVisualDescendants().OfType<Control>()
                .Where( control => control.IsEffectivelyVisible )
                .Select( control => control switch
            {
                TextEditor code => $"code {code.SelectionStart} {code.SelectionLength} {code.CaretOffset} {code.VerticalOffset} {code.HorizontalOffset} {code.Text}",
                DocumentFlowPanel flow => "page " + Drawn( flow ) + " at " + flow.FindAncestorOfType<ScrollViewer>()!.Offset,
                PdfReferenceImage scan => "scan " + Drawn( scan ) + " at " + scan.FindAncestorOfType<ScrollViewer>()!.Offset,
                _ => ""
            } )
                .Where( shown => shown.Length > 0 ).Order( StringComparer.Ordinal )
        ];

        static string Drawn( Control surface ) => surface.Bounds.Size + " " + Convert.ToHexString( SHA256.HashData( RenderPixels( surface, 1, out _ ) ) );
    }

    // #521: "without ... changing ... selection, draft content, reading position or workspace state" and "do not blindly mirror
    // document content ... or editing panes": the page, the source and the scan look the same and stand at the same place.
    [ AvaloniaFact( DisplayName = "Switching to a right-to-left interface changes neither the page, the source, the scan nor the reading place" ) ]
    public void RightToLeftInterfaceKeepsPageSourceAndScan() => WithInterfaceLanguageRestored( () =>
    {
        var studio = StartupDemo();
        Execute( studio, "three-way", "view-split" );
        var code = studio.GetVisualDescendants().OfType<TextEditor>().Last( editor => editor.IsEffectivelyVisible );
        code.Select( 40, 25 );
        code.ScrollToVerticalOffset( 30 );
        var before = ShownEvidence( studio );
        Assert.All( new[] { "code ", "page ", "scan " }, surface => Assert.Contains( before, shown => shown.StartsWith( surface, StringComparison.Ordinal ) ) );
        var page = studio.State.PdfView.Page;
        var translated = ChooseLanguage( studio, "Modern Hebrew" );
        Assert.Equal( before, ShownEvidence( translated ) );
        Assert.Equal( page, translated.State.PdfView.Page );
        LanguageCaptures.Add( translated, "rtl-three-way" );
        translated.CloseTestSession();
    } );

    // #521: Italian "immediately switch[es] the complete UI to Vulgar Latin and resolve[s]/persist[s] the effective locale as
    // Vulgar Latin", "including after restart", "never Classical, Ecclesiastical, Neo-Latin or English, and does not change
    // the book's language".
    [ AvaloniaFact( DisplayName = "Choosing Italian shows and saves Vulgar Latin, also after a restart, and leaves the book's language and bytes" ) ]
    public void ItalianIsVulgarLatin() => WithInterfaceLanguageRestored( () =>
    {
        var ( studio, _ ) = StudioWithRevisionDraft();
        var ( path, bytes ) = ( studio.UiLanguage.SettingsPath, Snapshot( studio.Session.Project.After! ) );
        var translated = ChooseLanguage( studio, "Italiano" );
        var english = EditWorkspaceText.Resources.GetString( nameof( EditWorkspaceText.Home ), CultureInfo.InvariantCulture )!;
        Assert.Equal( PseudoLanguage.Translate( english, "la-VULGAR" ), HomeCaption( translated ) );
        Assert.Equal( "\"la-x-vulgar\"", File.ReadAllText( path ) );
        Assert.True( Preserved( translated.Session.Project.After!, bytes ), "The interface language changed the book" );
        Execute( translated, "mode-edit" );
        LanguageCaptures.Add( translated, "long-edit" );

        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "en" );
        InterfaceLanguageSetting restarted = new( path );
        restarted.Apply();
        Assert.True( restarted.ShownLocale.Tag == PseudoLanguage.AliasTarget && CultureInfo.CurrentUICulture.Name == "la-VULGAR" );
        translated.CloseTestSession();
    } );
}

/// <summary>Pictures of the interface in a pseudo-language, for a person to look at, when a capture folder is given.</summary>
internal static class LanguageCaptures
{
    internal static void Add( TopLevel surface, string name )
    {
        if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is not { Length: > 0 } output )
            return;
        GuiCaptureReport report = new( Path.Combine( output, "languages", name ) );
        report.Add( surface, name, "language", "light" );
        report.Save();
    }
}
