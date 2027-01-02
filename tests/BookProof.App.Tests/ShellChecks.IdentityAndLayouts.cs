using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Vipl.BookProof.DocumentNavigation;
using Path = Avalonia.Controls.Shapes.Path;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // Issue #239 (3e815872): a comparison option is found on the options menu or inside its native submenu. Issue #500
    // (TD-53): the menu's items are listed once, because both they and their submenus are searched.
    private static MenuItem ComparisonOption( StudioWindow studio, string command )
    {
        var items = Find<MenuItem>( studio, "StudioComparisonOptions" ).Items.OfType<MenuItem>().ToArray();
        return items.Concat( items.SelectMany( item => item.Items.OfType<MenuItem>() ) ).Single( item => Equals( item.Tag, command ) );
    }

    /// <summary>The navigation book compared with a second copy of itself; both books and the original's bytes are returned.</summary>
    private ( StudioWindow Studio, Book Original, Book Revision, Dictionary<string, byte[]> OriginalBytes ) OpenNavigationPair()
    {
        var studio = OpenStudio();
        var original = NavigationBook();
        var book = NavigationBook();
        var bytes = Snapshot( original );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
        return ( studio, original, book, bytes );
    }

    /// <summary>Chooses Code for the original's first document without activating it.</summary>
    private static void ShowOriginalBookInCode( StudioWindow studio ) => studio.State.ViewFor( BookSide.Original, "book.xhtml" ).Editor = EditorView.Code;

    /// <summary>Loads the sample scan under a name, shows it in three-way comparison and activates it.</summary>
    private static void ShowSampleScanThreeWay( StudioWindow studio, string name )
    {
        LoadSampleScan( studio, name );
        Execute( studio, "three-way" );
        studio.PdfPages.ActivatePdfSource();
    }

    // Introduced by 51f56cb2 "Persist open document state and validate versioned project review data" (no issue
    // cited): the versioned workspace restores open HTML and CSS tabs and inactive selections, then clears only
    // replaced-book tabs. Issue #503 (TD-56): the save, close and reopen call ReopenAfterClosing, so renaming the
    // temp folder member to TempDirectory leaves no copied block.
    [ AvaloniaFact( DisplayName = "Versioned workspace restores independent open HTML CSS tabs and inactive selections then clears only replaced-book tabs" ) ]
    public void VersionedWorkspaceRestoresIndependentOpenHtmlCssTabs()
    {
        var ( book, css ) = NavigationBookWithStylesheet();
        var original = NavigationBook();
        var bytes = Snapshot( book );
        var studio = OpenBooks( original, book );
        Execute( studio, "current-html" );
        studio.State.OpenDocuments[ BookSide.Revision ] = [ "nav.xhtml", css, "book.xhtml", "nav.xhtml", "missing.xhtml" ];
        studio.State.OpenDocuments[ BookSide.Original ] = [ "second.xhtml", "book.xhtml" ];
        studio.State.ViewFor( BookSide.Revision, "nav.xhtml" ).Editor = EditorView.Code;
        Pump( studio.RefreshLiveAsync() );
        Assert.True( Tabs( studio ).SequenceEqual( new[] { "nav.xhtml", css, "book.xhtml" } ) );
        studio.ActivateBookSource( BookSide.Revision, "nav.xhtml" );
        Pump( studio.RefreshLiveAsync() );
        var nav = studio.Views[ BookSide.Revision ].Editors[ "nav.xhtml" ];
        nav.Select( 12, 4 );
        nav.TextArea.Focus();
        studio.ActivateBookSource( BookSide.Revision, css );
        Pump( studio.RefreshLiveAsync() );
        Assert.True( !studio.Views[ BookSide.Revision ].Editors[ css ].IsReadOnly && Tabs( studio ).Contains( "nav.xhtml" ) );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Pump( studio.RefreshLiveAsync() );
        studio.ActivateBookSource( BookSide.Original, "book.xhtml" );
        Pump( studio.RefreshLiveAsync() );
        Assert.True( Tabs( studio ).SequenceEqual( new[] { "second.xhtml", "book.xhtml" } ) );
        var reopened = ReopenAfterClosing( studio, "versioned-open-documents.bookproof" );
        Assert.True( Tabs( reopened ).SequenceEqual( new[] { "second.xhtml", "book.xhtml" } ) && reopened.State.OpenDocuments[ BookSide.Revision ].SequenceEqual( new[] { "nav.xhtml", css, "book.xhtml" } ) );
        reopened.ActivateBookSource( BookSide.Revision, "nav.xhtml" );
        Pump( reopened.RefreshLiveAsync() );
        Assert.True( Tabs( reopened ).SequenceEqual( new[] { "nav.xhtml", css, "book.xhtml" } ) && reopened.Views[ BookSide.Revision ].Editors[ "nav.xhtml" ].SelectionStart == 12 && reopened.Views[ BookSide.Revision ].Editors[ "nav.xhtml" ].SelectionLength == 4 && bytes.All( r => reopened.Session.Project.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
        Pump( reopened.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
        Assert.True( Tabs( reopened ).SequenceEqual( new[] { "book.xhtml", "second.xhtml" } ) && reopened.State.OpenDocuments[ BookSide.Original ].SequenceEqual( new[] { "second.xhtml", "book.xhtml" } ) );
        reopened.CloseTestSession();
        return;
        string[] Tabs( StudioWindow window ) => [ .. window.State.OpenDocumentPathsFor( window.State.ActiveSide, window.Session.BookFor( window.State.ActiveSide )! ) ];
    }

    [ AvaloniaFact( DisplayName = "Accessible command names identify active Code Design and Split independently of tooltips and name focused source owners" ) ]
    public void AccessibleCommandNamesIdentifyActiveCodeDesign()
    {
        var studio = OpenStudio();
        Assert.True( new[] { "view-code", "view-design", "view-split" }.SelectMany( id => studio.Commands[ id ] ).All( control => !AutomationProperties.GetName( control )!.Contains( "(active)" ) ) );
        Pump( studio.LoadBookAsync( BookSide.Original, NavigationBook() ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
        foreach ( var view in new[] { EditorView.Code, EditorView.Split, EditorView.Design } )
        {
            Pump( studio.ExecuteAsync( "view-" + view.ToString().ToLowerInvariant() ) );
            foreach ( var candidate in new[] { EditorView.Code, EditorView.Split, EditorView.Design } )
            {
                foreach ( var control in studio.Commands[ "view-" + candidate.ToString().ToLowerInvariant() ].OfType<Button>() )
                {
                    ToolTip.SetTip( control, null );
                    var peer = ControlAutomationPeer.CreatePeerForElement( control );
                    Assert.True( peer.GetName() == candidate + " view" + ( candidate == view ? " (active)" : "" ) && peer.GetHelpText().Contains( "preserve drafts" ) && peer.GetHelpText().Contains( "Active view." ) == ( candidate == view ) );
                }
            }
            if ( view == EditorView.Design )
            {
                continue;
            }

            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var editorPeer = ControlAutomationPeer.CreatePeerForElement( editor );
            var area = ControlAutomationPeer.CreatePeerForElement( editor.TextArea );
            Assert.True( editorPeer.GetName() == "Revision source code · book.xhtml · Editable draft" && area.GetName() == editorPeer.GetName() );
        }
        studio.ActivateBookSource( BookSide.Original, "book.xhtml" );
        Execute( studio, "view-code" );
        Assert.Contains( "Read-only", ControlAutomationPeer.CreatePeerForElement( studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ] ).GetName(), StringComparison.Ordinal );
        ShowSampleScanThreeWay( studio, "accessible-scan.pdf" );
        Assert.True( new[] { "view-code", "view-design", "view-split" }.SelectMany( id => studio.Commands[ id ] ).All( control => !control.IsVisible && !AutomationProperties.GetName( control )!.Contains( "(active)" ) ) );
    }

    [ AvaloniaFact( DisplayName = "Accessible icon commands retain meaningful automation peer names with tooltips removed across ribbon panels and live PDF controls" ) ]
    public void IconCommandsKeepAccessibleNames()
    {
        var studio = StartupDemo();
        Execute( studio, "three-way" );
        var count = 0;
        foreach ( var theme in new[] { "theme-light", "theme-dark" } )
        {
            foreach ( var index in Enumerable.Range( 1, studio.Ribbon.Items.Count - 1 ) )
            {
                Pump( studio.ExecuteAsync( theme ) );
                studio.Ribbon.SelectedIndex = index;
                studio.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                var commands = studio.Commands.Values.SelectMany( controls => controls ).OfType<Button>().ToHashSet();
                foreach ( var button in studio.GetVisualDescendants().OfType<Button>().Where( button => commands.Contains( button ) && button.GetVisualDescendants().OfType<Path>().Any() ) )
                {
                    ToolTip.SetTip( button, null );
                    var peer = ControlAutomationPeer.CreatePeerForElement( button );
                    var name = peer.GetName();
                    Assert.True( !string.IsNullOrWhiteSpace( name ) && name.Length >= 3, $"Unnamed icon command {button.Tag ?? button.Name ?? button.GetType().Name}" );
                    count ++;
                }
            }
        }

        Assert.True( count >= 40, "Too few live icon controls were audited" );
    }

    [ AvaloniaFact( DisplayName = "Document states expose active sources read-only roles and dirty invalid drafts without changing inputs or losing selection" ) ]
    public void DocumentStatesExposeActiveSourcesReadOnlyRoles()
    {
        var ( studio, original, _, bytes ) = OpenNavigationPair();
        ShowOriginalBookInCode( studio );
        Execute( studio, "view-code" );
        studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ].TextArea.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True( Header( BookSide.Original ).Classes.Contains( "studio-active-source" ) && !Header( BookSide.Revision ).Classes.Contains( "studio-active-source" ) && Header( BookSide.Original ).Classes.Contains( "studio-read-only" ) );
        Assert.Contains( "Active source", AutomationProperties.GetHelpText( Header( BookSide.Original ) ), StringComparison.Ordinal );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        editor.TextArea.Focus();
        editor.Select( 12, 4 );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var source = buffer.Draft;
        studio.Session.UpdateDraft( buffer, source + "<!-- visible draft -->" );
        var tab = studio.DocumentTabs.Items.OfType<TabItem>().Single( item => item.Tag is BookSide.Revision );
        Assert.True( tab.Classes.Contains( "studio-draft" ) && ( ( TextBlock ) tab.Header! ).Text!.EndsWith( " ●", StringComparison.Ordinal ) && AutomationProperties.GetHelpText( tab )!.Contains( "Unapplied draft" ) );
        var sibling = WriteDraft( studio, "second.xhtml", "<invalid" );
        Assert.True( Header( BookSide.Revision ).Classes.Contains( "studio-active-source" ) && Header( BookSide.Revision ).BorderThickness.Bottom == 2 && !Header( BookSide.Revision ).Classes.Contains( "studio-read-only" ),
            $"Active revision classes {string.Join( ",", Header( BookSide.Revision ).Classes )}, border {Header( BookSide.Revision ).BorderThickness}" );
        Assert.True( tab.Classes.Contains( "studio-draft" ) && AutomationProperties.GetHelpText( tab )!.Contains( "Invalid unapplied draft" ) );
        Execute( studio, "undo" );
        Assert.True( buffer.Draft == source && sibling.Draft == "<invalid" && tab.Classes.Contains( "studio-draft" ) && editor is { SelectionStart: 12, SelectionLength: 4 } );
        ShowSampleScanThreeWay( studio, "state-scan.pdf" );
        var pdf = studio.EditorHost.GetVisualDescendants().OfType<Border>().Single( item => item.Name == "StudioPdfSourceHeader" );
        Assert.True( pdf.Classes.Contains( "studio-active-source" ) && pdf.Classes.Contains( "studio-read-only" ) && !Header( BookSide.Revision ).Classes.Contains( "studio-active-source" ) );
        Assert.True( Preserved( original, bytes ) && sibling.Draft == "<invalid" && buffer.Draft == source );
        return;
        Border Header( BookSide side ) => SourceHeader( studio, side );
    }

    [ AvaloniaFact( DisplayName = "Document states keep keyboard focus selected tabs and hover distinct in both themes" ) ]
    public void DocumentStatesKeepKeyboardFocusSelectedTabs()
    {
        var studio = OpenRevision( NavigationBook() );
        foreach ( var theme in new[] { "theme-light", "theme-dark" } )
        {
            Pump( studio.ExecuteAsync( theme ) );
            foreach ( var text in studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>() )
            {
                foreach ( var run in text.Inlines?.OfType<Run>() ?? [] )
                {
                    if ( run.Background is null )
                    {
                        Assert.True( Equals( run.Foreground, text.Foreground ), $"Paper text color changed under {theme}: run {run.Foreground}, paragraph {text.Foreground}" );
                    }
                }
            }

            var tab = studio.DocumentTabs.Items.OfType<TabItem>().First();
            Assert.True( tab.Focus( NavigationMethod.Tab ) );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            var outline = tab.GetVisualDescendants().OfType<Border>().Single( border => border.Name == "FocusOutline" );
            var line = tab.GetVisualDescendants().OfType<Border>().Single( border => border.Name == "SelectionLine" );
            Assert.True( outline is { IsVisible: true, BorderThickness.Left: 2 } && line.IsVisible, "Keyboard focus outline and selected-tab line were not distinct" );
            var command = studio.Commands[ "search-everywhere" ].OfType<Button>().Single();
            Assert.True( command.Focus( NavigationMethod.Tab ) );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            Assert.True( command.BorderThickness.Left == 2 && !outline.IsVisible && line.IsVisible, "Moving keyboard focus removed selection or retained the old outline" );
            var other = studio.DocumentTabs.Items.OfType<TabItem>().Last();
            var point = other.TranslatePoint( new( other.Bounds.Width / 2, other.Bounds.Height / 2 ), studio )!.Value;
            studio.MouseMove( point );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            Assert.True( other is { IsPointerOver: true, IsSelected: false, Background: ISolidColorBrush }, "Hover did not remain separate from selection" );
            Settle( studio );
            foreach ( var visual in studio.GetVisualDescendants() )
            {
                visual.InvalidateVisual();
            }

            studio.InvalidateVisual();
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            SaveCapture( studio, "document-states-" + theme + ".png" );
        }
    }

    // Issue #181 (DIFF-14): comparison decorations stay apart from source and semantic formatting and are never
    // written as book markup; this protects that separation through source formatting, Save and EPUB export. Issue
    // #503 (TD-56): the project save and the EPUB export go through SaveAndExport, so renaming the temp folder
    // member to TempDirectory leaves no copied block.
    [ AvaloniaFact( DisplayName = "Comparison decorations remain view-only through source formatting semantic author markup Save and EPUB export" ) ]
    public void ComparisonDecorationsStayOutOfBook()
    {
        var studio = OpenStudio();
        var before = NavigationBook();
        var after = NavigationBook();
        const string author = "<p  id = 'author-underline' style = 'text-decoration: underline'>Author underline <s>author strike</s> <strong>author emphasis</strong></p>";
        var first = before.GetDocumentSource( "book.xhtml" ).Replace( "</body>", author + "</body>" );
        var second = first.Replace( "judgement of taste", "judgment of taste" );
        Pump( before.ReplaceDocumentSourceAsync( "book.xhtml", first ) );
        Pump( after.ReplaceDocumentSourceAsync( "book.xhtml", second ) );
        var original = Snapshot( before );
        Pump( studio.LoadBookAsync( BookSide.Original, before ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, after ) );
        ChangeProfile( studio, profile => profile with
        {
            AllowInlineStyles = true
        } );
        var runs = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().SelectMany( text => text.Inlines?.OfType<Run>() ?? [] ).ToArray();
        Assert.True( runs.Any( run => run.TextDecorations == TextDecorations.Strikethrough ) && runs.Any( run => run.TextDecorations == TextDecorations.Underline ) );
        var baseline = Snapshot( after );
        foreach ( var command in new[]
        {
            "theme-dark",
            "paper-theme",
            "view-split",
            "view-code",
            "view-design",
            "reviewed",
            "mode-edit",
            "mode-compare"
        } )
        {
            Pump( studio.ExecuteAsync( command ) );
        }

        Assert.True( !studio.Session.HasDrafts && baseline.All( r => studio.Session.Project.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ) && Preserved( before, original ),
            "A view or review command serialized decorations" );
        Execute( studio, "view-code" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var text = buffer.Draft;
        Execute( studio, "format-source" );
        Assert.True( buffer.Modified && buffer.Draft != text && buffer.Draft.Contains( "author-underline" ) && buffer.Draft.Contains( "text-decoration: underline" ) && buffer.Draft.Contains( "<s>author strike</s>" ) && buffer.Draft.Contains( "<strong>author emphasis</strong>" ) );
        var formatted = buffer.Draft;
        Execute( studio, "undo" );
        Assert.True( buffer.Draft == text );
        Execute( studio, "redo" );
        Assert.True( buffer.Draft == formatted );
        Execute( studio, "apply-drafts" );
        Assert.False( studio.Session.HasDrafts );
        var applied = Snapshot( studio.Session.Project.After! );
        foreach ( var command in new[]
        {
            "view-design",
            "theme-light",
            "paper-theme",
            "reviewed",
            "view-split"
        } )
        {
            Pump( studio.ExecuteAsync( command ) );
        }

        var ( restored, exported ) = SaveAndExport( studio, "decoration-isolation" );
        Assert.True( applied.Count == restored.After!.Resources.Count && applied.Count == exported.Resources.Count && applied.All( r => restored.After.Resources[ r.Key ].SequenceEqual( r.Value ) && exported.Resources[ r.Key ].SequenceEqual( r.Value ) && studio.Session.Project.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ),
            "Saved or exported book bytes contain view decorations" );
        Assert.True( original.All( r => before.Resources[ r.Key ].SequenceEqual( r.Value ) && restored.Before!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
        Assert.True( exported.GetDocumentSource( "book.xhtml" ).Contains( "text-decoration: underline" ) && exported.GetDocumentSource( "book.xhtml" ).Contains( "<s>author strike</s>" ) );
    }

    [ AvaloniaFact( DisplayName = "Comparison normalization options update checked states and actual committed diffs while preserving draft selections and source bytes" ) ]
    public void ComparisonNormalizationOptionsUpdateCheckedStates()
    {
        var studio = OpenStudio();
        var before = NavigationBook();
        var after = NavigationBook();
        var baseline = before.GetDocumentSource( "book.xhtml" );
        var changed = baseline.Replace( "judgement of taste", "judge\u00adment  of taste" );
        Assert.True( changed != baseline );
        Pump( after.ReplaceDocumentSourceAsync( "book.xhtml", changed ) );
        var original = Snapshot( before );
        Pump( studio.LoadBookAsync( BookSide.Original, before ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, after ) );
        Execute( studio, "view-code" );
        var list = Find<ListBox>( studio, "StudioChanges" );
        Assert.Equal( 0, list.ItemCount );
        var buffer = AppendToDraft( studio, "book.xhtml", "<!-- options preserve draft -->" );
        var other = WriteDraft( studio, "second.xhtml", "<invalid" );
        var draft = buffer.Draft;
        SelectRevisionCode( studio, "book.xhtml", 12, 4 );
        var scope = studio.State.Scope;
        var flow = studio.State.Flow;
        Assert.True( Option( "ignore-whitespace" ).IsChecked && Option( "ignore-soft-hyphens" ).IsChecked && !Option( "include-hidden" ).IsChecked && Option( "ignore-soft-hyphens" ).ToggleType == MenuItemToggleType.CheckBox );
        Option( "ignore-soft-hyphens" ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        PumpCommand( studio );
        Assert.Contains( "Custom", Find<MenuItem>( studio, "StudioComparisonOptions" ).Header!.ToString(), StringComparison.Ordinal );
        Assert.True( !studio.Session.Project.Options.IgnoreSoftHyphens && !Option( "ignore-soft-hyphens" ).IsChecked && list.ItemCount > 0 );
        Execute( studio, "ignore-soft-hyphens" );
        Assert.Equal( 0, list.ItemCount );
        Execute( studio, "ignore-whitespace" );
        Assert.True( !studio.Session.Project.Options.IgnoreWhitespace && !Option( "ignore-whitespace" ).IsChecked && list.ItemCount > 0 );
        Execute( studio, "ignore-whitespace" );
        Assert.True( list.ItemCount == 0 && Option( "ignore-whitespace" ).IsChecked );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( editor is { SelectionStart: 12, SelectionLength: 4 } && buffer.Draft == draft && other is { Draft: "<invalid", Modified: true } && before.Resources.All( r => r.Value.SequenceEqual( original[ r.Key ] ) ) && after.GetDocumentSource( "book.xhtml" ) == changed && studio.State.Scope == scope && studio.State.Flow == flow );
        var help = AutomationProperties.GetHelpText( Find<MenuItem>( studio, "StudioComparisonOptions" ) )!;
        Assert.True( help.Contains( "Ignore whitespace: On" ) && help.Contains( "Ignore soft hyphens: On" ) && help.Contains( "pending drafts are not compared" ) && help.Contains( "Hidden text: Excluded" ) );
        Assert.Contains( "U+00AD", AutomationProperties.GetHelpText( Option( "ignore-soft-hyphens" ) ), StringComparison.Ordinal );
        return;
        MenuItem Option( string command ) => ComparisonOption( studio, command );
    }

    [ AvaloniaFact( DisplayName = "Comparison, Find, Explorer and review labels come from the UI catalog and one command table" ) ]
    public void LabelsComeFromCatalog()
    {
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        var options = Find<MenuItem>( studio, "StudioComparisonOptions" );
        foreach ( var ( command, label, caption ) in new[]
        {
            ( "compare-notes", ReviewText.FootnotesAndEndnotes, ReviewText.OptionsNotes ),
            ( "compare-all", ReviewText.MainTextAndFootnotes, ReviewText.OptionsAllText ),
            ( "compare-main", ReviewText.MainText, ControlsText.Options2 )
        } )
        {
            Assert.True( Option( command ).Header as string == label );
            Execute( studio, command );
            Assert.True( options.Header as string == caption + " ▾", "Scope caption for " + command + " was " + options.Header );
            Assert.True( new[] { "compare-main", "compare-notes", "compare-all" }.All( other => Option( other ).IsChecked == ( other == command ) ) );
        }

        foreach ( var ( command, label, help ) in new[]
        {
            ( "ignore-whitespace", ReviewText.IgnoreWhitespace, ReviewText.IgnoreWhitespaceHelp ),
            ( "ignore-soft-hyphens", ReviewText.IgnoreSoftHyphens, ReviewText.IgnoreSoftHyphensHelp ),
            ( "include-hidden", ReviewText.IncludeHiddenText, ReviewText.IncludeHiddenTextHelp )
        } )
        {
            Assert.True( Option( command ).Header as string == label && AutomationProperties.GetHelpText( Option( command ) ) == help );
        }

        Execute( studio, "include-hidden" );
        Assert.True( options.Header as string == ControlsText.Options2 + ReviewText.CustomOptionsSuffix + " ▾" );
        Assert.True( AutomationProperties.GetHelpText( options ) == UiText.Format( ReviewText.ComparisonOptionsSummary, ReviewText.MainText, ControlsText.On, ControlsText.On, ReviewText.Included ) );
        Execute( studio, "include-hidden" );

        Assert.True( Find<MenuItem>( studio, "StudioFindMatchCase" ).Header as string == NavigationText.MatchCase && Find<MenuItem>( studio, "StudioFindRegex" ).Header as string == NavigationText.RegularExpressionDotNet );
        Assert.True( AutomationProperties.GetHelpText( Find<Button>( studio, "StudioFindOptions" ) )!.Contains( SourceSearch.RegexTimeout.TotalMilliseconds + " ms", StringComparison.Ordinal ),
            "Find help diverged from the regex timeout" );

        var nodes = Find<TreeView>( studio, "StudioBookTree" ).GetLogicalDescendants().OfType<TreeViewItem>().Select( item => item.Header as string ?? "" ).ToArray();
        Assert.Contains( nodes, header => header.StartsWith( BookSide.Original + " · ", StringComparison.Ordinal ) && header.EndsWith( NavigationText.ReadOnlySuffix, StringComparison.Ordinal ) );
        Assert.True( nodes.Any( header => header.StartsWith( NavigationText.PackageAndNavigation + " (", StringComparison.Ordinal ) ) && nodes.Any( header => header.StartsWith( NavigationText.TextResources + " (", StringComparison.Ordinal ) ) );

        var reviewed = studio.Commands[ "reviewed" ].OfType<Button>().First();
        Assert.True( AutomationProperties.GetName( reviewed ) == ReviewText.MarkReviewed );
        Execute( studio, "reviewed" );
        Assert.True( AutomationProperties.GetName( reviewed ) == ReviewText.MarkPending, "Review toggle did not offer the pending state" );

        string[] tones = [ "studio-accent-command", "studio-success-command", "studio-danger-command" ];
        Assert.True( Toned( "reviewed", tones[ 0 ] ) && Toned( "accept", tones[ 1 ] ) && Toned( "open-pdf", tones[ 2 ] ) && Toned( "export" ),
            "A placed command lost or gained the tone of its definition" );
        return;

        MenuItem Option( string command ) => ComparisonOption( studio, command );

        bool Toned( string command, params string[] expected )
        {
            var buttons = studio.Commands[ command ].OfType<Button>().ToArray();
            return buttons.Length > 0 && buttons.All( button => button.Classes.Intersect( tones ).SequenceEqual( expected ) );
        }
    }

    // Introduced by 2cdf9ebe "Wire explicit persistent semantic comparison options" (no issue cited):
    // normalization, hidden content and footnote scope stay explicit, independent and portable through a saved
    // project. Issue #503 (TD-56): the save, close and reopen call ReopenAfterClosing, so renaming the temp folder
    // member to TempDirectory leaves no copied block.
    [ AvaloniaFact( DisplayName = "Comparison normalization hidden content and footnote scope stay explicit independent and portable" ) ]
    public void NormalizationScopesStayExplicit()
    {
        var studio = OpenStudio();
        var before = NavigationBook();
        var after = NavigationBook();
        var source = before.GetDocumentSource( "book.xhtml" );
        var first = source.Replace( "</head>", "<style>.comparison-hidden{display:none}</style></head>" ).Replace( "</body>", "<p class='comparison-hidden'>Hidden original</p><script>ignored original</script></body>" );
        var second = first.Replace( "Hidden original", "Hidden revision" ).Replace( "ignored original", "ignored revision" );
        Pump( before.ReplaceDocumentSourceAsync( "book.xhtml", first ) );
        Pump( after.ReplaceDocumentSourceAsync( "book.xhtml", second ) );
        Pump( studio.LoadBookAsync( BookSide.Original, before ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, after ) );
        var list = Find<ListBox>( studio, "StudioChanges" );
        Assert.Equal( 0, list.ItemCount );
        Execute( studio, "include-hidden" );
        Assert.True( studio.Session.Project.Options.IncludeHidden && MenuChecked( studio, "include-hidden" ) && list.ItemCount > 0 && list.Items.OfType<TextChange>().All( change => !change.BeforeText.Contains( "ignored" ) && !change.AfterText.Contains( "ignored" ) ) );
        Execute( studio, "compare-notes" );
        Assert.True( studio.Session.Project.Options is { Scope: TextScope.Footnotes, IncludeHidden: true } && list.ItemCount == 0 );
        Execute( studio, "compare-all" );
        Assert.True( list.ItemCount > 0 && studio.Session.Project.Options.IncludeHidden );
        Execute( studio, "ignore-whitespace", "ignore-soft-hyphens" );
        var expected = studio.Session.Project.Options;
        var reopened = ReopenAfterClosing( studio, "comparison-normalization.bookproof" );
        Assert.True( reopened.Session.Project.Options == expected && MenuChecked( reopened, "include-hidden" ) && CommandMenuItems( reopened, "ignore-whitespace" ).All( item => !item.IsChecked ) && !MenuChecked( reopened, "ignore-soft-hyphens" ) && Find<ListBox>( reopened, "StudioChanges" ).ItemCount > 0 );
    }

    [ AvaloniaFact( DisplayName = "Comparison normalization unavailable inputs retain options without dirtying the empty workspace" ) ]
    public void ComparisonNormalizationUnavailableInputsRetainOptions()
    {
        var studio = OpenStudio( "edit" );
        var expected = studio.Session.Project.Options;
        foreach ( var command in new[] { "ignore-whitespace", "ignore-soft-hyphens", "include-hidden" } )
        {
            Assert.True( CommandMenuItems( studio, command ).All( item => !item.IsEnabled ) );
            Pump( studio.ExecuteAsync( command ) );
            Assert.True( studio.Session.Project.Options == expected && !studio.Session.Dirty && studio.GlobalStatus.Text!.Contains( "Open an original and revision" ) );
        }
    }

    [ AvaloniaFact( DisplayName = "Source pane identities show independent files and persistent readable roles across both sources renderers and PDF" ) ]
    public void SourcePaneIdentitiesShowIndependentFiles()
    {
        var studio = OpenStudio();
        var original = NavigationBook();
        var revision = NavigationBook();
        var baseline = Snapshot( original );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, revision ) );
        Execute( studio, "sync-manual" );
        foreach ( var command in new[] { "view-code", "view-split", "view-design" } )
        {
            Pump( studio.ExecuteAsync( command ) );
            Assert.True( Label( BookSide.Original, "Role" ).Text == "Read-only" && Label( BookSide.Revision, "Role" ).Text == "Editable" && ShownResource( Label( BookSide.Original, "File" ) ) == "book.xhtml" && ShownResource( Label( BookSide.Revision, "File" ) ) == "book.xhtml" );
            Assert.True( AutomationProperties.GetName( Heading( BookSide.Original ) ) == $"Original · {original.Name} · book.xhtml · Read-only" && AutomationProperties.GetHelpText( Heading( BookSide.Revision ) )!.Contains( "revision draft" ) );
        }
        studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
        Pump( studio.RefreshLiveAsync( false ) );
        Assert.True( ShownResource( Label( BookSide.Revision, "File" ) ) == "second.xhtml" && ShownResource( Label( BookSide.Original, "File" ) ) == "book.xhtml" );
        var buffer = AppendToDraft( studio, "second.xhtml", "<!-- roles retain draft -->" );
        var draft = buffer.Draft;
        studio.PdfPages.Renderer = new PdfPageCache( studio.Options.Pdf, ( _, page ) => PdfPng( 80 + page ) );
        var bytes = SampleBytes( "source.pdf" );
        Pump( studio.LoadLivePdfAsync( bytes, "identity-scan.pdf" ) );
        Execute( studio, "three-way" );
        Assert.True( studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Count( item => item.Classes.Contains( "studio-source-role" ) ) == 3 && ShownResource( Label( BookSide.Revision, "File" ) ) == "second.xhtml" && ShownResource( Label( BookSide.Original, "File" ) ) == "book.xhtml" );
        foreach ( var theme in new[] { "theme-light", "theme-dark" } )
        {
            Pump( studio.ExecuteAsync( theme ) );
            ResizeStudio( studio, 980 );
            // Roles such as Draft are shorter than Read-only, so the check compares each role with its own text width.
            foreach ( var role in studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Where( item => item.Classes.Contains( "studio-source-role" ) ) )
            {
                Assert.True( role.IsEffectivelyVisible && role.Bounds.Width + 0.5 >= NaturalTextWidth( role ) && role.Bounds.Height > 10, $"The {role.Text} role was clipped at minimum width" );
            }

            SaveCapture( studio, "source-identities-" + theme + ".png" );
        }
        Assert.True( buffer.Draft == draft && buffer.Modified && Preserved( original, baseline ) && studio.Session.Project.PdfContent.SequenceEqual( bytes ) );
        return;
        TextBlock Label( BookSide side, string suffix ) => studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Single( item => item.Name == $"Studio{side}Source{suffix}" );
        Border Heading( BookSide side ) => studio.EditorHost.GetVisualDescendants().OfType<Border>().Single( item => item.Name == $"Studio{side}SourceHeader" );
    }

    [ AvaloniaFact( DisplayName = "Source pane Revision metadata and CSS resources are editable and identities survive repeated pane rebuilds" ) ]
    public void SourcePanesKeepIdentityAcrossRebuilds()
    {
        var ( book, path ) = NavigationBookWithStylesheet();
        var studio = OpenBooks( NavigationBook(), book );
        studio.ActivateBookSource( BookSide.Revision, path );
        Pump( studio.RefreshLiveAsync( false ) );
        var source = studio.Views[ BookSide.Revision ].Editors[ path ];
        Assert.True( !source.IsReadOnly && studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Single( item => item.Name == "StudioRevisionSourceRole" ).Text == ControlsText.Editable );
        foreach ( var resource in new[] { "book.xhtml", "second.xhtml", book.PackagePath!, "book.xhtml" } )
        {
            studio.ActivateBookSource( BookSide.Revision, resource );
            Pump( studio.RefreshLiveAsync( false ) );
            Assert.True( studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Single( item => item.Name == "StudioRevisionSourceFile" ).Text!.EndsWith( resource, StringComparison.Ordinal ) && studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Single( item => item.Name == "StudioRevisionSourceRole" ).Text == ControlsText.Editable );
        }
    }

    // #745. Verify the resized side and bottom panels after returning from Edit on Windows.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Workspace layouts preserve valid and invalid drafts selections source views and custom panel slots" ) ]
    public void WorkspaceLayoutsKeepDraftsAndViews()
    {
        var ( studio, original, _, bytes ) = OpenNavigationPair();
        ShowOriginalBookInCode( studio );
        Execute( studio, "view-split" );
        var buffer = AppendToDraft( studio, "book.xhtml", "<!-- layout draft -->" );
        var sibling = WriteDraft( studio, "second.xhtml", "<invalid" );
        var draft = buffer.Draft;
        var version = studio.Session.ChangeVersion;
        var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        source.Select( 15, 5 );
        source.TextArea.Focus();
        studio.State.NavigatorPinned = studio.State.InspectorPinned = true;
        studio.State.TwoWayPaneWeights = [ .35, .65 ];
        studio.State.StackedSplits[ BookSide.Revision ] = true;
        studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio = .4;
        studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom = 1.3;
        studio.Body.ColumnDefinitions[ 0 ].Width = new( 300 );
        studio.Body.ColumnDefinitions[ 4 ].Width = new( 280 );
        var host = ( Grid ) studio.DocumentHost.Content!;
        host.RowDefinitions[ StudioWindow.DocumentToolRow ].Height = new( 220 );
        Find<TabControl>( studio, "StudioNavigator" ).SelectedIndex = 1;
        Find<TabControl>( studio, "StudioInspectorTabs" ).SelectedIndex = 2;
        Find<TabControl>( studio, "StudioToolTabs" ).SelectedIndex = 2;
        studio.Ribbon.SelectedItem = studio.Ribbon.Items.OfType<TabItem>().Single( item => Equals( item.Tag, StudioRibbonTab.Epub ) );
        host.RowDefinitions[ StudioWindow.DocumentToolRow ].Height = new( 220 );
        Execute( studio, "layout-save" );
        var saved = studio.State.LayoutPresets[ WorkspaceLayoutKind.Compare ];
        Assert.True( saved is { Tools: { NavigatorWidth: 300, InspectorWidth: 280, BottomHeight: 220, ToolTab: BottomTool.Find }, RibbonTab: StudioRibbonTab.Epub } && saved.Sources[ BookSide.Original ].Editor == EditorView.Code && saved.Sources[ BookSide.Revision ].Editor == EditorView.Split,
            $"Saved tools {saved.Tools.NavigatorWidth}/{saved.Tools.InspectorWidth}/{saved.Tools.BottomHeight}/tab{saved.Tools.ToolTab}, sources {saved.Sources[ BookSide.Original ].Editor}/{saved.Sources[ BookSide.Revision ].Editor}" );
        Execute( studio, "layout-edit" );
        Assert.True( studio.State.Mode == WorkMode.Edit && !studio.BottomHost.IsVisible && host.RowDefinitions[ StudioWindow.DocumentToolRow ].Height.Value == 0 && host.RowDefinitions[ StudioWindow.DocumentToolDividerRow ].Height.Value == 0 && Find<TabControl>( studio, "StudioNavigator" ).SelectedIndex == 1 );
        Execute( studio, "layout-compare" );
        Assert.True( studio.State is { Mode: WorkMode.Compare, ThreeWay: false, NavigatorPinned: true, InspectorPinned: true } && studio.Body.ColumnDefinitions[ 0 ].Width.Value == 300 && studio.Body.ColumnDefinitions[ 4 ].Width.Value == 280 && studio.BottomHost.IsVisible && host.RowDefinitions[ StudioWindow.DocumentToolRow ].Height.Value == 220 && studio.State.RibbonTab == StudioRibbonTab.Epub );
        Assert.True( Find<TabControl>( studio, "StudioInspectorTabs" ).SelectedIndex == 2 && Find<TabControl>( studio, "StudioToolTabs" ).SelectedIndex == 2 && studio.State.TwoWayPaneWeights.SequenceEqual( new[] { .35, .65 } ) && studio.State.StackedSplits[ BookSide.Revision ] && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio == .4 && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom == 1.3 );
        source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( source is { SelectionStart: 15, SelectionLength: 5 }, "Code selection changed across layout presets" );
        Assert.True( buffer.Draft == draft && buffer.Modified && sibling is { Draft: "<invalid", Modified: true } && Preserved( original, bytes ) && studio.Session.ChangeVersion == version + 1, "Layout applied or changed book drafts" );
        SaveLaidOutCapture( studio, "win19-745-restored-panels.png" );
        ResizeStudio( studio, 980 );
        Assert.True( studio.Body.ColumnDefinitions[ 0 ].Width.Value + studio.Body.ColumnDefinitions[ 4 ].Width.Value <= 478.01 && studio.EditorHost.Bounds.Width >= 470, "Pinned panels starved the editor" );
    }

    // #709. The task pages take the installed header slots in the comparison workspace. The print pages (#442)
    // and Validation (#470) keep their installed slots. A saved layout must still select by tag (d0a1a0f6).
    [ AvaloniaFact( DisplayName = "Workspace tabs carry typed identities so saved layouts restore the same inspector ribbon and tool tabs after reordering" ) ]
    public void WorkspaceTabsCarryTypedIdentities()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        Execute( studio, "workspace-compare" );
        var inspector = Find<TabControl>( studio, "StudioInspectorTabs" );
        var tools = Find<TabControl>( studio, "StudioToolTabs" );
        Assert.True( inspector.Items.OfType<TabItem>().Select( tab => tab.Tag ).SequenceEqual( Enum.GetValues<InspectorTab>().Cast<object>() ) );
        Assert.True( studio.Ribbon.Items.OfType<TabItem>().Take( 18 ).Select( tab => tab.Tag ).SequenceEqual( new object[]
        {
            StudioRibbonTab.Home,
            StudioRibbonTab.Compare,
            StudioRibbonTab.Styles,
            StudioRibbonTab.Design,
            StudioRibbonTab.Insert,
            StudioRibbonTab.References,
            StudioRibbonTab.Epub,
            StudioRibbonTab.Structure,
            StudioRibbonTab.Proofing,
            StudioRibbonTab.PageLayout,
            StudioRibbonTab.Typesetting,
            StudioRibbonTab.Preparation,
            StudioRibbonTab.BookMatter,
            StudioRibbonTab.PrintOutput,
            StudioRibbonTab.Validation,
            StudioRibbonTab.Format,
            StudioRibbonTab.Workspace,
            StudioRibbonTab.View
        } ) );
        Assert.True( tools.Items.OfType<TabItem>().Select( tab => tab.Tag as string ).SequenceEqual( Enum.GetValues<BottomTool>().Select( WorkspaceTabs.PaneId ) ) );
        var css = inspector.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, InspectorTab.Css ) );
        var compare = studio.Ribbon.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, StudioRibbonTab.Compare ) );
        inspector.Items.Remove( css );
        inspector.Items.Insert( 0, css );
        inspector.SelectedItem = css;
        studio.Ribbon.Items.Remove( compare );
        studio.Ribbon.Items.Insert( 0, compare );
        studio.Ribbon.SelectedItem = compare;
        Assert.Equal( StudioRibbonTab.Compare, studio.State.RibbonTab );
        Execute( studio, "layout-save" );
        var saved = studio.State.LayoutPresets[ WorkspaceLayoutKind.Compare ];
        Assert.True( saved.Tools.InspectorTab == InspectorTab.Css && saved.RibbonTab == StudioRibbonTab.Compare, $"Saved {saved.Tools.InspectorTab}/{saved.RibbonTab}" );
        inspector.SelectedIndex = 1;
        studio.Ribbon.SelectedIndex = 1;
        Execute( studio, "layout-edit" );
        Execute( studio, "layout-compare" );
        Assert.True( ReferenceEquals( inspector.SelectedItem, css ) && ReferenceEquals( studio.Ribbon.SelectedItem, compare ) && studio.State.RibbonTab == StudioRibbonTab.Compare );
    }

    [ AvaloniaFact( DisplayName = "Workspace layouts restore PDF slots reset without deleting presets and reopen saved tools without moving scan data" ) ]
    public void WorkspaceLayoutsRestorePdfSlots()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        var bytes = SampleBytes( "source.pdf" );
        studio.PdfPages.Renderer = new PdfPageCache( studio.Options.Pdf, ( _, page ) => PdfPng( 80 + page ) );
        Pump( studio.LoadLivePdfAsync( bytes, "layout.pdf" ) );
        Execute( studio, "sync-manual", "layout-pdf" );
        Assert.True( studio.State is { ThreeWay: true, InspectorHidden: true } );
        studio.State.InspectorHidden = false;
        studio.State.InspectorPinned = true;
        studio.State.ThreeWayPaneWeights = [ .25, .45, .3 ];
        studio.State.PdfView.NightColors = true;
        Execute( studio, "view-code", "pdf-zoom-in" );
        var zoom = studio.State.PdfView.Zoom;
        Find<TabControl>( studio, "StudioToolTabs" ).SelectedIndex = 1;
        var host = ( Grid ) studio.DocumentHost.Content!;
        host.RowDefinitions[ StudioWindow.DocumentToolRow ].Height = new( 210 );
        Execute( studio, "layout-save" );
        var page = studio.Session.Project.PdfPage;
        Execute( studio, "layout-reset" );
        Assert.True( studio.State is { ThreeWay: true, InspectorHidden: true, InspectorPinned: false } && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Editor == EditorView.Design && studio.State.LayoutPresets.ContainsKey( WorkspaceLayoutKind.PdfCompare ) );
        Execute( studio, "layout-pdf" );
        Assert.True( studio.State is { InspectorHidden: false, InspectorPinned: true } && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Editor == EditorView.Code && studio.State.ThreeWayPaneWeights.SequenceEqual( new[] { .25, .45, .3 } ) && host.RowDefinitions[ StudioWindow.DocumentToolRow ].Height.Value == 210 && studio.State.PdfView.Zoom == zoom && studio.State.PdfView.NightColors && studio.Session.Project.PdfPage == page && studio.Session.Project.PdfContent.SequenceEqual( bytes ),
            $"PDF restored hidden={studio.State.InspectorHidden}, pinned={studio.State.InspectorPinned}, source={studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Editor}, weights={string.Join( ",", studio.State.ThreeWayPaneWeights )}, tools={host.RowDefinitions[ StudioWindow.DocumentToolRow ].Height.Value}, zoom={studio.State.PdfView.Zoom}, night={studio.State.PdfView.NightColors}, page={studio.Session.Project.PdfPage}/{page}" );
        var path = System.IO.Path.Combine( TempDirectory, "saved-workspace-layout.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        studio.CloseTestSession();
        var reopened = OpenStudio( "edit" );
        reopened.PdfPages.Renderer = new PdfPageCache( reopened.Options.Pdf, ( _, p ) => PdfPng( 80 + p ) );
        Pump( reopened.LoadProjectLiveAsync( path ) );
        Assert.True( reopened.State is { ThreeWay: true, LayoutPresets.Count: 1, InspectorPinned: true, InspectorHidden: false } && Find<TabControl>( reopened, "StudioToolTabs" ).SelectedIndex == 1 && ( ( Grid ) reopened.DocumentHost.Content! ).RowDefinitions[ StudioWindow.DocumentToolRow ].Height.Value == 210 && reopened.State.PdfView.Zoom == zoom && reopened.State.PdfView.NightColors && reopened.Session.Project.PdfContent.SequenceEqual( bytes ) );
        Execute( reopened, "layout-edit" );
        Assert.False( reopened.BottomHost.IsVisible );
        Execute( reopened, "focus-find" );
        Assert.True( reopened.BottomHost.IsVisible && ( ( Grid ) reopened.DocumentHost.Content! ).RowDefinitions[ StudioWindow.DocumentToolRow ].Height.Value >= 240 && ( ( Grid ) reopened.DocumentHost.Content! ).RowDefinitions[ StudioWindow.DocumentToolDividerRow ].Height.Value == 5 );
    }

    // #709: opening Find in a short workspace must leave room for the book without undoing a manual resize.
    [ AvaloniaFact( DisplayName = "Find shares a short document area and respects a taller bottom panel" ) ]
    public void FindInShortWorkspace()
    {
        // The layout needs a book. Without one it is refused, and Find is already open at its full height.
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "layout-edit" );
        Assert.False( studio.BottomHost.IsVisible );
        studio.DocumentHost.Height = 440;
        studio.UpdateLayout();
        var document = ( Grid ) studio.DocumentHost.Content!;
        var tools = document.RowDefinitions[ StudioWindow.DocumentToolRow ];
        Execute( studio, "focus-find" );
        Assert.True( studio.BottomHost.IsVisible );
        Assert.Equal( 220, tools.Height.Value );
        tools.Height = new( 260 );
        Execute( studio, "focus-find" );
        Assert.Equal( 260, tools.Height.Value );
    }

    [ AvaloniaFact( DisplayName = "Workspace layouts explain unavailable sources and keep empty and revision-only workspaces safe" ) ]
    public void WorkspaceLayoutsExplainUnavailableSources()
    {
        var studio = OpenStudio( "edit" );
        Execute( studio, "layout-pdf" );
        Assert.True( !studio.State.ThreeWay && studio.GlobalStatus.Text!.Contains( "Open original, revision and PDF" ) );
        Execute( studio, "layout-save" );
        Assert.True( studio.State.LayoutPresets.Count == 0 && studio.GlobalStatus.Text!.Contains( "Open a book source" ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
        Execute( studio, "layout-edit", "layout-save", "layout-reset" );
        Assert.True( studio.State.Mode == WorkMode.Edit && studio.State.LayoutPresets.ContainsKey( WorkspaceLayoutKind.Edit ) && !studio.BottomHost.IsVisible );
    }

    [ AvaloniaFact( DisplayName = "Shared UI palette themes primary actions and style errors while preserving author colors preview paper and CSS" ) ]
    public void SharedUiPaletteThemesPrimaryActions()
    {
        var ( studio, book ) = OpenEditNavigationRevision();
        var buffer = AppendToDraft( studio, "book.xhtml", "<!-- keep draft -->" );
        var draft = buffer.Draft;
        var bytes = Snapshot( book );
        var style = BookStyles.Defaults[ 0 ] with
        {
            Properties = new()
            {
                [ "font-size" ] = "12pt",
                [ "color" ] = "#203040",
                [ "background-color" ] = "#f4ecd8"
            }
        };
        StyleEditorDialog editor = new( style );
        var dialog = new DialogViewWindow( editor );
        dialog.Show( studio );
        var expected = editor.Candidate!.Css;
        var preview = Find<TextBlock>( dialog, "StyleVisualPreview" );
        var paper = Find<Border>( dialog, "StylePreviewPaper" );
        var error = Find<TextBlock>( dialog, "StyleError" );
        var apply = Find<Button>( dialog, "StyleApply" );
        var color = Find<TextBox>( dialog, "Style-color" );
        foreach ( var ( preference, name ) in new[]
                 {
                     ( AppearancePreference.Light, "light" ),
                     ( AppearancePreference.Dark, "dark" )
                 } )
        {
            StudioAppearance.Show( preference );
            Dispatcher.UIThread.RunJobs();
            dialog.UpdateLayout();
            color.Text = "#203040";
            Dispatcher.UIThread.RunJobs();
            Assert.True( editor.Candidate!.Css == expected && SolidColor( preview.Foreground ) == Color.Parse( "#203040" ) && SolidColor( preview.Background ) == Color.Parse( "#f4ecd8" ) );
            Assert.True( SolidColor( paper.Background ) == SolidColor( ( IBrush ) studio.FindResource( "Studio.Document.LightPaper" )! ) && SolidColor( paper.BorderBrush ) == SolidColor( ( IBrush ) studio.FindResource( "Studio.Document.LightEdge" )! ) );
            Assert.True( SolidColor( apply.Background ) == SolidColor( ( IBrush ) studio.FindResource( studio.ActualThemeVariant, "Studio.PrimaryBackground" )! ) && SolidColor( apply.Foreground ) == SolidColor( ( IBrush ) studio.FindResource( studio.ActualThemeVariant, "Studio.OnPrimary" )! ) );
            color.Text = "not-a-color";
            Dispatcher.UIThread.RunJobs();
            Assert.True( editor.Candidate is null && !apply.IsEnabled && !string.IsNullOrWhiteSpace( error.Text ) && SolidColor( error.Foreground ) == SolidColor( ( IBrush ) studio.FindResource( studio.ActualThemeVariant, "Studio.Danger" )! ) );
            SaveCapture( dialog, "shared-style-palette-" + name + ".png" );
        }
        color.Text = "";
        Dispatcher.UIThread.RunJobs();
        Assert.True( SolidColor( preview.Foreground ) == SolidColor( ( IBrush ) studio.FindResource( "Studio.Document.LightInk" )! ) && !editor.Candidate!.Properties.ContainsKey( "color" ) );
        Assert.True( buffer.Draft == draft && Preserved( book, bytes ) );
        dialog.Close();
        StudioAppearance.Show( AppearancePreference.Light );
    }

    [ AvaloniaFact( DisplayName = "Shared UI palette reaches detached docking headers and real unsaved-project dialogs through live theme changes" ) ]
    public void SharedUiPaletteReachesDetachedDockingHeaders()
    {
        var host = Track( new Window
        {
            Width = 900,
            Height = 650,
            Classes = { "studio" }
        } );
        var container = new Grid();
        host.Content = container;
        var content = new TextBox
        {
            Text = "Retained floating content"
        };
        var workspace = DockTools( host, container, ( "theme-pane", "Theme panel", content ) );
        host.Show();
        workspace.Float( "theme-pane" );
        var floating = workspace.FloatingWindow( "theme-pane" )!;
        var header = ( ( DockPanel ) floating.Content! ).Children.OfType<Border>().Single();
        var studio = OpenStudio( "edit" );
        var task = new StudioChoices().UnsavedProjectAsync( studio );
        var unsaved = studio.OwnedWindows.Single( window => window.Name == "StudioUnsavedDialog" );
        foreach ( var preference in LightAndDarkThemes )
        {
            StudioAppearance.Show( preference );
            Dispatcher.UIThread.RunJobs();
            Assert.True( floating.Classes.Contains( "studio" ) && unsaved.Classes.Contains( "studio" ) && SolidColor( header.Background ) == SolidColor( ( IBrush ) studio.FindResource( studio.ActualThemeVariant, "Studio.Source" )! ) );
            Assert.True( SolidColor( floating.Background ) == SolidColor( unsaved.Background ) && SolidColor( unsaved.Background ) == SolidColor( ( IBrush ) studio.FindResource( studio.ActualThemeVariant, "Studio.Canvas" )! ) && SolidColor( floating.Foreground ) == SolidColor( unsaved.Foreground ) && content.Text == "Retained floating content" );
        }
        unsaved.GetVisualDescendants().OfType<Button>().Single( button => button.Content?.ToString() == "Cancel" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( task );
        Assert.Equal( ConfirmationChoice.Cancel, task.GetAwaiter().GetResult() );
        floating.Close();
        Assert.True( content.Parent is TabItem );
        host.Close();
        StudioAppearance.Show( AppearancePreference.Light );
    }

    // Shared by the two shared UI palette tests: one owner for reading the color of a solid brush,
    // required by the duplicate-code gate (tools/BookProof.CodeMetrics);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static Color SolidColor( IBrush? brush ) => ( ( ISolidColorBrush ) brush! ).Color;

    /// <summary>The width a text block's text needs on one line in its font, without trimming.</summary>
    private static double NaturalTextWidth( TextBlock text )
    {
        var probe = new TextBlock
        {
            Text = text.Text,
            FontFamily = text.FontFamily,
            FontSize = text.FontSize,
            FontWeight = text.FontWeight,
            FontStyle = text.FontStyle,
            Padding = text.Padding
        };
        probe.Measure( Size.Infinity );
        return probe.DesiredSize.Width;
    }
}
