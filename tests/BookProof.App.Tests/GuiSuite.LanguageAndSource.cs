using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Folding;
using TextEditor = AvaloniaEdit.TextEditor;
using Vipl.BookProof.DocumentSurfaces;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Navigation.Localization;
using Vipl.BookProof.Review.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // #667. Refresh the active editor before checking language-specific folds and indentation preferences.
    private static SourceEditorFeatures RefreshSourceFeatures( StudioWindow studio, TextEditor editor )
    {
        var features = studio.CodeView.Tools[ editor ].Features;
        Pump( features.UpdateNow() );
        Check( features.HasCurrentAnalysis );
        return features;
    }

    // #649: host the same dialog in the shared view adapter and retain the original interaction and layout checks.
    private ( StudioWindow Studio, TextEditor Editor ) OpenRevisionNavigationCode()
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "view-code" );
        return ( studio, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] );
    }

    /// <summary>Confirms the language dialog and returns the setting it closed with.</summary>
    private static LanguageSetting? AppliedLanguage( Window dialog, Task<LanguageSetting?> result )
    {
        Find<Button>( dialog, "LanguageApply" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( result );
        return result.GetAwaiter().GetResult();
    }

    private void LanguageAndSource()
    {
        // #654, #677 and #646. Full Studio places formatting actions between paste and Code completion.
        Test( "Code context menu orders history, copy, navigation, folding and transforms and runs commands on the activated surface",
            () =>
        {
            var editor = new TextEditor
            {
                Text = "a { color: red; }"
            };
            var executed = new List<string>();
            var activations = 0;

            var menu = SourceContextMenu.Create( editor, SourceGrammar.Css, History, () => activations ++, _ => null, RecordExecution, SourceFormattingMenu.Entries( UiText.Lookup ) );
            var items = menu.Items.OfType<MenuItem>().ToArray();
            Check( items[ 0 ].Header as string == "Undo" && items[ 1 ].Header as string == SourceEditingText.CopySelectedSource && items[ 2 ].Header as string == SourceEditingText.SelectResourceSource );
            items.Single( item => item.Header as string == SourceEditingText.SourceMatchCssBracketMenu ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            Check( executed.SequenceEqual( [ "source-match-bracket" ] ) && activations == 1 );
            var paste = Array.FindIndex( items, item => item.Header as string == ControlsText.PasteWithOptions );
            Check( paste >= 0 && items[ paste + 1 ].Header as string == FormattingText.ClearInlineFormatting &&
                items[ paste + 6 ].Header as string == FormattingText.InsertSoftHyphen && items[ paste + 7 ].Header as string == SourceEditingText.SourceCompleteXhtmlMenu );
            var folding = items.Single( item => item.Header as string == SourceEditingText.Folding );
            Check( folding.Items.OfType<MenuItem>().Count() == 3 && items.Any( item => item.Header as string == SourceEditingText.SourceRenameMenu ) && items.All( item => item.Header as string != SourceEditingText.GoToMatchingXMLTag ) );
            return;

            void History( ContextMenu history ) => history.Items.Add( new MenuItem
            {
                Header = "Undo"
            } );

            void RecordExecution( string id ) => executed.Add( id );
        } );
        // Issue #176 (EDIT-14): document and element language take BCP 47 tags without changing the whole book; this
        // protects a Code element target, a reverse Unicode selection, unrelated invalid drafts and the shared Undo
        // step.
        Test( "Language editing targets a Code element preserves reverse Unicode selection and unrelated invalid drafts with shared Undo",
            () =>
        {
            var studio = OpenStudio();
            var original = NavigationBook();
            var book = NavigationBook();
            var bytes = Snapshot( original );
            var package = book.Resources[ book.PackagePath! ].ToArray();
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            Execute( studio, "view-code" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en' xml:lang='en'><head/><body><p id='p'><span id='s'>word 😀 text</span><a href='#s'>back</a></p></body></html>";
            editor.Text = source;
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var other = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( other, "<html><broken>" );
            var pending = other.Draft;
            var start = source.IndexOf( "😀", StringComparison.Ordinal );
            editor.TextArea.Selection = Selection.Create( editor.TextArea, start + 2, start );
            editor.CaretOffset = start;
            editor.TextArea.Focus();
            var culture = CultureInfo.CurrentUICulture;
            studio.DialogAnswers.Language = target =>
                    {
                        Check( target is { Name: "span", Id: "s", InheritedLanguage: "en", Document: false } );
                        return Task.FromResult<LanguageSetting?>( new( LanguageMode.Tag, "SR-latn" ) );
                    };
            Execute( studio, "element-language" );
            var changed = source.Replace( "<span id='s'>", "<span id='s' lang=\"sr-Latn\" xml:lang=\"sr-Latn\">" );
            Check( buffer.Draft == changed && editor.SelectedText == "😀" && editor.CaretOffset == editor.SelectionStart && other.Draft == pending && other.Error is not null, "Language edit lost the exact source target, reverse selection or unrelated draft" );
            Check( book.Resources[ book.PackagePath! ].SequenceEqual( package ) && Preserved( original, bytes ) && ReferenceEquals( culture, CultureInfo.CurrentUICulture ) );
            Execute( studio, "undo" );
            Check( buffer.Draft == source && other.Draft == pending );
            Execute( studio, "redo" );
            Check( buffer.Draft == changed && other.Draft == pending );
        } );
        Test( "Language editing separates current HTML scope from Design element overrides and leaves package language and other files intact",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = NavigationBook();
            var package = book.Resources[ book.PackagePath! ].ToArray();
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            studio.State.Scope = BookViewScope.EntireEpub;
            Pump( studio.RefreshLiveAsync() );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var other = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            var source = buffer.Draft;
            var otherSource = other.Draft;
            studio.DialogAnswers.Language = target =>
                    {
                        Check( target is { Document: true, LocalName: "html" } );
                        return Task.FromResult<LanguageSetting?>( new( LanguageMode.Tag, "sr-CYRL-rs" ) );
                    };
            Execute( studio, "document-language" );
            var xml = XDocument.Parse( buffer.Draft );
            Check( xml.Root!.Attribute( "lang" )!.Value == "sr-Cyrl-RS" && xml.Root.Attribute( XNamespace.Xml + "lang" )!.Value == "sr-Cyrl-RS" && other.Draft == otherSource && studio.State is { Scope: BookViewScope.EntireEpub, Editor: EditorView.Design } );
            studio.SelectParagraph( buffer, 0 );
            SourceLanguageTarget? selectedTarget = null;
            studio.DialogAnswers.Language = target =>
                    {
                        selectedTarget = target;
                        return Task.FromResult<LanguageSetting?>( new( LanguageMode.Tag, "en-GB" ) );
                    };
            Execute( studio, "element-language" );
            using ( var model = new DesignDocument( buffer.Draft ) )
            {
                Check( selectedTarget is { Document: false, LocalName: "h1", InheritedLanguage: "sr-Cyrl-RS" } && model.Blocks[ 0 ].GetAttribute( "lang" ) == "en-GB" && model.Blocks[ 0 ].GetAttribute( "xml:lang" ) == "en-GB",
                    $"{studio.GlobalStatus.Text}; target={selectedTarget?.Name}, inherited={selectedTarget?.InheritedLanguage}; selection={studio.StyleSelection}; attributes=" + string.Join( ", ", model.Blocks[ 0 ].Attributes.Select( attribute => attribute.Name + "=" + attribute.Value ) ) );
            }
            studio.DialogAnswers.Language = _ => Task.FromResult<LanguageSetting?>( new( LanguageMode.Unknown ) );
            Execute( studio, "element-language" );
            using ( var model = new DesignDocument( buffer.Draft ) )
            {
                Check( model.Blocks[ 0 ].HasAttribute( "lang" ) && model.Blocks[ 0 ].GetAttribute( "lang" ) == "" );
            }

            studio.DialogAnswers.Language = _ => Task.FromResult<LanguageSetting?>( new( LanguageMode.Inherit ) );
            Execute( studio, "element-language" );
            using ( var model = new DesignDocument( buffer.Draft ) )
            {
                Check( !model.Blocks[ 0 ].HasAttribute( "lang" ) && !model.Blocks[ 0 ].HasAttribute( "xml:lang" ) );
            }

            Check( other.Draft == otherSource && book.Resources[ book.PackagePath! ].SequenceEqual( package ) && book.GetDocumentSource( "book.xhtml" ) == source );
        } );
        // Issue #176 (EDIT-14): a language change applies only to the scope it names; this protects cancellation, the
        // refusal of a stale caret, profile or resource, read-only sources and a removed profile.
        Test( "Language editing cancels rejects stale Code source caret profile or resource and respects read-only and profile removal",
            () =>
        {
            var studio = OpenStudio();
            var original = NavigationBook();
            var bytes = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p lang='de' xml:lang='de'>text</p></body></html>";
            foreach ( var change in new[] { "caret", "profile", "source", "resource" } )
            {
                studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
                Execute( studio, "view-code" );
                var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
                editor.Text = source;
                editor.Select( source.IndexOf( "text", StringComparison.Ordinal ), 0 );
                var pending = new TaskCompletionSource<LanguageSetting?>();
                var entered = new TaskCompletionSource();
                studio.DialogAnswers.Language = _ =>
                        {
                            entered.SetResult();
                            return pending.Task;
                        };
                var editing = studio.ExecuteAsync( "element-language" );
                Pump( entered.Task );
                var expected = source;
                switch ( change )
                {
                    case "caret":
                        editor.CaretOffset ++;
                        break;
                    case "profile":
                        AllowAttribute( studio, "data-language-test" );
                        break;
                    case "source":
                        expected = source + "<!-- newer typing -->";
                        editor.Text = expected;
                        break;
                    default:
                        studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
                        break;
                }

                pending.SetResult( new( LanguageMode.Tag, "sr-Latn" ) );
                Pump( editing );
                Check( buffer.Draft == expected && studio.GlobalStatus.Text!.Contains( "changed" ), change );
            }
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-code" );
            var active = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            active.Text = source;
            active.Select( source.IndexOf( "text", StringComparison.Ordinal ), 0 );
            studio.DialogAnswers.Language = _ => Task.FromResult<LanguageSetting?>( null );
            Execute( studio, "element-language" );
            Check( buffer.Draft == source );
            ChangeProfile( studio, profile => profile with
            {
                AllowedAttributes = Without( profile.AllowedAttributes, "xml:lang" )
            } );
            studio.DialogAnswers.Language = _ => Task.FromResult<LanguageSetting?>( new( LanguageMode.Tag, "sr-Latn" ) );
            Execute( studio, "element-language" );
            Check( buffer.Draft == source && studio.GlobalStatus.Text!.Contains( "profile" ) );
            studio.DialogAnswers.Language = _ => Task.FromResult<LanguageSetting?>( new( LanguageMode.Inherit ) );
            Execute( studio, "element-language" );
            Check( XDocument.Parse( buffer.Draft ).Descendants().Single( node => node.Name.LocalName == "p" ).Attributes().All( attribute => attribute.Name.LocalName != "lang" ) );
            var invoked = false;
            studio.DialogAnswers.Language = _ =>
                    {
                        invoked = true;
                        return Task.FromResult<LanguageSetting?>( new( LanguageMode.Tag, "sr-Cyrl" ) );
                    };
            studio.ActivateBookSource( BookSide.Original, "book.xhtml" );
            Execute( studio, "view-code", "document-language" );
            Check( !invoked && studio.SearchCommandsFor( "document-language" ).Single().DisabledReason is not null && Preserved( original, bytes ) );
        } );
        // Issue #176 (EDIT-14): the language dialog validates BCP 47 tags, states its scope and offers inheritance
        // without attributes the active profile forbids.
        Test( "Language dialog validates BCP 47 makes scope explicit and offers inheritance without forbidden profile attributes",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head/><body><p id='p'>text</p></body></html>";
            var offset = source.IndexOf( "text", StringComparison.Ordinal );
            var target = SourceLanguage.Describe( source, offset, offset );
            var owner = OpenStudio( "edit" );
            var dialog = new DialogViewWindow( new LanguageDialog( "chapter.xhtml", target, true ) );
            var result = dialog.ShowDialog<LanguageSetting?>( owner );
            Dispatcher.UIThread.RunJobs();
            Find<ComboBox>( dialog, "LanguageMode" ).SelectedIndex = 0;
            var tag = Find<TextBox>( dialog, "LanguageTag" );
            tag.Text = "sr_RS";
            Find<Button>( dialog, "LanguageApply" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Check( dialog.IsVisible && Find<TextBlock>( dialog, "LanguageError" ).IsVisible && !result.IsCompleted );
            tag.Text = "SR-latn";
            SaveCapture( dialog, "element-language.png" );
            Check( AppliedLanguage( dialog, result ) == new LanguageSetting( LanguageMode.Tag, "sr-Latn" ) );
            var restricted = new DialogViewWindow( new LanguageDialog( "chapter.xhtml", target, false ) );
            var choice = restricted.ShowDialog<LanguageSetting?>( owner );
            Dispatcher.UIThread.RunJobs();
            Find<ComboBox>( restricted, "LanguageMode" ).SelectedIndex = 2;
            Find<Button>( restricted, "LanguageApply" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Check( restricted.IsVisible && Find<TextBlock>( restricted, "LanguageError" ).IsVisible );
            Find<ComboBox>( restricted, "LanguageMode" ).SelectedIndex = 1;
            Find<Button>( restricted, "LanguageApply" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( choice );
            Check( choice.GetAwaiter().GetResult() == new LanguageSetting( LanguageMode.Inherit ) );
            owner.CloseTestSession();
        } );

        // Introduced by commit c95d3684 ("Localize Find status and keep search presentation out of Core"); no issue is
        // recorded for it. It protects typed language modes, presentation fields and Find status whose captions come
        // from the UI catalog.
        Test( "Language modes presentation fields and Find status are typed values with catalog captions",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head/><body><p id='p'>text</p></body></html>";
            var offset = source.IndexOf( "text", StringComparison.Ordinal );
            var owner = OpenStudio( "edit" );
            var dialog = new DialogViewWindow( new LanguageDialog( "chapter.xhtml", SourceLanguage.Describe( source, offset, offset ), true ) );
            var result = dialog.ShowDialog<LanguageSetting?>( owner );
            Dispatcher.UIThread.RunJobs();
            var modes = Find<ComboBox>( dialog, "LanguageMode" );
            Check( modes.Items.Select( item => item?.ToString() ).SequenceEqual( [ SourceEditingText.LanguageTagMode, SourceEditingText.InheritFromParent, SourceEditingText.UnknownLanguageMode ] ) );
            Check( modes.SelectedItem is ViewChoice<LanguageMode> { Value: LanguageMode.Inherit }, "An inheriting target did not start in the inherit mode" );
            modes.SelectedItem = modes.Items.OfType<ViewChoice<LanguageMode>>().Single( choice => choice.Value == LanguageMode.Unknown );
            Check( AppliedLanguage( dialog, result ) == new LanguageSetting( LanguageMode.Unknown ) );

            var presentation = new DialogViewWindow( new PresentationDialog( new DocumentPresentation(), 1 ) );
            presentation.Show();
            Dispatcher.UIThread.RunJobs();
            Check( AutomationProperties.GetName( Find<NumericUpDown>( presentation, "PresentationWidth" ) ) == UiText.Format( DocumentSurfacesText.ViewPreference, DocumentSurfacesText.PaperWidth ) );
            Check( AutomationProperties.GetName( Find<NumericUpDown>( presentation, "PresentationZoom" ) ) == UiText.Format( DocumentSurfacesText.ViewPreference, DocumentSurfacesText.ReadingZoomPercent ) );
            presentation.Close();

            Check( FindPanel.DescribeSettings( new SourceSearchOptions() ) == "Ignore case · Any text · Literal · Unicode, no normalization" );
            Check( FindPanel.DescribeSettings( new SourceSearchOptions( true, true, true ) ) == "Match case · Whole word · .NET regex · Unicode, no normalization" );
            var book = Sample( "revision.epub" );
            Pump( owner.LoadBookAsync( BookSide.Revision, book ) );
            var status = Find<TextBlock>( owner, "StudioFindStatus" );
            RunFind( owner, "", 1 );
            Check( status.Text == UiText.Format( NavigationText.FindEnterTextStatus, NavigationText.RevisionEpubTarget, NavigationText.FindRawRepresentation, FindPanel.DescribeSettings( new SourceSearchOptions() ) ), "Empty Find status was " + status.Text );
            RunFind( owner, "judgement", 1 );
            Check( status.Text!.StartsWith( UiText.Format( UiText.FindRevisionTarget, book.Name ), StringComparison.Ordinal )
                && status.Text.Contains( NavigationText.FindRawResultMode, StringComparison.Ordinal )
                && status.Text.EndsWith( UiText.Format( NavigationText.FindSettingsSuffix, FindPanel.DescribeSettings( new SourceSearchOptions() ) ), StringComparison.Ordinal ),
                "Find results status was " + status.Text );
            owner.CloseTestSession();
        } );

        Test( "Formatted domain values dialog choices and region labels come from the UI catalog",
            () =>
        {
            Check( UiText.Format( "{0}|{1}|{2}|{3}", BookSide.Original, BookSide.Revision, EditorView.Code, ChangeKind.Added ) == string.Join( "|", ControlsText.Original, ControlsText.Revision, UiText.Code, ReviewText.ChangeAdded ),
                "Templates received invariant enum names" );
            var owner = OpenStudio( "edit" );
            var dialog = new DialogViewWindow( new SourceViewDialog( new( 13, 1, false ) ) );
            var result = dialog.ShowDialog<SourceViewChoice?>( owner );
            Dispatcher.UIThread.RunJobs();
            var layout = Find<ComboBox>( dialog, "SourceLayout" );
            Check( layout.Items.Select( item => item?.ToString() ).SequenceEqual( [ DocumentSurfacesText.CodeBesideDesign, DocumentSurfacesText.CodeAboveDesign ] ) && layout.SelectedItem is ViewChoice<bool> { Value: false } );
            layout.SelectedItem = layout.Items.OfType<ViewChoice<bool>>().Single( choice => choice.Value );
            Find<Button>( dialog, "SourceViewApply" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( result );
            Check( result.GetAwaiter().GetResult() is { Stacked: true }, "The stacked layout choice was read by position" );

            var region = new DialogViewWindow( new PdfRegionDialog( PdfReferenceRegion.Default( new string( 'a', 64 ), 1 ), 1 ) );
            region.Show();
            Dispatcher.UIThread.RunJobs();
            Check( AutomationProperties.GetName( Find<NumericUpDown>( region, "RegionWidth" ) ) == UiText.Format( PdfEvidenceText.RegionPercentOfImage, PdfEvidenceText.RegionWidth ) );
            Check( region.GetVisualDescendants().OfType<TextBlock>().Any( text => text.Text == UiText.Format( PdfEvidenceText.RegionPercentLabel, PdfEvidenceText.RegionHeight ) ) );
            region.Close();
            owner.CloseTestSession();
        } );

        Test( "Local book operations search icons preview and validation never contact external resource endpoints",
            () =>
        {
            using var probe = new LocalResourceProbe();
            var address = probe.Address;
            var revision = NavigationBook();
            var source = revision.GetDocumentSource( "book.xhtml" );
            source = "<!DOCTYPE html SYSTEM '" + address + "external.dtd'>" + source.Replace( "</head>", $"<link rel='stylesheet' href='{address}external.css'/><style>@import url('{address}import.css'); @font-face {{font-family:ProbeFont;src:url('{address}font.woff2')}} p {{background-image:url('{address}texture.png')}}</style><script src='{address}external.js'>document.body.setAttribute('data-bookproof-executed','yes');</script></head>" ).Replace( "<body>", $"<body onload=\"document.body.setAttribute('data-bookproof-executed','yes')\"><img src='{address}image.png' alt='Remote probe'/>" );
            var input = Path.Combine( TempDirectory, "local-network-probe.html" );
            File.WriteAllText( input, source );
            var loading = Book.LoadAsync( input );
            Pump( loading );
            var original = loading.GetAwaiter().GetResult();
            Check( original.Documents.Single().Dom.QuerySelector( "script[src]" ) is not null && original.Documents.Single().Dom.Body!.GetAttribute( "onload" ) is not null, "Remote-resource fixture was not loaded" );
            var baseline = Snapshot( original );
            var studio = OpenBooks( original, revision );
            studio.ActivateBookSource( BookSide.Original, "local-network-probe.html" );
            Execute( studio, "view-code" );
            var originalEditor = studio.Views[ BookSide.Original ].Editors[ "local-network-probe.html" ];
            Pump( studio.CodeView.Tools[ originalEditor ].Features.UpdateNow() );
            Check( studio.CodeView.Tools[ originalEditor ].Features.HasCurrentAnalysis, "XML source analysis must ignore the external DTD without fetching it" );
            studio.State.ViewFor( BookSide.Original, "local-network-probe.html" ).Editor = EditorView.Design;
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-split" );
            studio.State.Scope = BookViewScope.EntireEpub;
            Pump( studio.RefreshLiveAsync() );
            studio.UpdateLayout();
            using var frame = studio.CaptureRenderedFrame();
            Check( frame is not null && studio.SearchCommandsFor( "source reference" ).Any() && StudioControls.Glyph( "document" ).Child is Avalonia.Controls.Shapes.Path );
            RunFind( studio, "judgement", 0 );
            Check( Find<ListBox>( studio, "StudioFindResults" ).ItemCount > 0 );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "OCR corrected" ) );
            Check( buffer.Modified );
            Execute( studio, "apply-drafts", "undo", "redo" );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "OCR corrected" ) );
            // The intentionally different baseline can produce semantic findings; this check exercises local output, not EPUB acceptance.
            ChangeProfile( studio, profile => profile with
            {
                BlockExportOnErrors = false
            } );
            Execute( studio, "validation" );
            var projectPath = Path.Combine( TempDirectory, "local-operations.bookproof" );
            var exportPath = Path.Combine( TempDirectory, "local-operations.epub" );
            var reportPath = Path.Combine( TempDirectory, "local-operations.json" );
            Pump( studio.SaveProjectToAsync( projectPath ) );
            Pump( studio.ExportRevisionToAsync( exportPath ) );
            Pump( studio.ExportValidationReportToAsync( reportPath ) );
            Check( File.Exists( projectPath ) && File.Exists( exportPath ) && File.Exists( reportPath ) );
            Settle( studio );
            Check( probe.Connections == 0, "Local workflows attempted resource connections: " + probe.Connections );
            Check( original.Documents.Single().Dom.Body!.GetAttribute( "data-bookproof-executed" ) is null && Preserved( original, baseline ) && studio.Session.Project.Before!.Documents.Single().Dom.Body!.GetAttribute( "data-bookproof-executed" ) is null );
        } );

        Test( "Source layout folding wrapping indentation and matching stay view-local and reveal targets without applying drafts",
            () =>
        {
            var studio = OpenStudio();
            var original = NavigationBook();
            var book = NavigationBook();
            var bytes = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            studio.State.ViewFor( BookSide.Original, "book.xhtml" ).Editor = EditorView.Code;
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Execute( studio, "view-code" );
            var text = "<html xmlns='http://www.w3.org/1999/xhtml'>\n  <head><title>Source features</title></head>\n  <body>\n    <section id='a'>\n      <p>" + new string( 'x', 400 ) + "</p>\n    </section>\n  </body>\n</html>";
            var editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            editor.Text = text;
            var buffer = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            var other = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( other, other.Draft + "<!-- unrelated -->" );
            var pending = other.Draft;
            studio.DialogAnswers.SourceView = current => Task.FromResult<SourceViewChoice?>( current with
            {
                WordWrap = true,
                IndentationSize = 2,
                TabsToSpaces = true,
                Folding = true,
                Guides = true
            } );
            Execute( studio, "source-view-preferences" );
            studio.UpdateLayout();
            editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            var features = RefreshSourceFeatures( studio, editor );
            Check( features.Manager!.AllFoldings.Count() >= 3 && editor.WordWrap && editor.Options.IndentationSize == 2 && editor.Options.ConvertTabsToSpaces );
            Check( !studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ].WordWrap && studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ].Options.IndentationSize == 4 );
            editor.CaretOffset = text.IndexOf( "<section", StringComparison.Ordinal ) + 2;
            Execute( studio, "source-toggle-fold" );
            var sectionStart = text.IndexOf( "<section id='a'>", StringComparison.Ordinal ) + "<section id='a'>".Length;
            Check( features.Manager!.AllFoldings.Single( fold => fold.StartOffset == sectionStart ).IsFolded, "Toggle on a start tag must fold its own content" );
            editor.Document.Insert( 0, "\n" );
            editor.Document.Insert( 0, "\n" );
            Pump( features.UpdateNow() );
            Check( features.Manager.AllFoldings.Single( fold => fold.StartOffset == sectionStart + 2 ).IsFolded, "Burst edits before a collapsed region must retain its tracked offset" );
            Execute( studio, "undo", "undo" );
            Check( buffer.Draft == text );
            Pump( features.UpdateNow() );
            Execute( studio, "source-collapse-folds" );
            Check( features.Manager.AllFoldings.All( fold => fold.IsFolded ) );
            // Issue #604 (commands no test named): expanding opens every fold, and collapsing again restores this step's state.
            Execute( studio, "source-expand-folds" );
            Check( features.Manager.AllFoldings.Any() && features.Manager.AllFoldings.All( fold => !fold.IsFolded ), "Expand all did not open every fold" );
            Execute( studio, "source-collapse-folds" );
            Check( features.Manager.AllFoldings.All( fold => fold.IsFolded ), "Collapse all did not fold every region again" );
            studio.DialogAnswers.SourceLine = _ => Task.FromResult<SourceLineChoice?>( new( 5, 1 ) );
            Execute( studio, "source-go-line" );
            Check( editor.TextArea.Caret.Line == 5 && features.Manager.GetFoldingsContaining( editor.CaretOffset ).All( fold => !fold.IsFolded ) );
            var offset = editor.CaretOffset;
            editor.TextArea.Focus();
            KeyStroke( studio, Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null );
            Check( buffer.Draft == text.Insert( offset, "  " ), "Native Tab must use two spaces in the shared draft" );
            Execute( studio, "undo" );
            Check( buffer.Draft == text );
            editor.Select( offset, 0 );
            editor.TextArea.Focus();
            KeyStroke( studio, Key.Tab, RawInputModifiers.Shift, PhysicalKey.Tab, null );
            Check( buffer.Draft == text.Remove( offset, 2 ), "Native Shift+Tab must outdent by the configured size" );
            Execute( studio, "undo" );
            Check( buffer.Draft == text );
            Pump( features.UpdateNow() );
            foreach ( var theme in new[] { "theme-light", "theme-dark" } )
            {
                Pump( studio.ExecuteAsync( theme ) );
                editor.CaretOffset = text.IndexOf( "section", StringComparison.Ordinal ) + 1;
                studio.UpdateLayout();
                using var frame = studio.CaptureRenderedFrame();
                Check( frame is not null && features is { GuideSegmentsDrawn: > 0, BracketRectanglesDrawn: >= 2 }, "Missing actual indentation/matching decorations" );
                if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
                {
                    Directory.CreateDirectory( captures );
                    frame!.Save( Path.Combine( captures, "source-options-" + theme + ".png" ), PngBitmapEncoderOptions.Default );
                }
                var margin = editor.TextArea.LeftMargins.OfType<FoldingMargin>().Single();
                Check( ( ( ISolidColorBrush ) margin.FoldingMarkerBrush ).Color == ( ( ISolidColorBrush ) studio.FindResource( studio.ActualThemeVariant, "Studio.Muted" )! ).Color );
            }
            Check( buffer.Draft == text && other.Draft == pending && book.GetDocumentSource( "second.xhtml" ) != text && Preserved( original, bytes ) );
            editor.Text = "<html><broken>";
            Pump( features.UpdateNow() );
            Check( features.AnalysisError is not null && !features.HasCurrentAnalysis && !features.Manager.AllFoldings.Any() && buffer.Diagnostic is not null && buffer.ValidPreview == text && other.Draft == pending && studio.SourcePositionStatus.Text!.Contains( "unavailable" ) );
            Execute( studio, "view-design" );
            Check( !studio.CodeView.Tools.ContainsKey( editor ) );
            Pump( features.UpdateNow() );
            features.Fold( SourceAction.CollapseFolds );
            Check( buffer.Draft == "<html><broken>" && other.Draft == pending );
            Execute( studio, "theme-light" );
            studio.CloseTestSession();
        } );
        // Issue #173 (CODE-02): the source editor folds, matches brackets and keeps its layout preferences per
        // resource. Commit 09a52ef5 updated it for editable CSS resources (issue #13, CODE-09), whose preferences must
        // survive editing.
        Test( "Source layout CSS folds and keyboard bracket navigation retain editable resource preferences",
            () =>
        {
            var seed = new EditingSession( new ReviewProject
            {
                After = NavigationBook()
            } );
            Pump( seed.ModifyStyleAsync( BookStyles.Defaults[ 0 ] with
            {
                Properties = new()
                {
                    [ "font-size" ] = "12pt"
                }
            } ) );
            var book = seed.Project.After!;
            var path = book.Resources.Keys.Single( path => path.EndsWith( ".css", StringComparison.OrdinalIgnoreCase ) );
            const string css = "@media print {\n  .a[data-x='('] {\n    content: \"{}\";\n    margin:calc((2px + 1px));\n  }\n}\n/* ignored {} */";
            book.Resources[ path ] = [ .. Encoding.UTF8.GetBytes( css ) ];
            var studio = OpenRevision( book );
            Execute( studio, "stylesheet" );
            studio.DialogAnswers.SourceView = current => Task.FromResult<SourceViewChoice?>( current with
            {
                Folding = true,
                IndentationSize = 8,
                TabsToSpaces = false
            } );
            Execute( studio, "source-view-preferences" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ path ];
            var features = RefreshSourceFeatures( studio, editor );
            Check( features.Manager!.AllFoldings.Count() == 2 && !editor.IsReadOnly && editor.Options.IndentationSize == 8 && !editor.Options.ConvertTabsToSpaces );
            var opening = css.IndexOf( "calc(", StringComparison.Ordinal ) + 4;
            editor.Select( opening, 0 );
            editor.TextArea.Focus();
            studio.KeyPress( Key.B, CommandKey | RawInputModifiers.Shift, PhysicalKey.B, "b" );
            studio.KeyRelease( Key.B, CommandKey | RawInputModifiers.Shift, PhysicalKey.B, "b" );
            Pump( studio.SourceNavigationTask );
            Check( editor.SelectedText == ")" && editor.SelectionStart == css.IndexOf( "));", StringComparison.Ordinal ) + 1 && studio.GlobalStatus.Text == "Paired CSS bracket" );
            Execute( studio, "source-match-bracket" );
            Check( editor.SelectionStart == opening );
            var before = studio.Session.Open( BookSide.Revision, path ).Draft;
            var expected = before.Remove( editor.SelectionStart, editor.SelectionLength ).Insert( editor.SelectionStart, "\t" );
            editor.TextArea.Focus();
            KeyStroke( studio, Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null );
            Check( editor.Text == expected && studio.Session.HasDrafts );
            Check( book.Resources[ path ].SequenceEqual( Encoding.UTF8.GetBytes( css ) ) );
            Check( studio.SearchCommandsFor( "source-replace" ).Single().DisabledReason is null );
            Execute( studio, "undo" );
            Check( editor.Text == before && !studio.Session.HasDrafts );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-code" );
            Check( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Options.IndentationSize == 4 && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Options.ConvertTabsToSpaces && !studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SourceFolding );
        } );
        Test( "The Source Word Wrap command changes visual rows without changing the draft, caret, history, flow or scope",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = NavigationBook();
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            var state = studio.State.ViewFor( BookSide.Revision, "book.xhtml" );
            state.SourceFolding = true;
            state.SourceIndentationGuides = true;
            state.SourceMatchBrackets = false;
            studio.State.Flow = DocumentFlow.Continuous;
            studio.State.Scope = BookViewScope.EntireEpub;
            Execute( studio, "view-code" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            editor.Text = editor.Text.Replace( "judgement", new string( 'w', 800 ) );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var draft = buffer.Draft;
            var canUndo = buffer.CanUndo;
            var dirty = studio.Session.Dirty;
            editor.CaretOffset = editor.Text.IndexOf( "www", StringComparison.Ordinal ) + 3;
            var caret = editor.CaretOffset;
            var wrap = studio.Commands[ "source-word-wrap" ].OfType<ToggleButton>().Single();
            Check( wrap is { IsEnabled: true, IsChecked: false } && !editor.WordWrap );
            wrap.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.CommandTask );
            studio.UpdateLayout();
            editor.TextArea.TextView.EnsureVisualLines();
            Check( wrap.IsChecked == true && editor.WordWrap && editor.TextArea.TextView.VisualLines.Any( line => line.TextLines.Count > 1 ) );
            Check( buffer.Draft == draft && editor.CaretOffset == caret && buffer.CanUndo == canUndo && studio.Session.Dirty == dirty );
            Check( studio.State is { Flow: DocumentFlow.Continuous, Scope: BookViewScope.EntireEpub } );
            Execute( studio, "view-split", "source-word-wrap" );
            Check( !state.SourceWordWrap && !studio.Views[ BookSide.Revision ].Editors[ buffer.Path ].WordWrap );
            Execute( studio, "source-word-wrap" );
            var dialog = new DialogViewWindow( new SourceViewDialog( new( 13, 1, false, WordWrap: true, IndentationSize: 8, TabsToSpaces: false, Folding: true, Guides: true, MatchBrackets: false ) ) );
            dialog.Show( studio );
            Check( Find<CheckBox>( dialog, "SourceWordWrap" ).IsChecked == true && Find<ComboBox>( dialog, "SourceIndentationSize" ).SelectedItem is 8 && Find<CheckBox>( dialog, "SourceFolding" ).IsChecked == true && Find<CheckBox>( dialog, "SourceMatchBrackets" ).IsChecked == false && dialog.GetVisualDescendants().OfType<ScrollViewer>().Any() );
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
            {
                Directory.CreateDirectory( captures );
                dialog.CaptureRenderedFrame()?.Save( Path.Combine( captures, "source-preferences.png" ), PngBitmapEncoderOptions.Default );
            }
            dialog.Height = 420;
            dialog.UpdateLayout();
            var apply = Find<Button>( dialog, "SourceViewApply" );
            Check( apply.IsEffectivelyVisible && apply.TranslatePoint( new Point( 0, apply.Bounds.Height ), dialog )!.Value.Y <= dialog.Bounds.Height, "Apply must remain reachable without scrolling" );
            dialog.Close();
        } );

        Test( "Source layout guides clip to the physical viewport inside an unbounded whole EPUB source stack",
            () =>
        {
            var book = NavigationBook();
            var source = "<html xmlns='http://www.w3.org/1999/xhtml'>\n<head><title>Guides</title></head>\n<body>\n" + string.Join( "\n", Enumerable.Range( 1, 500 ).Select( index => $"    <p>Indented source line {index}</p>" ) ) + "\n</body></html>";
            Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", source ) );
            var studio = OpenRevision( book );
            studio.State.Scope = BookViewScope.EntireEpub;
            studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).SourceIndentationGuides = true;
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Execute( studio, "view-code" );
            studio.DialogAnswers.SourceLine = _ => Task.FromResult<SourceLineChoice?>( new( 100, 1 ) );
            Execute( studio, "source-go-line" );
            studio.UpdateLayout();
            using var frame = studio.CaptureRenderedFrame();
            var editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            var features = studio.CodeView.Tools[ editor ].Features;
            Check( features.GuideSegmentsDrawn is > 0 and < 100, "Guide draw work must follow the physical viewport, not all 500 document lines: " + features.GuideSegmentsDrawn );
            Check( !studio.Session.HasDrafts && book.GetDocumentSource( "second.xhtml" ) == source );
        } );

        Test( "Portable Edit-only projects retain applied text source selection and optional PDF after moving away from deleted inputs",
            () =>
        {
            foreach ( var withPdf in new[] { false, true } )
            {
                var inputs = Path.Combine( TempDirectory, "portable-inputs-" + withPdf );
                Directory.CreateDirectory( inputs );
                var input = Path.Combine( inputs, "revision.epub" );
                var fixture = NavigationBook();
                var exporting = fixture.ExportBytesAsync();
                Pump( exporting );
                File.WriteAllBytes( input, exporting.GetAwaiter().GetResult() );
                var reading = Book.LoadAsync( input );
                Pump( reading );
                var studio = OpenStudio( "edit" );
                studio.PdfRenderer = new PdfPageCache( studio.Options.Pdf, ( _, _ ) => PdfPng( 60 ) );
                Pump( studio.LoadBookAsync( BookSide.Revision, reading.GetAwaiter().GetResult() ) );
                byte[]? pdf = null;
                if ( withPdf )
                {
                    pdf = SampleBytes( "source.pdf" );
                    var pdfPath = Path.Combine( inputs, "scan.pdf" );
                    File.WriteAllBytes( pdfPath, pdf );
                    Pump( studio.LoadLivePdfAsync( pdf, "scan.pdf", sourcePath: pdfPath ) );
                }
                studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
                Execute( studio, "view-code" );
                var editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
                editor.Text = editor.Text.Replace( "Paragraph 0:", "Portable correction:" );
                var text = editor.Text;
                editor.Select( 30, 7 );
                PumpPosition( studio );
                var initial = Path.Combine( inputs, "session.bookproof" );
                Pump( studio.SaveProjectToAsync( initial ) );
                var resources = studio.Session.Project.After!.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
                studio.CloseTestSession();
                var moved = Path.Combine( TempDirectory, "portable-edit-" + withPdf + ".bookproof" );
                File.Move( initial, moved );
                Directory.Delete( inputs, true );
                var restored = OpenStudio();
                restored.PdfRenderer = new PdfPageCache( restored.Options.Pdf, ( _, _ ) => PdfPng( 60 ) );
                Pump( restored.LoadProjectLiveAsync( moved ) );
                Check( restored.State.Mode == WorkMode.Edit && restored.Session.Project.Before is null && restored is { State: { ActiveSide: BookSide.Revision, ActivePath: "second.xhtml", Editor: EditorView.Code }, Session: { HasDrafts: false, Dirty: false } } );
                var reopened = restored.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
                Check( reopened.Text == text && reopened is { SelectionStart: 30, SelectionLength: 7 } && resources.All( r => restored.Session.Project.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
                Check( withPdf ? restored.Session.Project.PdfContent.SequenceEqual( pdf! ) && restored.Session.Project.PdfName == "scan.pdf" : restored.Session.Project.PdfContent.IsDefault );
                restored.CloseTestSession();
            }
        } );

        Test( "Project compatibility validates candidates before prompting or discarding the current session",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            Execute( studio, "view-code" );
            var session = studio.Session;
            var buffer = session.Open( BookSide.Revision, "book.xhtml" );
            session.UpdateDraft( buffer, buffer.Draft + "<!-- keep current edits -->" );
            var draft = buffer.Draft;
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            editor.Select( 8, 3 );
            var prompts = 0;
            studio.Answers.Unsaved = () =>
                    {
                        prompts ++;
                        return Task.FromResult( ConfirmationChoice.Discard );
                    };
            var candidate = new ReviewProject
            {
                After = NavigationBook()
            };
            var path = Path.Combine( TempDirectory, "incompatible-candidate.bookproof" );
            Pump( candidate.SaveAsync( path ) );
            RewriteProjectJson( path, node => node[ "Version" ] = 999 );
            CheckCandidateRejected( "versions 1 and 2" );
            foreach ( var field in new[] { "AllowedCssProperties", "null-anchor", "unknown-scope" } )
            {
                Pump( candidate.SaveAsync( path ) );
                RewriteProjectJson( path,
                    node =>
                {
                    switch ( field )
                    {
                        case "null-anchor":
                            node[ "Mapping" ]![ "Anchors" ] = new JsonArray( ( JsonNode? ) null );
                            break;
                        case "unknown-scope":
                            node[ "Options" ]![ "Scope" ] = 999;
                            break;
                        default:
                            node[ "Profile" ]![ field ] = null;
                            break;
                    }
                } );
                CheckCandidateRejected( field switch
                {
                    "null-anchor" => "calibration anchor",
                    "unknown-scope" => "comparison scope",
                    _ => field
                } );
            }
            Pump( new ReviewProject
            {
                After = candidate.After,
                PdfContent = [ 1, 2, 3 ]
            }.SaveAsync( path ) );
            var rejected = false;
            try
            {
                Pump( studio.LoadProjectLiveAsync( path, confirmReplacement: true ) );
            }
            catch ( Exception )
            {
                rejected = true;
            }
            Check( rejected && prompts == 0 && ReferenceEquals( studio.Session, session ) && buffer.Draft == draft );
            Pump( candidate.SaveAsync( path ) );
            studio.Answers.Unsaved = () =>
                    {
                        prompts ++;
                        return Task.FromResult( ConfirmationChoice.Cancel );
                    };
            Pump( studio.LoadProjectLiveAsync( path, confirmReplacement: true ) );
            Check( prompts == 1 && ReferenceEquals( studio.Session, session ) && buffer.Draft == draft );
            studio.Answers.Unsaved = () => Task.FromResult( ConfirmationChoice.Discard );
            Pump( studio.LoadProjectLiveAsync( path, confirmReplacement: true ) );
            Check( !ReferenceEquals( studio.Session, session ) && !studio.Session.HasDrafts );
            return;

            // Shared by the version and field candidates of this test: one owner for loading the rewritten candidate and
            // checking that it was refused for the expected reason before any prompt, with the session, editor, draft,
            // selection and file untouched, required by the duplicate-code gate (scripts/check_clones.py);
            // owner request 2026-12-06 to refactor instead of extending the test clone list.
            void CheckCandidateRejected( string expectedMessagePart )
            {
                var unchanged = File.ReadAllBytes( path );
                rejected = false;
                try
                {
                    Pump( studio.LoadProjectLiveAsync( path, confirmReplacement: true ) );
                }
                catch ( InvalidDataException ex )
                {
                    rejected = ex.Message.Contains( expectedMessagePart );
                }
                Check( rejected && prompts == 0 && ReferenceEquals( studio.Session, session ) && ReferenceEquals( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ], editor ) && buffer.Draft == draft && buffer.Modified && editor is { SelectionStart: 8, SelectionLength: 3 } && unchanged.SequenceEqual( File.ReadAllBytes( path ) ) );
            }
        } );
        Test( "Project compatibility workspace recovery explains copy-only Save and blocks overwrite before applying drafts",
            () =>
        {
            var path = Path.Combine( TempDirectory, "recovered-workspace.bookproof" );
            var copy = Path.Combine( TempDirectory, "recovered-copy.bookproof" );
            var project = new ReviewProject
            {
                After = NavigationBook(),
                Reviewed = [ "retained" ]
            };
            Pump( project.SaveAsync( path ) );
            RewriteProjectJson( path, node => node[ "Workspace" ]![ "Version" ] = 999 );
            var original = File.ReadAllBytes( path );
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadProjectLiveAsync( path ) );
            Check( studio.Session.Project.RequiresCompatibilityCopy && studio.Session.Project.Reviewed.Contains( "retained" ) && studio.GlobalStatus.Text!.Contains( "different filename" ) );
            var baseline = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, baseline + "<!-- retained edit -->" );
            var draft = buffer.Draft;
            var rejected = false;
            try
            {
                Pump( studio.SaveProjectToAsync( path ) );
            }
            catch ( InvalidOperationException ex )
            {
                rejected = ex.Message.Contains( "compatibility copy" );
            }
            Check( rejected && buffer.Modified && buffer.Draft == draft && studio.Session.Project.After.GetDocumentSource( "book.xhtml" ) == baseline && original.SequenceEqual( File.ReadAllBytes( path ) ) );
            Pump( studio.SaveProjectToAsync( copy ) );
            Check( studio.Session is { HasDrafts: false, Dirty: false } && original.SequenceEqual( File.ReadAllBytes( path ) ) );
            var loading = ReviewProject.LoadAsync( copy );
            Pump( loading );
            var loaded = loading.GetAwaiter().GetResult();
            Check( !loaded.RequiresCompatibilityCopy && loaded.Reviewed.SetEquals( studio.Session.Project.Reviewed ) && loaded.After!.GetDocumentSource( "book.xhtml" ).Contains( "retained edit" ) );
        } );

        Test( "Project compatibility retains recovered input protection for EPUB and JSON outputs after saving a copy",
            () =>
        {
            foreach ( var extension in new[] { ".epub", ".json" } )
            {
                var path = Path.Combine( TempDirectory, "protected-recovery" + extension );
                var project = new ReviewProject
                {
                    After = NavigationBook()
                };
                Pump( project.SaveAsync( path ) );
                RewriteProjectJson( path, node => node[ "Workspace" ]![ "Version" ] = 999 );
                var original = File.ReadAllBytes( path );
                var studio = OpenStudio( "edit" );
                Pump( studio.LoadProjectLiveAsync( path ) );
                var copy = path + "-copy.bookproof";
                Pump( studio.SaveProjectToAsync( copy ) );
                Execute( studio, "validation" );
                var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
                var committed = buffer.Draft;
                studio.Session.UpdateDraft( buffer, committed + "<!-- do not apply on blocked output -->" );
                var draft = buffer.Draft;
                var rejected = false;
                try
                {
                    Pump( extension == ".epub" ? studio.ExportRevisionToAsync( path ) : studio.ExportValidationReportToAsync( path ) );
                }
                catch ( InvalidOperationException ex )
                {
                    rejected = ex.Message.Contains( extension == ".epub" ? "separate reviewed copy" : "different path" );
                }
                Check( rejected && buffer.Modified && buffer.Draft == draft && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == committed && original.SequenceEqual( File.ReadAllBytes( path ) ) );
                studio.CloseTestSession();
            }
        } );

        // #646. The seven native shortcuts from e66726d5 and manual completion must remain restricted to the focused source editor.
        Test( "Source shortcuts preserve their keys and modifiers without claiming the workspace",
            () =>
        {
            var definitions = StudioCommandCatalog.Definitions.ToDictionary( entry => entry.Id );
            const ShortcutKeys shifted = ShortcutKeys.Command | ShortcutKeys.Shift;
            Verify( "source-toggle-fold", Key.F, shifted );
            Verify( "source-match-bracket", Key.B, shifted );
            Verify( "source-match-tag", Key.M, shifted );
            Verify( "source-go-line", Key.G, ShortcutKeys.Command );
            Verify( "source-open-reference", Key.F12, ShortcutKeys.None );
            Verify( "source-find", Key.F, ShortcutKeys.Command );
            Verify( "source-replace", Key.H, ShortcutKeys.Command );
            Verify( "source-complete", Key.Space, ShortcutKeys.Command );
            Check( definitions[ "source-collapse-folds" ].Shortcut is null );
            Check( definitions[ "source-expand-folds" ].Shortcut is null );
            return;

            void Verify( string id, Key key, ShortcutKeys keys ) =>
                Check( definitions[ id ].Shortcut == new CommandShortcut( key, keys, ShortcutScope.Source ), id );
        } );

        // #646 and #648. Closing a tab cancels source work (b4a9554e), even when the person keeps the draft open.
        Test( "A cancelled source line request cannot move the selection after the tab stays open",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            Execute( studio, "current-html", "view-code" );
            const string path = "book.xhtml";
            var editor = studio.Views[ BookSide.Revision ].Editors[ path ];
            var draft = editor.Text + "<!-- keep -->";
            editor.Text = draft;
            editor.Select( 12, 4 );
            var selection = SourceSelection.Capture( editor );
            TaskCompletionSource<SourceLineChoice?> pending = new();
            studio.DialogAnswers.SourceLine = _ => pending.Task;
            var navigation = studio.ExecuteAsync( "source-go-line" );
            Check( !navigation.IsCompleted );
            CloseRevisionTabAnswering( studio, path, ConfirmationChoice.Cancel );
            Check( studio.GlobalStatus.Text == DocumentSurfacesText.CloseDocumentCanceled );
            pending.SetResult( new( 3, 1 ) );
            Pump( navigation );
            Check( SourceSelection.Capture( editor ) == selection );
            Check( studio.GlobalStatus.Text == DocumentSurfacesText.CloseDocumentCanceled );
            Check( studio.Session.Open( BookSide.Revision, path ).Draft == draft );
            studio.CloseTestSession();
        } );

        Test( "Source navigation keyboard line dialog tag pairing and raw Find retain exact drafts and reject stale carets",
            () =>
        {
            var ( studio, editor ) = OpenRevisionNavigationCode();
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var source = editor.Text;
            studio.DialogAnswers.SourceLine = _ => Task.FromResult<SourceLineChoice?>( new( 2, 1 ) );
            editor.TextArea.Focus();
            studio.KeyPress( Key.G, CommandKey, PhysicalKey.G, "g" );
            studio.KeyRelease( Key.G, CommandKey, PhysicalKey.G, "g" );
            Pump( studio.SourceNavigationTask );
            Check( editor.TextArea.Caret.Line == 2 && editor.TextArea.Caret.Column == 1 );
            var pending = new TaskCompletionSource<SourceLineChoice?>();
            studio.DialogAnswers.SourceLine = _ => pending.Task;
            var navigation = studio.ExecuteAsync( "source-go-line" );
            editor.CaretOffset = 0;
            pending.SetResult( new( 3, 1 ) );
            Pump( navigation );
            Check( editor.CaretOffset == 0 && studio.GlobalStatus.Text!.Contains( "changed" ) );
            var opening = source.IndexOf( "<title", StringComparison.Ordinal );
            var closing = source.IndexOf( "</title>", StringComparison.Ordinal );
            editor.Select( opening, 0 );
            Execute( studio, "source-match-tag" );
            Check( editor.SelectedText == "</title>" && editor.SelectionStart == closing, "Closing tag selection was lost" );
            Execute( studio, "source-match-tag" );
            Check( editor.SelectionStart == opening && editor.SelectedText.StartsWith( "<title", StringComparison.Ordinal ) );
            Find<ComboBox>( studio, "StudioFindScope" ).SelectedIndex = 1;
            Find<ComboBox>( studio, "StudioFindRepresentation" ).SelectedIndex = 1;
            editor.TextArea.Focus();
            studio.KeyPress( Key.H, CommandKey, PhysicalKey.H, "h" );
            studio.KeyRelease( Key.H, CommandKey, PhysicalKey.H, "h" );
            Pump( studio.SourceNavigationTask );
            Check( Find<ComboBox>( studio, "StudioFindScope" ).SelectedIndex == 0 && Find<ComboBox>( studio, "StudioFindRepresentation" ).SelectedIndex == 0 && Find<TextBox>( studio, "StudioReplace" ).IsFocused );
            editor.Text = "<html><broken>";
            editor.CaretOffset = 8;
            Execute( studio, "source-match-tag" );
            Check( editor.Text == "<html><broken>" && buffer.Error is not null && studio.GlobalStatus.Text!.StartsWith( "Source navigation unavailable", StringComparison.Ordinal ) );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
        } );
        Test( "Source navigation local references open current target drafts across tabs and protect originals and external resources",
            () =>
        {
            var studio = OpenStudio();
            var original = NavigationBook();
            var book = NavigationBook();
            var bytes = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            studio.ActivateBookSource( BookSide.Revision, "nav.xhtml" );
            Execute( studio, "view-code" );
            var target = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( target, target.Draft.Replace( "<body>", "<body>\n<p>Unsaved new prefix</p>" ) );
            var draft = target.Draft;
            var nav = studio.Views[ BookSide.Revision ].Editors[ "nav.xhtml" ];
            var navText = nav.Text;
            nav.CaretOffset = nav.Text.IndexOf( "second.xhtml", StringComparison.Ordinal ) + 2;
            nav.TextArea.Focus();
            studio.KeyPress( Key.F12, RawInputModifiers.None, PhysicalKey.F12, null );
            studio.KeyRelease( Key.F12, RawInputModifiers.None, PhysicalKey.F12, null );
            Pump( studio.SourceNavigationTask );
            Check( studio.State is { ActiveSide: BookSide.Revision, ActivePath: "second.xhtml", Editor: EditorView.Code } );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            Check( editor.SelectedText.Contains( "target-heading" ) && editor.SelectionStart == draft.IndexOf( "<h2", StringComparison.Ordinal ) && target.Draft == draft );
            studio.ActivateBookSource( BookSide.Revision, "nav.xhtml" );
            Execute( studio, "view-code" );
            nav = studio.Views[ BookSide.Revision ].Editors[ "nav.xhtml" ];
            nav.Text = navText.Replace( "second.xhtml#target-heading", "https://example.com/remote" );
            nav.CaretOffset = nav.Text.IndexOf( "https:", StringComparison.Ordinal );
            Execute( studio, "source-open-reference" );
            Check( studio.State.ActivePath == "nav.xhtml" && studio.GlobalStatus.Text!.Contains( "Only references" ) );
            nav.Text = navText;
            nav.CaretOffset = nav.Text.IndexOf( "second.xhtml", StringComparison.Ordinal );
            studio.Session.UpdateDraft( target, draft + "<broken>" );
            var invalid = target.Draft;
            Execute( studio, "source-open-reference" );
            Check( studio.State.ActivePath == "nav.xhtml" && target.Draft == invalid && studio.GlobalStatus.Text!.Contains( "invalid draft" ) );
            studio.Session.UpdateDraft( target, draft.Replace( "id=\"target-paragraph\"", "id=\"target-heading\"" ).Replace( "id='target-paragraph'", "id='target-heading'" ) );
            Execute( studio, "source-open-reference" );
            Check( studio.State.ActivePath == "nav.xhtml" && studio.GlobalStatus.Text!.Contains( "ambiguous" ) );
            studio.ActivateBookSource( BookSide.Original, "nav.xhtml" );
            Execute( studio, "view-code" );
            nav = studio.Views[ BookSide.Original ].Editors[ "nav.xhtml" ];
            nav.CaretOffset = nav.Text.IndexOf( "second.xhtml", StringComparison.Ordinal );
            Check( studio.SearchCommandsFor( "source-replace" ).Single().DisabledReason is not null );
            Execute( studio, "source-open-reference" );
            Check( studio.State is { ActiveSide: BookSide.Original, ActivePath: "second.xhtml" } && studio.Views[ BookSide.Original ].Editors[ "second.xhtml" ].IsReadOnly && Preserved( original, bytes ) && target.Modified );
        } );
        Test( "Source navigation line dialog uses bounded source coordinates and cancellation leaves the editor unchanged",
            () =>
        {
            var ( studio, editor ) = OpenRevisionNavigationCode();
            editor.Select( 3, 2 );
            var before = editor.Text;
            studio.DialogAnswers.SourceLine = _ => Task.FromResult<SourceLineChoice?>( null );
            Execute( studio, "source-go-line" );
            Check( editor is { SelectionStart: 3, SelectionLength: 2 } && editor.Text == before );
            // #684 and #667: NavigationSuite.ViewChecks now asserts the dialog bounds in the module host.
            Execute( studio, "view-design" );
            Check( studio.SearchCommandsFor( "source-go-line" ).Single().DisabledReason is not null );
        } );
    }
}
