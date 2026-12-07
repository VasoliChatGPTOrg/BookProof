namespace Vipl.BookProof.App;

/// <summary>
/// The Reading workspace's own ribbons: Reading for navigation, typography and flow, and Annotations for marks, ink, colors
/// and note margins. They place existing commands and give the reading preferences and annotation display direct fields;
/// neither renders the book nor annotates by itself.
/// </summary>
public sealed partial class StudioWindow
{
    private const string AnnotationColorPrefix = "annotation-color:";

    /// <summary>Set while the reading fields show the values in use, so that what they are given is not taken as an edit.</summary>
    private readonly SuppressionScope _showingReadingFields = new();

    private TabItem ReadingRibbonTab() => RibbonTab( StudioRibbonTab.Reading,
        UiText.RibbonReading,
        Group( UiText.RibbonNavigation,
            0,
            RibbonLarge( CleanReadingCommand, UiText.RibbonCleanScreen, "fit-width" ),
            Column( Row( IconCommand( "toggle-panel:book", UiText.Contents, "tree" ),
                IconCommand( "focus-find", UiText.FindInEPUB, "search" ),
                IconCommand( "read-first", UiText.ReadFirst, "first" ),
                IconCommand( "read-last", UiText.ReadLast, "last" ) ),
                Row( IconCommand( "read-previous-screen", UiText.ReadPreviousScreen, "chevron-up" ),
                    IconCommand( "read-next-screen", UiText.ReadNextScreen, "chevron-down" ),
                    IconCommand( "read-previous-chapter", UiText.ReadPreviousChapter, "previous" ),
                    IconCommand( "read-next-chapter", UiText.ReadNextChapter, "next" ) ) ) ),
        Group( UiText.RibbonChapters,
            2,
            Column( Row( IconCommand( "contents-back", UiText.ContentsBack, "undo" ), IconCommand( "contents-forward", UiText.ContentsForward, "redo" ) ),
                Row( IconCommand( "bookmark-add", UiText.RibbonAddBookmark, "bookmark" ), IconCommand( "toggle-panel:bookmarks", UiText.RibbonBookmarks, "list" ) ) ) ),
        Group( UiText.Typography,
            1,
            Column( ReadingGallery(), ReadingFontField() ),
            Column( ReadingNumberField( "ReadingScaleField",
                UiText.Zoom,
                "zoom-in",
                80,
                200,
                10,
                () => _runtime.Reading.Current.Scale * 100,
                value => _runtime.Reading.Current with
                {
                    Scale = value / 100
                } ),
                ReadingNumberField( "ReadingLeadingField",
                    UiText.LineSpacing,
                    "line-spacing",
                    1,
                    3,
                    .1m,
                    () => _runtime.Reading.Current.Leading ?? ReadingPreferences.BookLeading,
                    value => _runtime.Reading.Current with
                    {
                        Leading = value
                    } ) ),
            Column( IconCommand( "reading-justify", UiText.Justify, "justify", checkable: true ), IconCommand( "reading-settings", UiText.ReadingSettings, "settings" ) ) ),
        Group( UiText.RibbonFlow,
            2,
            Column( ReadingNumberField( "ReadingWidthField",
                UiText.PaperWidth,
                "fit-width",
                DocumentPresentation.MinimumDimension,
                DocumentPresentation.MaximumWidth,
                10,
                () => _runtime.Reading.Current.Width ?? State.PresentationFor( State.ActiveSide ).Width,
                value => _runtime.Reading.Current with
                {
                    Width = value
                } ),
                Row( ReadingColumnsField(), IconCommand( "reading-fit-width", UiText.FitWidth, "fit-width" ) ) ) ),
        Group( UiText.RibbonSourcePages,
            3,
            Column( RibbonCheck( "toggle-page-markers", UiText.RibbonPageMarkers ),
                Row( IconCommand( "source-page-previous", UiText.PreviousSourcePage, "previous" ),
                    IconCommand( "source-page-go", UiText.GoToSourcePage, "page-anchor" ),
                    IconCommand( "source-page-next", UiText.NextSourcePage, "next" ) ) ) ),
        Group( UiText.RibbonDictionaries, 3, RibbonSmall( "dictionary-lookup", UiText.DictionaryLookupCommandTitle, "dictionary" ) ) );

