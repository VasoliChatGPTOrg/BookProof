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
    // drawn as empty boxes is not shown. Every character of every language file is therefore drawn by a font that the interface
    // font of its language names: a carried one, or for Chinese, Japanese and Korean the interface font of the system. A font that
    // the system happens to offer for a character does not count, because another device lacks it.
    [ AvaloniaFact( DisplayName = "A font of the interface draws every character of every interface language" ) ]
    public void InterfaceFontsDrawEveryLanguage() => WithInterfaceLanguageRestored( () =>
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
                .Where( rune => !DrawnByInterfaceFont( family, rune, SystemFirst.Contains( locale.Script ) ) )
                .Select( rune => $"U+{rune.Value:X4}" )
                .ToArray();
            if ( missing.Length > 0 )
            {
                undrawn.Add( $"{locale.Tag}: {string.Join( ' ', missing )}" );
            }
        }
        Assert.True( undrawn.Count == 0, string.Join( '\n', undrawn ) );
    } );

    // #521, "Avoid clipping, overlapping or inaccessible controls in long translations": the Inspector's label for the tag of a
    // paragraph ran under its choice in Tamil, Ancient Greek, Pali, Avestan and Old Church Slavonic, and long labels left the value
    // beside them no room at all in Modern Greek, Armenian and Old Church Slavonic. The caption of the button for paragraph
    // formatting was cut in Portuguese, Turkish and Ecclesiastical Latin, and long single words broke before their last letter in Pali.
    // #709, "unclipped localized labels": a text beside a label is whole too, where a quarter of the row was enough before, and so is a
    // computed font size with decimals. An editor, which offers the rest itself, still has at least that quarter.
    [ AvaloniaTheory( DisplayName = "The Inspector shows a long label and the value or editor beside it without one covering the other" ) ]
    [ InlineData( "Tamil", "ta" ) ]
    [ InlineData( "Avestan", "ae" ) ]
    [ InlineData( "Modern Greek", "el" ) ]
    [ InlineData( "Old Church Slavonic", "cu" ) ]
    [ InlineData( "Portuguese", "pt" ) ]
    [ InlineData( "Pali", "pi" ) ]
    public void InspectorWrapsLongLabels( string language, string culture ) => WithInterfaceLanguageRestored( () =>
    {
        var ( studio, _ ) = StudioWithRevisionDraft();
        var translated = ChooseLanguage( studio, language );
        Dispatcher.UIThread.RunJobs();
        translated.UpdateLayout();
        Assert.True( Find<ComboBox>( translated, "StudioParagraphTagChoice" ).IsEffectivelyVisible );
        var rows = translated.GetVisualDescendants().OfType<Grid>().Where( row => row.IsEffectivelyVisible && row.Classes.Contains( StudioClasses.InspectorField ) ).ToArray();
        Assert.NotEmpty( rows );
        // The width in a window of 1440 by 960, and the value of a paragraph that states none of the properties, which is the
        // longest one that the rows show in most languages.
        var fields = rows[ 0 ].FindAncestorOfType<StackPanel>()!;
        fields.Width = 178;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( culture );
        foreach ( var value in rows.Select( row => row.Children[ 1 ] ).OfType<TextBlock>() )
        {
            value.Text = ControlsText.Inherited;
        }

        translated.UpdateLayout();
        Assert.All( rows,
            row => Assert.All( row.Children,
                part => Assert.True( part.Bounds.Width > 0 && part.Bounds is { X: >= 0 } bounds && bounds.Right <= row.Bounds.Width + 1 ) ) );
        Assert.All( rows,
            row => Assert.True( row.Children[ 1 ].Bounds.Width >= Math.Min( WholeWidth( row.Children[ 1 ] ), row.Children[ 1 ] is TextBlock ? row.Bounds.Width : row.Bounds.Width / 4 ),
                AutomationProperties.GetName( row.Children[ 1 ] ) ) );
        var size = Find<ComboBox>( translated, "StudioInspectorFontSize" );
        size.ItemsSource = new[] { "10.6667px" };
        size.SelectedIndex = 0;
        translated.UpdateLayout();
        Assert.All( size.GetVisualDescendants().OfType<TextBlock>(), text => Assert.DoesNotContain( text.TextLayout.TextLines, line => line.HasCollapsed ) );
        Assert.All( rows.Select( row => row.Children[ 0 ] ).OfType<TextBlock>().Where( label => !label.Text!.Contains( ' ' ) ),
            label => Assert.True( label.TextLayout.TextLines.Count is 1, label.Text ) );
        var captions = fields.Children
            .OfType<Button>()
            .SelectMany( button => button.GetVisualDescendants().OfType<TextBlock>().Select( caption => ( Button: button, Caption: caption ) ) )
            .Where( item => item.Caption.IsEffectivelyVisible && item.Caption.Text is { Length: > 0 } )
            .ToArray();
        Assert.NotEmpty( captions );
        Assert.All( captions,
            item => Assert.True( item.Caption.TranslatePoint( new( item.Caption.TextLayout.Width, 0 ), item.Button )!.Value.X <= item.Button.Bounds.Width,
                item.Caption.Text ) );
        Assert.Empty( GuiCaptureReport.Faults( translated ) );
        translated.CloseTestSession();
        return;

        static double WholeWidth( Control control )
        {
            control.Measure( Size.Infinity );
            return control.DesiredSize.Width;
        }
    } );

    // #709, "unclipped localized labels", and #521: the field for the style of a paragraph is narrow and cut "Основной текст", and the settings of the printer cut their value
    // in English too. The list of the choice shows it whole, and the pointer over the field should do as well.
    [ AvaloniaFact( DisplayName = "The pointer over a choice that cuts its value shows the whole value" ) ]
    public void CutChoiceShowsItsValue()
    {
        var ( studio, _ ) = StudioWithRevisionDraft();
        var choice = Find<ComboBox>( studio, "StudioInspectorFontFamily" );
        choice.BringIntoView();
        Assert.Null( TipFor( "short" ) );
        const string family = "A family of fonts whose name is much longer than the field";
        Assert.Equal( family, TipFor( family ) );
        Assert.Null( TipFor( "short" ) );

        ToolTip.SetTip( choice, "help" );
        Assert.Equal( "help", TipFor( family ) );
        studio.CloseTestSession();
        return;

        string? TipFor( string value )
        {
            choice.ItemsSource = new[] { value };
            choice.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            studio.MouseMove( default );
            studio.MouseMove( choice.TranslatePoint( choice.Bounds.WithX( 0 ).WithY( 0 ).Center, studio )!.Value );
            return ToolTip.GetTip( choice )?.ToString();
        }
    }

    // #521, "Treat translation quality as functional correctness", and "inaccessible controls in long translations": a group of the
    // ribbon has only its caption as a name, and a collapsed one is a button with it. Two groups of one tab that share a caption
    // cannot be told apart, by a reader or by a screen reader.
    [ AvaloniaFact( DisplayName = "No ribbon tab names two of its groups alike in any interface language" ) ]
    public void RibbonGroupsHaveOwnNames() => WithInterfaceLanguageRestored( () =>
    {
        using var runtime = StudioRuntime.Create();
        List<string> alike = [];
        foreach ( var locale in InterfaceLanguageSetting.Available )
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( locale.Catalog );
            var tabs = runtime.Ribbons.Pages
                .Select( page => ( page.Tab, page.Title ) )
                .Concat( runtime.Ribbons.ContextTabs.Select( tab => ( tab.Tab, tab.Title ) ) )
                .ToArray();
            alike.AddRange( Repeated( tabs.Select( tab => tab.Title() ) ).Select( title => $"{locale.Tag}: tab {title}" ) );
            alike.AddRange( tabs.SelectMany( tab => Repeated( runtime.Ribbons.Sections( tab.Tab ).Select( section => section.Create().Caption ) ),
                ( tab, caption ) => $"{locale.Tag}: {tab.Tab}, {caption}" ) );
        }
        Assert.True( alike.Count == 0, string.Join( '\n', alike ) );
        return;

        static IEnumerable<string> Repeated( IEnumerable<string> names ) => names.GroupBy( name => name, StringComparer.Ordinal )
            .Where( group => group.Skip( 1 ).Any() )
            .Select( group => group.Key );
    } );

    /// <summary>
    /// Whether a text presenter finds the character in the first font of the family or, as it does for the rest, in a font that
    /// the family leads to: one it names, or another of the carried collection that the search of a named one goes through.
    /// </summary>
    private static bool DrawnByInterfaceFont( FontFamily family, Rune rune, bool systemFirst )
    {
        if ( FontManager.Current.TryGetGlyphTypeface( new( family ), out var first ) && first.CharacterToGlyphMap.ContainsGlyph( rune.Value ) )
            return true;
        return FontManager.Current.TryMatchCharacter( rune.Value, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal, family, null, out var match )
            && FontManager.Current.TryGetGlyphTypeface( match, out var face )
            && face.CharacterToGlyphMap.ContainsGlyph( rune.Value )
            && ( systemFirst || family.FamilyNames.Contains( face.FamilyName ) || face.FamilyName.StartsWith( CarriedFamilyPrefix, StringComparison.Ordinal ) );
    }

    /// <summary>
    /// The scripts whose interface font is the one of the system where it has one. A system that has it also finds the signs that
    /// font lacks, so any font counts here; that the carried file draws them on a system without one is not checked on this machine.
    /// </summary>
    private static readonly InterfaceScript[] SystemFirst =
        [ InterfaceScript.Korean, InterfaceScript.Japanese, InterfaceScript.SimplifiedChinese, InterfaceScript.TraditionalChinese ];

    /// <summary>The family names of the carried interface fonts begin so; this container installs no font of that name.</summary>
    private const string CarriedFamilyPrefix = "Noto S";

    /// <summary>The text of an entry in the file of a language.</summary>
    private static string LanguageEntry( string catalog, string entry )
    {
        using StreamReader reader = new( Path.Combine( RepositoryRoot, "languages", catalog + InterfaceLanguageText.Extension ) );
        return InterfaceLanguageText.Read( reader ).Single( line => line.Key == entry ).Value;
    }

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
            // #521, owner decision of 2026-12-23 (all 73 languages): Biblical Hebrew has text now, so its own name is found too.
            ( "עבר", "עברית, Modern Hebrew | עברית מקראית, Biblical Hebrew" ),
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
        // #521, owner decision of 2026-12-23: Vulgar Latin has its own text now (languages/la-VULGAR.txt), which replaces the pseudo
        // text this check compared with before. The caption is that entry, and no other Latin and no English one.
        const string caption = "EditWorkspaceText." + nameof( EditWorkspaceText.Home );
        Assert.Equal( LanguageEntry( "la-VULGAR", caption ), HomeCaption( translated ) );
        Assert.DoesNotContain( HomeCaption( translated ),
            new[] { "la-CLASSIC", "la-ECCLES", "la-NEOLATIN" }.Select( latin => LanguageEntry( latin, caption ) )
            .Append( EditWorkspaceText.Resources.GetString( nameof( EditWorkspaceText.Home ), CultureInfo.InvariantCulture ) ) );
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
