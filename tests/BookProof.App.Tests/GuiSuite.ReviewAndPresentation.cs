using Avalonia.LogicalTree;

internal sealed partial class GuiSuite
{
    /// <summary>The review state text, whether it has an icon, and the accessible name of the selected change row.</summary>
    private static ( string? State, bool Icon, string? Name ) ReviewStateOfSelectedChange( StudioWindow studio )
    {
        studio.UpdateLayout();
        var list = Find<ListBox>( studio, "StudioChanges" );
        var item = list.ContainerFromItem( list.SelectedItem! ) ?? throw new InvalidOperationException( "The selected change has no row" );
        var state = item.GetVisualDescendants().OfType<StackPanel>().Single( panel => panel.Classes.Contains( "studio-change-review-state" ) );
        var card = item.GetVisualDescendants().OfType<Border>().Single( border => border.Classes.Contains( "studio-change-card" ) );
        return ( state.Children.OfType<TextBlock>().Single().Text, state.Children.OfType<Viewbox>().Any(), Avalonia.Automation.AutomationProperties.GetName( card ) );
    }

    private void ReviewAndPresentation()
    {
        Test( "Visual differences decorate precise text without serializing review markup",
            () =>
        {
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Original, Sample( "original.html" ) ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            var source = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            var runs = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().SelectMany( t => t.Inlines!.OfType<Run>() ).ToArray();
            Check( runs.Any( r => r.Text?.Contains( "eror" ) == true && r.TextDecorations == Avalonia.Media.TextDecorations.Strikethrough ) );
            Check( runs.Any( r => r.Text?.Contains( "error" ) == true && r.TextDecorations == Avalonia.Media.TextDecorations.Underline ) );
            Check( studio.Session.Project.After.GetDocumentSource( "book.xhtml" ) == source && !studio.Session.HasDrafts );
            studio.CloseTestSession();
        } );

        Test( "Correction fields always refer to the same selected change",
            () =>
        {
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Original, Sample( "original.html" ) ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            var list = Find<ListBox>( studio, "StudioChanges" );
            foreach ( var change in list.Items.OfType<TextChange>().ToArray() )
            {
                list.SelectedItem = change;
                Dispatcher.UIThread.RunJobs();
                var before = Find<TextBox>( studio, "StudioBeforeChange" );
                var after = Find<TextBox>( studio, "StudioAfterChange" );
                Check( before.IsReadOnly && before.Text == change.BeforeText && !after.IsReadOnly && after.Text == change.AfterText );
            }
            studio.CloseTestSession();
        } );

        Test( "Reviewed toggles back to pending without editing either book",
            () =>
        {
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Original, Sample( "original.html" ) ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            var allCount = Find<ListBox>( studio, "StudioChanges" ).ItemCount;
            var selected = ( TextChange ) Find<ListBox>( studio, "StudioChanges" ).SelectedItem!;
            var before = studio.Session.Project.Before!.GetDocumentSource( "original.html" );
            var after = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            var pending = ReviewStateOfSelectedChange( studio );
            Check( pending.State == UiText.ChangePendingState && !pending.Icon && pending.Name!.Contains( UiText.ChangePendingState ), "A pending change shows its state only by color" );
            Execute( studio, "reviewed" );
            Check( studio.Session.Project.Reviewed.Contains( selected.Fingerprint ) );
            var marked = ReviewStateOfSelectedChange( studio );
            Check( marked.State == UiText.ChangeReviewedState && marked.Icon && marked.Name!.Contains( UiText.ChangeReviewedState ), "A reviewed change lost its text and icon" );
            Check( Find<TextBlock>( studio, "StudioReviewProgressLabel" ).Text == $"1 of {allCount} reviewed" );
            Find<ComboBox>( studio, "StudioReviewFilter" ).SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Check( Find<ListBox>( studio, "StudioChanges" ).ItemCount == allCount - 1 );
            Check( Find<TextBlock>( studio, "StudioChangeCount" ).Text == $"{allCount - 1} of {allCount} changes" );
            Find<ComboBox>( studio, "StudioReviewFilter" ).SelectedIndex = 2;
            Dispatcher.UIThread.RunJobs();
            Check( Find<ListBox>( studio, "StudioChanges" ).ItemCount == 1 );
            Execute( studio, "reviewed" );
            Check( !studio.Session.Project.Reviewed.Contains( selected.Fingerprint ) );
            Check( studio.Session.Project.Before.GetDocumentSource( "original.html" ) == before );
            Check( studio.Session.Project.After.GetDocumentSource( "book.xhtml" ) == after && !studio.Session.HasDrafts );
            studio.CloseTestSession();
        } );

        Test( "Change kinds, Accept, Restore and review states carry an icon shape or text in addition to color",
            () =>
        {
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Original, Sample( "original.html" ) ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            studio.UpdateLayout();
            var list = Find<ListBox>( studio, "StudioChanges" );
            foreach ( var card in list.GetVisualDescendants().OfType<Border>().Where( border => border.Classes.Contains( "studio-change-card" ) ) )
            {
                var kind = card.GetVisualDescendants().OfType<TextBlock>().First().Text ?? "";
                Check( card.GetVisualDescendants().OfType<Viewbox>().Any() && Enum.GetValues<ChangeKind>().Any( value => kind.Contains( BookProof.App.Review.ChangesPanel.KindLabel( value ), StringComparison.Ordinal ) ),
                    "A change row shows its kind only by color" );
            }

            foreach ( var command in new[] { "accept", "restore", "reviewed" } )
            {
                foreach ( var button in studio.Commands[ command ].OfType<Button>() )
                {
                    Check( button.GetVisualDescendants().OfType<Viewbox>().Any() && !string.IsNullOrEmpty( Avalonia.Automation.AutomationProperties.GetName( button ) ),
                        $"{command} relies on color without an icon and a name" );
                }
            }
            studio.CloseTestSession();
        } );

        Test( "Apply and next is atomic and a blocked draft keeps the current change",
            () =>
        {
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Original, Sample( "original.html" ) ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            var list = Find<ListBox>( studio, "StudioChanges" );
            var count = list.ItemCount;
            var selected = ( TextChange ) list.SelectedItem!;
            Find<TextBox>( studio, "StudioAfterChange" ).Text = selected.BeforeText;
            Execute( studio, "apply-next" );
            Check( list.ItemCount == count - 1 && list.SelectedIndex == 0 && studio.Session.CanUndo );
            var next = ( TextChange ) list.SelectedItem!;
            var book = studio.Session.Project.After!;
            var draft = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( draft, draft.Draft + "<!--pending-->" );
            Find<TextBox>( studio, "StudioAfterChange" ).Text = "should not be applied";
            Execute( studio, "apply-next" );
            Check( ReferenceEquals( book, studio.Session.Project.After ) && ReferenceEquals( list.SelectedItem, next ) );
            Check( Find<TextBlock>( studio, "StudioStatus" ).Text!.Contains( "draft", StringComparison.OrdinalIgnoreCase ) );
            studio.CloseTestSession();
        } );

        Test( "Split refreshes valid source and keeps caret and invalid drafts intact",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            Execute( studio, "view-split" );
            var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            source.CaretOffset = 7;
            var offset = source.Text.IndexOf( "OCR error", StringComparison.Ordinal );
            source.Document.Replace( offset, "OCR error".Length, "linked preview" );
            Pump( studio.PreviewUpdateTask );
            studio.UpdateLayout();
            Check( ReferenceEquals( source, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && source.CaretOffset == 7 );
            var visible = string.Concat( studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().SelectMany( t => t.Inlines!.OfType<Run>() ).Select( r => r.Text ) );
            Check( visible.Contains( "linked preview" ) );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var lastValid = buffer.ValidPreview;
            source.Text = "<html><broken>";
            Pump( studio.PreviewUpdateTask );
            studio.UpdateLayout();
            Check( buffer.Draft == "<html><broken>" && buffer.Error is not null && buffer.ValidPreview == lastValid );
            Check( studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Any( t => t.Text?.Contains( "last valid XHTML" ) == true ) );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "OCR error" ) );
            studio.CloseTestSession();
        } );

        Test( "Linked Split resizes by keyboard and mouse without replacing its shared editor or draft",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            Execute( studio, "view-split" );
            studio.UpdateLayout();
            var split = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( g => g.Classes.Contains( "studio-linked-split" ) );
            var divider = split.Children.OfType<GridSplitter>().Single();
            var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            source.Text = source.Text.Replace( "OCR error", "Resize draft" );
            source.Select( 12, 7 );
            source.CaretOffset = 19;
            var draft = buffer.Draft;
            var start = split.ColumnDefinitions[ 0 ].ActualWidth;
            divider.Focus();
            KeyStroke( studio, Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null );
            studio.UpdateLayout();
            Check( split.ColumnDefinitions[ 0 ].ActualWidth > start + 10 && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio > .5 );
            var point = divider.TranslatePoint( new Point( 2, divider.Bounds.Height / 2 ), studio )!.Value;
            studio.MouseDown( point, MouseButton.Left );
            studio.MouseMove( point + new Vector( - 36, 0 ) );
            studio.MouseUp( point + new Vector( - 36, 0 ), MouseButton.Left );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            Check( split.ColumnDefinitions[ 0 ].ActualWidth < start && buffer.Draft == draft && source.SelectionLength == 7 && source.CaretOffset == 19 );
            Check( ReferenceEquals( source, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && ReferenceEquals( buffer, studio.Session.Open( BookSide.Revision, "book.xhtml" ) ) );
            divider.Focus();
            KeyStroke( studio, Key.Home, RawInputModifiers.None, PhysicalKey.Home, null );
            studio.UpdateLayout();
            Check( Math.Abs( split.ColumnDefinitions[ 0 ].ActualWidth - split.ColumnDefinitions[ 2 ].ActualWidth ) < 2 && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio == .5 );
            Check( Avalonia.Automation.AutomationProperties.GetHelpText( divider )?.Contains( "Left/Right" ) == true );
            studio.CloseTestSession();
        } );
        Test( "Linked Split edits both views in one buffer and restores its divider from the project",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio = .64;
            Execute( studio, "view-split" );
            studio.UpdateLayout();
            var split = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( g => g.Classes.Contains( "studio-linked-split" ) );
            var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var original = buffer.Draft;
            var designEdit = split.GetVisualDescendants().OfType<TextBox>().First( t => t.Text?.Contains( "OCR error" ) == true );
            var paragraph = ( ( Grid ) designEdit.Parent! ).Children.OfType<SelectableTextBlock>().Single();
            var point = paragraph.TranslatePoint( new Point( 8, 8 ), studio )!.Value;
            for ( var click = 0; click < 2; click ++ )
            {
                studio.MouseDown( point, MouseButton.Left );
                studio.MouseUp( point, MouseButton.Left );
            }
            Dispatcher.UIThread.RunJobs();
            Check( designEdit.IsVisible && designEdit.IsKeyboardFocusWithin, "Double-click did not activate the Split Design editor" );
            designEdit.Text = designEdit.Text!.Replace( "OCR error", "Design in Split" );
            Dispatcher.UIThread.RunJobs();
            Check( buffer.Modified && source.Text == buffer.Draft && source.Text.Contains( "Design in Split" ) && studio.Session.Buffers.Count( b => b.Side == BookSide.Revision && b.Path == "book.xhtml" ) == 1 );
            source.Text = source.Text.Replace( "Design in Split", "Source in Split" );
            Pump( studio.PreviewUpdateTask );
            studio.UpdateLayout();
            Check( split.GetVisualDescendants().OfType<TextBox>().Any( t => t.Text?.Contains( "Source in Split" ) == true ) && buffer.Draft == source.Text );
            var path = Path.Combine( temp, "linked-split.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            Execute( studio, "undo" );
            Check( buffer.Draft == original && !buffer.Modified );
            Execute( studio, "redo" );
            Check( buffer.Draft.Contains( "Source in Split" ) );
            Pump( studio.LoadProjectLiveAsync( path ) );
            studio.UpdateLayout();
            split = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( g => g.Classes.Contains( "studio-linked-split" ) );
            Check( studio.State.Editor == EditorView.Split && Math.Abs( split.ColumnDefinitions[ 0 ].ActualWidth / ( split.ColumnDefinitions[ 0 ].ActualWidth + split.ColumnDefinitions[ 2 ].ActualWidth ) - .64 ) < .01 );
            Check( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Text.Contains( "Source in Split" ) );
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
            {
                Directory.CreateDirectory( captures );
                studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "linked-split.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }
            Pump( studio.LoadBookAsync( BookSide.Original, Sample( "revision.epub" ) ) );
            Execute( studio, "view-split" );
            studio.UpdateLayout();
            var originalSplit = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( g => g.Classes.Contains( "studio-linked-split" ) && g.Tag is DocumentLocation { Side: BookSide.Original } );
            Check( studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ].IsReadOnly && !originalSplit.GetVisualDescendants().OfType<TextBox>().Any( t => t.AcceptsReturn ) );
            studio.CloseTestSession();
        } );

        Test( "Responsive workspace gives documents room without recreating the editor or losing pane sizes",
            () =>
        {
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Original, Sample( "original.html" ) ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            Execute( studio, "view-code" );
            studio.Body.ColumnDefinitions[ 0 ].Width = new( 286 );
            studio.Body.ColumnDefinitions[ 4 ].Width = new( 230 );
            studio.UpdateLayout();
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            editor.Text = editor.Text.Replace( "OCR error", "Narrow draft" );
            editor.Select( 10, 8 );
            editor.CaretOffset = 18;
            var draft = buffer.Draft;
            var version = studio.Session.ChangeVersion;
            studio.Width = 1220;
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            Check( studio.LeftHost.IsVisible && !studio.InspectorHost.IsVisible && studio.DocumentHost.Bounds.Width > 900 );
            studio.Width = 980;
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            Check( !studio.LeftHost.IsVisible && !studio.InspectorHost.IsVisible && studio.DocumentHost.Bounds.Width > 950 );
            Check( studio.Body.ColumnDefinitions[ 1 ].Width.Value == 0 && studio.Body.ColumnDefinitions[ 3 ].Width.Value == 0 );
            Check( ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && editor.SelectionLength == 8 && editor.CaretOffset == 18 && buffer.Draft == draft && studio.Session.ChangeVersion == version );
            studio.Width = 1480;
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            Check( studio.LeftHost.IsVisible && studio.InspectorHost.IsVisible && studio.Body.ColumnDefinitions[ 0 ].Width.Value == 286 && studio.Body.ColumnDefinitions[ 4 ].Width.Value == 230 );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "OCR error" ) && buffer.Modified );
            studio.CloseTestSession();
        } );
        Test( "Responsive workspace panels remain reachable from menus and retain explicit visibility in the project",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            studio.Width = 980;
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            Check( !studio.LeftHost.IsVisible && !studio.InspectorHost.IsVisible );
            studio.Commands[ "focus-book" ].OfType<MenuItem>().First().RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            Check( studio.LeftHost.IsVisible && studio.State.NavigatorPinned && Find<TabControl>( studio, "StudioNavigator" ).SelectedIndex == 1 );
            var path = Path.Combine( temp, "responsive-panels.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            studio.Commands[ "focus-inspector" ].OfType<MenuItem>().First().RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            Check( studio.InspectorHost.IsVisible && studio.State.InspectorPinned );
            studio.Commands[ "auto-panels" ].OfType<MenuItem>().First().RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            Check( !studio.LeftHost.IsVisible && !studio.InspectorHost.IsVisible && !studio.State.NavigatorPinned && !studio.State.InspectorPinned && studio.DocumentHost.Bounds.Width > 950 );
            Pump( studio.LoadProjectLiveAsync( path ) );
            studio.UpdateLayout();
            Check( studio.LeftHost.IsVisible && studio.State.NavigatorPinned && !studio.InspectorHost.IsVisible );
            Execute( studio, "auto-panels" );
            studio.CloseTestSession();
        } );
        Test( "Responsive workspace keeps three full sources usable at the minimum window width",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way" );
            var pdf = studio.Session.Project.PdfContent;
            studio.Width = 980;
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            var sources = ( Grid ) studio.EditorHost.Content!;
            Check( !studio.LeftHost.IsVisible && !studio.InspectorHost.IsVisible && sources.ColumnDefinitions.Count == 5 );
            Check( new[] { 0, 2, 4 }.All( i => sources.ColumnDefinitions[ i ].ActualWidth > 300 ) );
            Check( studio.Session.Project.PdfContent.SequenceEqual( pdf ) && !studio.Session.HasDrafts );
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
            {
                Directory.CreateDirectory( captures );
                studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "narrow-three-way.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }
            studio.CloseTestSession();
        } );

        Test( "Normal startup opens a single EPUB from the editor and keeps its draft when entering Compare",
            () =>
        {
            var studio = Track( ( StudioWindow ) BookProof.App.App.CreateMainWindow( [], Scripted ) );
            studio.Show();
            Pump( studio.RefreshLiveAsync() );
            Check( !studio.Mockup && studio.State.Mode == WorkMode.Edit && studio.State.RibbonTab == StudioRibbonTab.Home );
            Check( studio.State.ActiveSide == BookSide.Revision && !Find<TabItem>( studio, "StudioCorrectionTab" ).IsVisible );
            var open = studio.EditorHost.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Tag, "open-revision" ) );
            var picked = false;
            studio.Files.Pick = ( title, patterns ) =>
            {
                picked = title == UiText.OpenEpub && patterns.SequenceEqual( new[] { "*.epub" } );
                return Task.FromResult<string?>( Path.Combine( root, "samples", "revision.epub" ) );
            };
            open.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.CommandTask );
            Check( picked && studio.Session.Project.After is not null && studio.Session.Project.Before is null );
            Check( studio.State.Mode == WorkMode.Edit && studio.State.ActivePath == "book.xhtml" );

            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, "<invalid" );
            Execute( studio, "two-way" );
            Check( studio.State.Mode == WorkMode.Compare && studio.State.RibbonTab == StudioRibbonTab.Compare && !studio.State.ThreeWay );
            studio.Answers.Unsaved = () => throw new InvalidOperationException( "Attaching the first reference tried to discard the editable book's draft." );
            Pump( studio.OpenBookFromPathAsync( BookSide.Original, Path.Combine( root, "samples", "original.html" ) ) );
            Check( studio.Session.Project.Before is not null && ReferenceEquals( buffer, studio.Session.FindBuffer( BookSide.Revision, buffer.Path ) ) );
            Execute( studio, "three-way", "mode-edit" );
            Check( studio.State.Mode == WorkMode.Edit && studio.State.RibbonTab == StudioRibbonTab.Home && buffer.Draft == "<invalid" && buffer.Modified );
            studio.CloseTestSession();
        } );
        Test( "Demo opens its editable EPUB with the OCR sources available on Compare",
            () =>
        {
            var demo = StartupDemo();
            Check( !demo.Mockup && demo.Session.Project.Before is not null && demo.Session.Project.After is not null );
            Check( demo.State.Mode == WorkMode.Edit && demo.State.ActiveSide == BookSide.Revision && demo.State.RibbonTab == StudioRibbonTab.Home );
            Check( !demo.Session.Project.PdfContent.IsDefaultOrEmpty );
            Execute( demo, "three-way" );
            Check( Find<ListBox>( demo, "StudioChanges" ).ItemCount > 0 );
            demo.CloseTestSession();
        } );
        Test( "New workspace Cancel preserves a dirty document and Discard closes it",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            var draft = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( draft, draft.Draft + "<!--unsaved-->" );
            studio.Answers.Unsaved = () => Task.FromResult( ConfirmationChoice.Cancel );
            studio.Close();
            Dispatcher.UIThread.RunJobs();
            Check( studio.IsVisible && draft.Modified );
            studio.Answers.Unsaved = () => Task.FromResult( ConfirmationChoice.Discard );
            studio.Close();
            Dispatcher.UIThread.RunJobs();
            Check( !studio.IsVisible && !studio.Session.HasDrafts );
        } );

        Test( "Code context disables page and ruler commands without altering the document",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            Execute( studio, "view-code" );
            Check( studio.Commands[ "pages" ].All( c => !c.IsEnabled ) && studio.Commands[ "ruler" ].All( c => !c.IsEnabled ) );
            var flow = studio.State.Flow;
            Execute( studio, "pages" );
            Check( studio.State.Flow == flow && Find<TextBlock>( studio, "StudioStatus" ).Text!.Contains( "continuous" ) );
            Execute( studio, "view-design" );
            Check( studio.Commands[ "pages" ].All( c => c.IsEnabled ) && studio.Commands[ "ruler" ].All( c => c.IsEnabled ) );
            Check( !studio.Session.HasDrafts );
            studio.CloseTestSession();
        } );

        Test( "Three-way workspace renders a full PDF pane with independent controls",
            () =>
        {
            var studio = StartupDemo();
            Check( studio.LivePdfCount > 0 );
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } compareCaptures )
            {
                Directory.CreateDirectory( compareCaptures );
                studio.UpdateLayout();
                studio.CaptureRenderedFrame()?.Save( Path.Combine( compareCaptures, "live-compare.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }
            var pdf = studio.Session.Project.PdfContent;
            Execute( studio, "three-way" );
            studio.UpdateLayout();
            Check( studio.State.ThreeWay && ( ( Grid ) studio.EditorHost.Content! ).ColumnDefinitions.Count == 5 && !studio.InspectorHost.IsVisible );
            Check( studio.EditorHost.GetVisualDescendants().OfType<Image>().Any( i => i.Source is not null && i.Bounds.Width > 100 ) );
            var headers = studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Select( t => t.Text ).ToArray();
            Check( headers.Contains( "ORIGINAL PDF" ) && headers.Contains( studio.Session.Project.Before!.IsEpub ? "ORIGINAL EPUB" : "ORIGINAL HTML" ) && headers.Contains( "REVISED EPUB" ) );
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
            {
                Directory.CreateDirectory( captures );
                studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "live-three-way.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }
            var currentPage = studio.Session.Project.PdfPage;
            studio.Commands[ "pdf-zoom-in" ].OfType<Button>().Single().RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            Check( studio.Session.Project.PdfPage == currentPage && studio.Session.Project.PdfContent.SequenceEqual( pdf ) );
            studio.ActivatePdfSource();
            var editor = studio.State.Editor;
            Execute( studio, "view-code" );
            Check( studio.State.Editor == editor && studio.Commands[ "view-code" ].All( c => !c.IsVisible ) );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Check( studio.Commands[ "view-code" ].All( c => c.IsVisible ) );
            Execute( studio, "two-way" );
            Check( ( ( Grid ) studio.EditorHost.Content! ).ColumnDefinitions.Count == 3 && studio.InspectorHost.IsVisible );
            studio.CloseTestSession();
        } );

        Test( "PDF alignment follows page markers, offsets and calibrated anchors",
            () =>
        {
            var studio = StartupDemo();
            Check( studio.Session.Project.PdfPage == 2 );
            studio.Session.Project.PageMapping.Offset = 1;
            Pump( studio.FollowLivePdfAsync() );
            Check( studio.Session.Project.PdfPage == 3 );
            studio.State.FollowPdf = false;
            Find<NumericUpDown>( studio, "StudioPdfAlignmentPage" ).Value = 1;
            Dispatcher.UIThread.RunJobs();
            Execute( studio, "set-anchor" );
            Check( studio.Session.Project.PageMapping.Anchors.Count == 1 && studio.Session.Project.PdfPage == 1 );
            studio.State.FollowPdf = true;
            Pump( studio.FollowLivePdfAsync() );
            Check( studio.Session.Project.PdfPage == 1 );
            Execute( studio, "reset-anchors" );
            Check( studio.Session.Project.PageMapping.Offset == 1 && studio.Session.Project.PdfPage == 3 );
            studio.CloseTestSession();
        } );
        Test( "Nonnumeric source pages remain unresolved until explicit calibration",
            () =>
        {
            var studio = OpenStudio();
            var original = File.ReadAllText( Path.Combine( root, "samples/original.html" ) ).Replace( "aria-label=\"2\"", "aria-label=\"ii\"" );
            Pump( studio.LoadBookAsync( BookSide.Original, Task.Run( () => Book.LoadBytesAsync( "roman.html", System.Text.Encoding.UTF8.GetBytes( original ) ) ).GetAwaiter().GetResult() ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            Pump( studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), "source.pdf" ) );
            Check( Find<TextBlock>( studio, "StudioPdfMapping" ).Text!.Contains( "calibration required" ) );
            Find<NumericUpDown>( studio, "StudioPdfAlignmentPage" ).Value = 2;
            Dispatcher.UIThread.RunJobs();
            Execute( studio, "set-anchor" );
            Check( studio.Session.Project.PdfPage == 2 && Find<TextBlock>( studio, "StudioPdfMapping" ).Text!.Contains( "calibrated" ) );
            studio.CloseTestSession();
        } );

        Test( "PDF page controls navigate and fit the source without changing its bytes",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way" );
            studio.UpdateLayout();
            var bytes = studio.Session.Project.PdfContent;
            var page = studio.Session.Project.PdfPage;
            Execute( studio, "pdf-next" );
            Check( studio.Session.Project.PdfPage == Math.Min( page + 1, studio.LivePdfCount ) );
            Execute( studio, "pdf-previous" );
            Check( studio.Session.Project.PdfPage == page );
            Execute( studio, "pdf-fit-page" );
            studio.UpdateLayout();
            var image = studio.EditorHost.GetVisualDescendants().OfType<Image>().Single( i => i.Source is not null );
            var viewport = image.GetVisualAncestors().OfType<ScrollViewer>().First();
            Check( image.Bounds.Width <= viewport.Bounds.Width && image.Bounds.Height <= viewport.Bounds.Height );
            Check( bytes.SequenceEqual( studio.Session.Project.PdfContent ) );
            studio.CloseTestSession();
        } );

        Test( "PDF follow is optional and invalid mappings do not move to an invented page",
            () =>
        {
            var studio = StartupDemo();
            var originalPage = studio.Session.Project.PdfPage;
            Find<CheckBox>( studio, "StudioPdfFollow" ).IsChecked = false;
            Dispatcher.UIThread.RunJobs();
            var changes = Find<ListBox>( studio, "StudioChanges" );
            changes.SelectedIndex = changes.ItemCount - 1;
            Dispatcher.UIThread.RunJobs();
            Check( studio.Session.Project.PdfPage == originalPage && !studio.State.FollowPdf );
            Find<NumericUpDown>( studio, "StudioPdfOffset" ).Value = - 99;
            Dispatcher.UIThread.RunJobs();
            Find<CheckBox>( studio, "StudioPdfFollow" ).IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Check( studio.Session.Project.PdfPage == originalPage );
            Check( Find<TextBlock>( studio, "StudioPdfMapping" ).Text!.Contains( "calibration required" ) );
            studio.CloseTestSession();
        } );

        Test( "Word-style dialog validates CSS, previews it and commits through the actual ribbon",
            () =>
        {
            var style = BookStyles.Copy( BookStyles.Defaults[ 0 ] );
            var dialog = new StyleEditorDialog( style );
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            Find<TextBox>( dialog, "Style-font-size" ).Text = "18pt";
            Dispatcher.UIThread.RunJobs();
            Check( dialog.Candidate?.Properties[ "font-size" ] == "18pt" );
            Check( Find<TextBox>( dialog, "StyleCssPreview" ).Text!.Contains( "font-size: 18pt;" ) );
            Find<TextBox>( dialog, "Style-color" ).Text = "red; background:url(x)";
            Dispatcher.UIThread.RunJobs();
            Check( dialog.Candidate is null && !Find<Button>( dialog, "StyleApply" ).IsEnabled );
            Find<TextBox>( dialog, "Style-color" ).Text = "#33445580";
            Dispatcher.UIThread.RunJobs();
            Check( ( ( Avalonia.Media.ISolidColorBrush ) Find<TextBlock>( dialog, "StyleVisualPreview" ).Foreground! ).Color == Avalonia.Media.Color.FromArgb( 128, 51, 68, 85 ),
                "CSS RGBA color preview used native ARGB ordering" );
            Find<TextBox>( dialog, "Style-color" ).Text = "#445566";
            Dispatcher.UIThread.RunJobs();
            Check( dialog.Candidate is not null );
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
            {
                Directory.CreateDirectory( captures );
                dialog.UpdateLayout();
                dialog.CaptureRenderedFrame()?.Save( Path.Combine( captures, "modify-style.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }
            var chosen = dialog.Candidate;
            dialog.Close();
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            studio.DialogAnswers.Style = _ => Task.FromResult( chosen );
            studio.Ribbon.SelectedIndex = 1;
            studio.Commands[ "modify-style" ].OfType<Button>().Last().RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            Pump( studio.CommandTask );
            Check( BookStyles.Catalog( studio.Session.Project.After! ).Single( s => s.Id == "body" ).Properties[ "font-size" ] == "18pt" );
            studio.UpdateLayout();
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } homeCaptures )
            {
                studio.CaptureRenderedFrame()?.Save( Path.Combine( homeCaptures, "home-styles.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }

            studio.CloseTestSession();
        } );

        Test( "Named style gallery, editor and inspector share CSS presentation and caption-independent choices",
            () =>
        {
            var heavy = BookStyles.Copy( BookStyles.Defaults[ 0 ] );
            heavy.Properties[ CssProperties.FontWeight ] = "700";
            heavy.Properties[ CssProperties.FontStyle ] = "oblique";
            var dialog = new StyleEditorDialog( heavy );
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            var preview = Find<TextBlock>( dialog, "StyleVisualPreview" );
            Check( preview.FontWeight == Avalonia.Media.FontWeight.Bold && preview.FontStyle == Avalonia.Media.FontStyle.Italic, "Editor preview ignored numeric weight or oblique slant" );
            var tag = Find<ComboBox>( dialog, "StyleTag" );
            Check( tag.SelectedItem?.ToString() == HtmlTags.Paragraph && tag.Items[ 0 ]?.ToString() == UiText.KeepExistingTag );
            Check( tag.Items.Skip( 1 ).Select( item => item?.ToString() ).SequenceEqual( HtmlGrammar.StyleBlocks ), "Tag choices diverged from the validated style blocks" );
            tag.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Check( dialog.Candidate is { Tag: null } );
            var slant = dialog.GetVisualDescendants().OfType<ComboBox>().Single( box => box.Items.Any( item => item?.ToString() == "oblique" ) );
            Check( slant.SelectedItem?.ToString() == "oblique" && slant.Items[ 0 ]?.ToString() == UiText.Inherit );
            slant.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Check( Find<TextBox>( dialog, "Style-" + CssProperties.FontStyle ).Text == "" && dialog.Candidate is { } inherited && !inherited.Properties.ContainsKey( CssProperties.FontStyle ),
                "The inherit choice did not remove the declaration" );
            dialog.Close();

            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.SelectParagraph( buffer, 1 );
            Dispatcher.UIThread.RunJobs();
            Check( Find<TextBlock>( studio, "StudioParagraphSelection" ).Text!.EndsWith( UiText.NoNamedClassSuffix, StringComparison.Ordinal ) );
            Check( Find<TextBlock>( studio, "StudioParagraphFont" ).Text == UiText.Inherited && Find<TextBlock>( studio, "StudioParagraphSpacing" ).Text == "1.5" );
            studio.DialogAnswers.Style = _ => Task.FromResult<NamedStyle?>( heavy );
            Execute( studio, "modify-style" );
            var cards = studio.Commands[ "select-style:" + BookStyles.BodyId ].OfType<Button>().ToArray();
            var gallery = ( ( Control ) Find<ContentControl>( studio, "StudioStyleGallery" ).Content! ).GetLogicalDescendants().ToHashSet();
            Check( cards.Length == 1 && studio.Commands[ "apply-style-choice" ].All( gallery.Contains ), "Replaced gallery controls stayed registered as commands" );
            Check( cards.All( card => ( ( StackPanel ) card.Content! ).Children.OfType<TextBlock>().First() is { FontWeight: var weight, FontStyle: var style } && weight == Avalonia.Media.FontWeight.Bold && style == Avalonia.Media.FontStyle.Italic ),
                "Gallery specimen ignored numeric weight or oblique slant" );
            studio.UpdateLayout();
            var choice = studio.Commands[ "apply-style-choice" ].OfType<ComboBox>().Single();
            Check( cards[ 0 ].MinWidth == StudioLayout.Number( "StyleGallery.Card.MinWidth", studio ) && choice.Width == StudioLayout.Number( "StyleGallery.Choice.Width", studio ),
                "Style gallery geometry did not come from the theme" );
            Execute( studio, "select-style:" + BookStyles.BodyId );
            Check( !Find<TextBlock>( studio, "StudioParagraphSelection" ).Text!.Contains( UiText.NoNamedClassSuffix, StringComparison.Ordinal ) );
            Check( Find<TextBlock>( studio, "StudioParagraphFont" ).Text == heavy.Properties[ CssProperties.FontFamily ] );
            NamedStyle? offered = null;
            studio.DialogAnswers.Style = style =>
            {
                offered = style;
                return Task.FromResult<NamedStyle?>( null );
            };
            Execute( studio, "new-style" );
            Check( offered is { } created && created.Name == UiText.NewStyle && created.Tag == HtmlTags.Paragraph && BookStyles.Catalog( studio.Session.Project.After! ).All( existing => existing.Id != created.Id && existing.ClassName != created.ClassName ),
                "New style did not start from a unique localized managed copy" );
            studio.CloseTestSession();
        } );

        Test( "Design and Code paragraph selection apply semantic styles through the Home gallery",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            studio.UpdateLayout();
            var paragraph = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().ElementAt( 1 );
            var point = paragraph.TranslatePoint( new Point( 8, 8 ), studio )!.Value;
            studio.MouseDown( point, MouseButton.Left );
            studio.MouseUp( point, MouseButton.Left );
            Dispatcher.UIThread.RunJobs();
            Check( studio.StyleSelection is { Side: BookSide.Revision, Index: 1 }, "Design click did not select its paragraph: " + studio.StyleSelection + " at " + point + " bounds " + paragraph.Bounds );
            var gallery = ( ComboBox ) studio.Commands[ "apply-style-choice" ].Last();
            Check( gallery.IsEnabled );
            gallery.SelectedItem = gallery.Items.OfType<NamedStyle>().Single( s => s.Id == "heading-2" );
            Pump( studio.CommandTask );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            Check( buffer.Draft.Contains( "bp-heading-2" ) );
            Check( Find<TextBlock>( studio, "StudioParagraphTag" ).Text == "h2" );
            var styled = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().ElementAt( 1 );
            Check( styled.FontSize > 18 && styled.FontWeight == Avalonia.Media.FontWeight.Bold, "Design did not render the saved CSS style" );
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
            {
                Directory.CreateDirectory( captures );
                studio.UpdateLayout();
                studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "live-home.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }
            Execute( studio, "view-code" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            editor.Focus();
            editor.CaretOffset = editor.Text.IndexOf( "judgement", StringComparison.Ordinal ) + 3;
            Dispatcher.UIThread.RunJobs();
            Check( studio.StyleSelection is { Index: 1 }, "Code caret did not select its containing paragraph" );
            Execute( studio, "select-style:quote" );
            Check( buffer.Draft.Contains( "<blockquote" ) && buffer.Draft.Contains( "bp-quote" ) );
            Check( !buffer.Draft.Contains( "bp-heading-2" ) );
            var after = studio.Session.Project.After;
            studio.ActivatePdfSource();
            Execute( studio, "select-style:body" );
            Check( ReferenceEquals( after, studio.Session.Project.After ) );
            studio.CloseTestSession();
        } );

        Test( "Document paper and ink switch independently of the app theme without changing EPUB or PDF",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "mode-edit" );
            var style = BookStyles.Copy( BookStyles.Defaults[ 0 ] );
            style.Properties[ "color" ] = "#334455";
            style.Properties[ "background-color" ] = "#fff3cc";
            Pump( studio.Session.ModifyStyleAsync( style ) );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.SelectParagraph( buffer, 1 );
            Execute( studio, "select-style:body" );
            var resources = studio.Session.Project.After!.Resources.ToDictionary( p => p.Key, p => p.Value.ToArray() );
            var original = studio.Session.Project.Before!.OriginalContent.ToArray();
            var pdf = studio.Session.Project.PdfContent;
            var source = buffer.Draft;
            var dirty = studio.Session.Dirty;
            var canUndo = studio.Session.CanUndo;
            Execute( studio, "theme-dark" );
            studio.UpdateLayout();
            Check( Find<TextBlock>( studio, "StudioAppearanceStatus" ).Text == "Dark" );
            Check( ( ( Avalonia.Media.ISolidColorBrush ) studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single().Paper! ).Color == Avalonia.Media.Colors.White );
            Check( ( ( Avalonia.Media.ISolidColorBrush ) studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().ElementAt( 1 ).Foreground! ).Color == Avalonia.Media.Color.Parse( "#334455" ) );
            Capture( "dark-light-paper.png" );
            Execute( studio, "paper-theme" );
            studio.UpdateLayout();
            Check( studio.State.DarkPaper );
            Check( ( ( Avalonia.Media.ISolidColorBrush ) studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single().Paper! ).Color == Avalonia.Media.Color.Parse( "#1F242C" ) );
            Check( ( ( Avalonia.Media.ISolidColorBrush ) studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().ElementAt( 1 ).Foreground! ).Color == Avalonia.Media.Color.Parse( "#E4E8EF" ) );
            Capture( "dark-dark-paper.png" );
            Execute( studio, "theme-light" );
            Check( studio.State.DarkPaper );
            Execute( studio, "paper-theme" );
            Check( !studio.State.DarkPaper );
            Check( source == buffer.Draft && studio.Session.Dirty == dirty && studio.Session.CanUndo == canUndo );
            Check( resources.All( p => studio.Session.Project.After.Resources[ p.Key ].SequenceEqual( p.Value ) ) && resources.Count == studio.Session.Project.After.Resources.Count );
            Check( studio.Session.Project.Before.OriginalContent.SequenceEqual( original ) && studio.Session.Project.PdfContent.SequenceEqual( pdf ) );
            studio.CloseTestSession();
            void Capture( string name )
            {
                if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is not { Length: > 0 } captures )
                    return;
                Directory.CreateDirectory( captures );
                studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, name ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }
        } );

        Test( "Opening a project restores editor mode, context, selection and ribbon preferences",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            studio.State.Flow = DocumentFlow.Continuous;
            studio.State.Scope = BookViewScope.CurrentHtml;
            studio.State.DarkPaper = true;
            studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SourceFontSize = 19;
            Execute( studio, "view-code" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            editor.Select( 30, 7 );
            studio.Ribbon.SelectedIndex = 5;
            Execute( studio, "collapse-ribbon" );
            var path = Path.Combine( temp, "workspace.bookproof" );
            Pump( studio.Session.Project.SaveAsync( path ) );
            var restored = OpenStudio();
            Pump( restored.LoadProjectLiveAsync( path ) );
            Check( restored.State.Mode == WorkMode.Edit && restored.State.Editor == EditorView.Code && restored.State.Flow == DocumentFlow.Continuous && restored.State.Scope == BookViewScope.CurrentHtml && restored.State.DarkPaper );
            Check( restored.State.ActiveSide == BookSide.Revision && restored.State.ActivePath == "book.xhtml" && restored.Ribbon.SelectedIndex == 5 && restored.State.RibbonCollapsed );
            var opened = restored.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( opened.FontSize == 19 && opened.SelectionStart == 30 && opened.SelectionLength == 7 );
            Check( ReferenceEquals( restored.State, restored.Session.Workspace ) && ReferenceEquals( restored.State, restored.Session.Project.Workspace ) && !restored.Session.Dirty );
            studio.CloseTestSession();
            restored.CloseTestSession();
        } );
        Test( "Project restores PDF focus and physical page without an initial follow jump",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way" );
            studio.State.FollowPdf = false;
            Execute( studio, "pdf-next" );
            var savedPage = studio.Session.Project.PdfPage;
            studio.State.FollowPdf = true;
            studio.ActivatePdfSource();
            var path = Path.Combine( temp, "pdf-focus.bookproof" );
            Pump( studio.Session.Project.SaveAsync( path ) );
            var restored = OpenStudio();
            Pump( restored.LoadProjectLiveAsync( path ) );
            Check( restored.State.ThreeWay && restored.State.PdfFocused && restored.State.FollowPdf && restored.Session.Project.PdfPage == savedPage );
            Check( restored.DocumentStatus.Text!.StartsWith( "PDF ·" ) && restored.Commands[ "view-code" ].All( c => !c.IsVisible ) );
            Check( restored.LivePdfCount == studio.LivePdfCount && !restored.Session.Dirty );
            studio.CloseTestSession();
            restored.CloseTestSession();
        } );

        Test( "Optional ruler stays hidden by default, preserves drafts and returns with the saved project",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            Check( !studio.State.ShowRuler && !studio.EditorHost.GetVisualDescendants().OfType<DocumentRuler>().Any() );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var committed = studio.Session.Project.After!.GetDocumentSource( buffer.Path );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Ruler draft" ) );
            var pending = buffer.Draft;
            Execute( studio, "ruler" );
            studio.UpdateLayout();
            var ruler = studio.EditorHost.GetVisualDescendants().OfType<DocumentRuler>().Single();
            Check( ruler.Bounds.Width > 100 && ruler.Bounds.Height == 20 );
            var appearance = StudioAppearance.Current;
            StudioAppearance.Show( AppearancePreference.Light );
            Dispatcher.UIThread.RunJobs();
            var lightInk = ( ( Avalonia.Media.ISolidColorBrush ) ruler.Ink! ).Color;
            StudioAppearance.Show( AppearancePreference.Dark );
            Dispatcher.UIThread.RunJobs();
            Check( ( ( Avalonia.Media.ISolidColorBrush ) ruler.Ink! ).Color != lightInk, "Ruler ink must keep responding to Avalonia theme resources." );
            StudioAppearance.Show( appearance );
            Check( studio.State.ShowRuler && buffer.Modified && buffer.Draft == pending && studio.Session.Project.After.GetDocumentSource( buffer.Path ) == committed );
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
            {
                Directory.CreateDirectory( captures );
                studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "optional-ruler.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }
            Execute( studio, "view-code" );
            Check( studio.State.ShowRuler && !studio.EditorHost.GetVisualDescendants().OfType<DocumentRuler>().Any() && studio.Commands[ "ruler" ].All( c => !c.IsEnabled ) );
            Execute( studio, "view-split" );
            Check( studio.EditorHost.GetVisualDescendants().OfType<DocumentRuler>().Count() == 1 );
            Pump( studio.Session.ApplyDraftsAsync() );
            var path = Path.Combine( temp, "ruler.bookproof" );
            Pump( studio.Session.Project.SaveAsync( path ) );
            var restored = OpenStudio();
            Pump( restored.LoadProjectLiveAsync( path ) );
            Check( restored.State.ShowRuler && restored.EditorHost.GetVisualDescendants().OfType<DocumentRuler>().Count() == 1 );
            Check( !restored.Session.Project.After!.GetDocumentSource( buffer.Path ).Contains( "Document view ruler" ) );
            studio.CloseTestSession();
            restored.CloseTestSession();
        } );

        Test( "Comparison content scope is independent of visible book scope and pending drafts",
            () =>
        {
            string Source( string main, string note ) => "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Scope fixture</title></head><body><p>" + main + "<a id='r' role='doc-noteref' href='#n'>1</a></p><aside id='n' role='doc-footnote'><p>" + note + " <a role='doc-backlink' href='#r'>back</a></p></aside></body></html>";
            var before = Task.Run( () => Book.LoadBytesAsync( "original.html", System.Text.Encoding.UTF8.GetBytes( Source( "Alpha main.", "Old note." ) ) ) ).GetAwaiter().GetResult();
            var after = Sample( "revision.epub" );
            Pump( after.ReplaceDocumentSourceAsync( "book.xhtml", Source( "Beta main.", "New note." ) ) );
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Original, before ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, after ) );
            Execute( studio, "view-code", "entire-epub" );
            var changes = Find<ListBox>( studio, "StudioChanges" );
            Check( changes.Items.OfType<TextChange>().All( c => ( c.BeforeText + c.AfterText ).Contains( "main", StringComparison.OrdinalIgnoreCase ) || ( c.BeforeText + c.AfterText ).Contains( "Alpha" ) ) );
            var mainChanges = changes.Items.OfType<TextChange>().ToArray();
            Check( mainChanges.Length > 0 );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "Beta main.", "Pending main draft." ) );
            var draft = buffer.Draft;
            Execute( studio, "compare-notes" );
            Check( studio.State.Scope == BookViewScope.EntireEpub && studio.State.Editor == EditorView.Code && buffer.Modified && buffer.Draft == draft );
            var notes = changes.Items.OfType<TextChange>().ToArray();
            Check( notes.Length > 0 && notes.All( c => !( c.BeforeText + c.AfterText ).Contains( "Alpha" ) ) );
            Check( Find<MenuItem>( studio, "StudioComparisonOptions" ).Header!.ToString()!.Contains( "Notes" ) && Find<TextBlock>( studio, "StudioCorrectionCaption" ).Text!.Contains( "Footnotes" ) );
            Execute( studio, "compare-all" );
            Check( changes.Items.OfType<TextChange>().Count() >= 2 && studio.State.Scope == BookViewScope.EntireEpub );
            Execute( studio, "current-html" );
            Check( studio.Session.Project.Options.Scope == TextScope.All && studio.State.Scope == BookViewScope.CurrentHtml && buffer.Draft == draft );
            Execute( studio, "compare-main" );
            Check( changes.Items.OfType<TextChange>().Select( c => c.Fingerprint ).SequenceEqual( mainChanges.Select( c => c.Fingerprint ) ) );
            buffer.Discard();
            Execute( studio, "compare-notes" );
            var path = Path.Combine( temp, "comparison-scope.bookproof" );
            Pump( studio.Session.Project.SaveAsync( path ) );
            var restored = OpenStudio();
            Pump( restored.LoadProjectLiveAsync( path ) );
            Check( restored.Session.Project.Options.Scope == TextScope.Footnotes && restored.State.Scope == BookViewScope.CurrentHtml );
            studio.CloseTestSession();
            restored.CloseTestSession();
        } );

        Test( "Code status reports actual caret, source type, encoding and pending UTF8 export",
            () =>
        {
            System.Text.Encoding.RegisterProvider( System.Text.CodePagesEncodingProvider.Instance );
            var original = Task.Run( () => Book.LoadBytesAsync( "legacy.html", System.Text.Encoding.GetEncoding( 1250 ).GetBytes( "<html><head><meta charset='windows-1250'/></head><body><p>Legacy source.</p></body></html>" ) ) ).GetAwaiter().GetResult();
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Execute( studio, "view-code" );
            Check( studio.SourcePositionStatus.IsVisible && studio.SourcePositionStatus.Text!.Contains( "HTML · WINDOWS-1250" ) && studio.DocumentStatus.Text!.Contains( "Read-only" ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            Execute( studio, "view-code" );
            var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            source.TextArea.Focus();
            source.CaretOffset = source.Text.IndexOf( "judgement", StringComparison.Ordinal ) + 4;
            Dispatcher.UIThread.RunJobs();
            Check( studio.SourcePositionStatus.Text!.Contains( $"XHTML · UTF-8 · Source {source.TextArea.Caret.Line}:{source.TextArea.Caret.Column}" ) );
            source.Text = source.Text.Replace( "OCR error", "Status draft" );
            Dispatcher.UIThread.RunJobs();
            Check( studio.SourcePositionStatus.Text!.Contains( "UTF-8 on Apply" ) && studio.DocumentStatus.Text!.Contains( "Draft" ) );
            Execute( studio, "view-design" );
            Check( !studio.SourcePositionStatus.IsVisible );
            studio.CloseTestSession();
        } );
    }
}