    private TabItem AnnotationsRibbonTab() => RibbonTab( StudioRibbonTab.Annotations,
        UiText.RibbonAnnotations,
        Group( UiText.RibbonTextMarks,
            0,
            RibbonLarge( "annotate-note", UiText.RibbonAnnotationNote, "comment" ),
            Column( Row( IconCommand( "annotate-highlight", UiText.RibbonHighlightText, "highlight" ), IconCommand( "annotate-underline", UiText.RibbonUnderlineText, "underline" ) ),
                Row( IconCommand( "panel-annotations", UiText.RibbonAnnotations, "list" ), IconCommand( "annotation-edit", UiText.RibbonEditAnnotation, "edit" ),
                    IconCommand( "annotation-remove", UiText.RibbonRemoveAnnotation, "trash" ) ) ) ),
        Group( UiText.RibbonDraw,
            1,
            Column( Row( IconCommand( "ink-pen", UiText.InkPenCommandTitle, "edit", checkable: true ), IconCommand( "ink-pencil", UiText.InkPencilCommandTitle, "draft", checkable: true ) ),
                Row( IconCommand( "ink-marker", UiText.InkMarkerCommandTitle, "text-color", checkable: true ), IconCommand( "ink-eraser", UiText.InkEraserCommandTitle, "clear-formatting", checkable: true ) ) ) ),
        Group( UiText.AnnotationColor,
            2,
            Column( Row( [ .. ReadingAnnotations.Colors.Take( 2 ).Select( AnnotationSwatch ) ] ), Row( [ .. ReadingAnnotations.Colors.Skip( 2 ).Select( AnnotationSwatch ) ] ) ) ),
        Group( UiText.RibbonMargins,
            1,
            Column( AnnotationMarginSideField(),
                ReadingNumberField( "AnnotationMarginWidthField",
                    UiText.AnnotationMarginWidth,
                    "print-margins",
                    AnnotationDisplay.MinimumMarginWidth,
                    AnnotationDisplay.MaximumMarginWidth,
                    10,
                    () => State.AnnotationDisplay.MarginWidth,
                    null,
                    value => _ = ChangeAnnotationDisplayAsync( display => display with
                    {
                        MarginWidth = value
                    } ) ) ) ),
        Group( UiText.RibbonReviewMarks,
            2,
            Column( Row( IconCommand( "annotations-show", UiText.RibbonShowAnnotations, "eye", checkable: true ), IconCommand( "undo", UiText.Undo, "undo" ) ),
                Row( IconCommand( "bookmark-add", UiText.RibbonAddBookmark, "bookmark" ), IconCommand( "toggle-panel:bookmarks", UiText.RibbonBookmarks, "list" ) ) ) ) );

    /// <summary>
    /// A compact number field of a reading ribbon: the glyph and the value in use. An edit chooses new reading preferences, or calls
    /// <paramref name="apply"/> for a setting the reading preferences do not own.
    /// </summary>
    private Control ReadingNumberField( string name,
        string label,
        string icon,
        double minimum,
        double maximum,
        decimal step,
        Func<double> current,
        Func<double, ReadingPreferences>? choose,
        Action<double>? apply = null )
    {
        var number = RegisterControl( _names, name, new NumericUpDown
        {
            Minimum = ( decimal ) minimum,
            Maximum = ( decimal ) maximum,
            Increment = step,
            Classes = { "studio-print-field-number" }
        } );
        Describe( number, label );
        ToolTip.SetTip( number, label );
        number.ValueChanged += ( _, _ ) =>
        {
            if ( _showingReadingFields.Suppressed || number.Value is not { } typed )
                return;
            if ( choose is not null )
            {
                _ = ChooseReadingAsync( choose( ( double ) typed ) );
            }
            else
            {
                apply?.Invoke( ( double ) typed );
            }
        };
        ShowReadingField( () => number.Value = ( decimal ) Math.Clamp( current(), minimum, maximum ) );
        var field = Row( Glyph( icon ), number );
        field.Classes.Add( "studio-print-field" );
        return field;
    }

    /// <summary>The text columns of the continuous reading flow: automatic, or one to four (#434).</summary>
    private Control ReadingColumnsField()
    {
        ViewChoice<int>[] columns =
        [
            new( DocumentPresentation.AutomaticColumns, UiText.ReadingColumnsAutomatic ),
            .. Enumerable.Range( 1, DocumentPresentation.MaximumColumns ).Select( count => new ViewChoice<int>( count, count == 1 ? UiText.ReadingOneColumn : UiText.Format( UiText.ReadingColumnsCount, count ) ) )
        ];
        return ReadingChoiceField( "ReadingColumnsField",
            UiText.ReadingColumns,
            "print-columns",
            columns,
            () => _runtime.Reading.Current.Columns ?? 1,
            count =>
            {
                // Columns belong to the continuous flow; printed sheets keep one column.
                if ( count != 1 )
                {
                    State.Flow = DocumentFlow.Continuous;
                }

                _ = ChooseReadingAsync( _runtime.Reading.Current with
                {
                    Columns = count == 1 ? null : count
                } );
            } );
    }

    private Control ReadingFontField()
    {
        ( ReadingFont Font, string Label )[] fonts =
            [ ( ReadingFont.Book, UiText.FollowBookCss ), ( ReadingFont.Serif, UiText.ReadingSerif ), ( ReadingFont.SansSerif, UiText.ReadingSans ), ( ReadingFont.Monospace, UiText.ReadingMono ) ];
        return ReadingChoiceField( "ReadingFontField",
            UiText.Font,
            "typography",
            [ .. fonts.Select( font => new ViewChoice<ReadingFont>( font.Font, font.Label ) ) ],
            () => _runtime.Reading.Current.Font,
            font => _ = ChooseReadingAsync( _runtime.Reading.Current with
            {
                Font = font
            } ) );
    }

    private Control AnnotationMarginSideField() => ReadingChoiceField( "AnnotationMarginSideField",
        UiText.AnnotationMarginSide,
        "panels",
        [ new( AnnotationMargin.None, UiText.AnnotationMarginNone ),
            new( AnnotationMargin.Left, UiText.AnnotationMarginLeft ),
            new( AnnotationMargin.Right, UiText.AnnotationMarginRight ),
            new( AnnotationMargin.Both, UiText.AnnotationMarginBoth ) ],
        () => State.AnnotationDisplay.Margin,
        margin => _ = ChangeAnnotationDisplayAsync( display => display with
        {
            Margin = margin
        } ) );

    /// <summary>A compact choice field of a reading ribbon that shows the value in use and applies another one when it is chosen.</summary>
    private Control ReadingChoiceField<T>( string name, string label, string icon, ViewChoice<T>[] choices, Func<T> current, Action<T> choose )
    {
        var choice = RegisterControl( _names, name, new ComboBox
        {
            ItemsSource = choices,
            Classes = { "studio-print-field-choice" }
        } );
        Describe( choice, label );
        ToolTip.SetTip( choice, label );
        choice.AttachedToVisualTree += ( _, _ ) => FitPrintChoice( choice );
        choice.SelectionChanged += ( _, _ ) =>
        {
            if ( !_showingReadingFields.Suppressed && choice.SelectedItem is ViewChoice<T> chosen )
            {
                choose( chosen.Value );
            }
        };
        ShowReadingField( () => choice.SelectedItem = choices.FirstOrDefault( item => EqualityComparer<T>.Default.Equals( item.Value, current() ) ) );
        var field = Row( Glyph( icon ), choice );
        field.Classes.Add( "studio-print-field" );
        return field;
    }

    private void ShowReadingField( Action show )
    {
        _choiceValueUpdates.Add( Shown );
        Shown();
        return;

        void Shown()
        {
            using ( _showingReadingFields.Enter() )
            {
                show();
            }
        }
    }

    /// <summary>A color swatch that makes the next highlight, underline or note in that color.</summary>
    private Button AnnotationSwatch( string color )
    {
        var button = Cmd( AnnotationColorPrefix + color, AnnotationNoteDialog.AnnotationColorLabel( color ), checkable: true );
        button.Content = new Border
        {
            Background = AnnotationBrush( color ),
            Classes = { "studio-annotation-swatch" }
        };
        button.Classes.Add( "studio-icon-command" );
        return button;
    }

    private void RegisterReadingRibbonCommands()
    {
        _commandRouter.RegisterPrefix( AnnotationColorPrefix, id => ChangeAnnotationDisplayAsync( display => display with
        {
            Color = id[ AnnotationColorPrefix.Length .. ]
        } ) );
        _commandRouter.Register( "reading-justify", () => ChooseReadingAsync( _runtime.Reading.Current with
        {
            Alignment = _runtime.Reading.Current.Alignment == TextAlignment.Justify ? null : TextAlignment.Justify
        } ) );
        _commandRouter.Register( "read-first", () => ReadAtChapterAsync( 0, true ), ReadingUnavailable );
        _commandRouter.Register( "read-last", () => ReadAtChapterAsync( int.MaxValue, false ), ReadingUnavailable );
        _commandRouter.Register( "read-previous-chapter", () => ReadAdjacentChapterAsync( - 1 ), ReadingUnavailable );
        _commandRouter.Register( "read-next-chapter", () => ReadAdjacentChapterAsync( 1 ), ReadingUnavailable );
        _commandRouter.Register( "read-previous-screen", () => ReadScreen( - 1 ), ReadingUnavailable );
        _commandRouter.Register( "read-next-screen", () => ReadScreen( 1 ), ReadingUnavailable );
    }

    private string? ReadingUnavailable() => Session.BookFor( State.ActiveSide )?.Documents.Count is > 0 ? null : UiText.OpenARevisionEPUBFirst;

    /// <summary>The checked state of the reading and annotation toggles: justified text and the color the next mark is made in.</summary>
    private void ShowReadingToggles()
    {
        ShowCommandToggle( "reading-justify", _runtime.Reading.Current.Alignment == TextAlignment.Justify );
        ShowCommandToggle( "annotations-show", State.AnnotationDisplay.Shown );
        foreach ( var color in ReadingAnnotations.Colors )
        {
            ShowCommandToggle( AnnotationColorPrefix + color, State.AnnotationDisplay.Color == color );
        }
    }

    /// <summary>Opens a spine document of the reading side, at its beginning or its end.</summary>
    private async Task ReadAtChapterAsync( int index, bool atStart )
    {
        var side = State.ActiveSide;
        var documents = Session.BookFor( side )!.Documents;
        var document = documents[ Math.Clamp( index, 0, documents.Count - 1 ) ];
        await OpenExplorerLocationAsync( new DocumentLocation( side, document.Path ) );
        if ( Views[ side ].DesignScroll is { } scroll )
        {
            if ( atStart )
            {
                scroll.ScrollToHome();
            }
            else
            {
                scroll.ScrollToEnd();
            }
        }
    }

    /// <summary>Opens the spine document before or after the one being read; at either end of the book it says so.</summary>
    private Task ReadAdjacentChapterAsync( int direction )
    {
        var side = State.ActiveSide;
        var documents = Session.BookFor( side )!.Documents;
        var reading = State.ReadingResources.GetValueOrDefault( side ) ?? State.ActivePath;
        var index = documents.Select( document => document.Path ).ToList().IndexOf( reading ?? "" ) + direction;
        if ( index >= 0 && index < documents.Count )
            return OpenExplorerLocationAsync( new DocumentLocation( side, documents[ index ].Path ) );

        GlobalStatus.Text = direction < 0 ? UiText.ReadAtFirstChapter : UiText.ReadAtLastChapter;
        return Task.CompletedTask;
    }

    /// <summary>Scrolls the reading view by one screen; the reading position follows as for any scroll.</summary>
    private void ReadScreen( int direction )
    {
        if ( Views[ State.ActiveSide ].DesignScroll is not { } scroll )
        {
            GlobalStatus.Text = UiText.ReadOpenDesignFirst;
            return;
        }

        if ( direction < 0 )
        {
            scroll.PageUp();
        }
        else
        {
            scroll.PageDown();
        }
    }
}
