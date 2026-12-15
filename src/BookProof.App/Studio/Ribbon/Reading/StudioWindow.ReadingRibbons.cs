using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

/// <summary>
/// The Reading workspace's own ribbons: Reading for navigation, typography and flow, and Annotations for marks, ink, colors
/// and note margins. They place existing commands and give the reading preferences and annotation display direct fields;
/// neither renders the book nor annotates by itself.
/// </summary>
public sealed partial class StudioWindow
{
    /// <summary>Set while the reading fields show the values in use, so that what they are given is not taken as an edit.</summary>
    private readonly SuppressionScope _showingReadingFields = new();

    private Control CreateReadingField( RibbonFieldKind kind ) => kind switch
    {
        RibbonFieldKind.ReadingGallery => ReadingGallery(),
        RibbonFieldKind.ReadingFont => ReadingFontField(),
        RibbonFieldKind.ReadingScale => ReadingNumberField( "ReadingScaleField",
            DocumentSurfacesText.Zoom,
            "zoom-in",
            80,
            200,
            10,
            () => _runtime.Reading.Current.Scale * 100,
            value => _runtime.Reading.Current with
            {
                Scale = value / 100
            } ),
        RibbonFieldKind.ReadingLeading => ReadingNumberField( "ReadingLeadingField",
            ControlsText.LineSpacing,
            "line-spacing",
            1,
            3,
            .1m,
            () => _runtime.Reading.Current.Leading ?? ReadingPreferences.BookLeading,
            value => _runtime.Reading.Current with
            {
                Leading = value
            } ),
        RibbonFieldKind.ReadingWidth => ReadingNumberField( "ReadingWidthField",
            DocumentSurfacesText.PaperWidth,
            "fit-width",
            DocumentPresentation.MinimumDimension,
            DocumentPresentation.MaximumWidth,
            10,
            () => _runtime.Reading.Current.Width ?? State.PresentationFor( State.ActiveSide ).Width,
            value => _runtime.Reading.Current with
            {
                Width = value
            } ),
        RibbonFieldKind.ReadingColumns => ReadingColumnsField(),
        RibbonFieldKind.AnnotationColors => Column( Row( [ .. ReadingAnnotations.Colors.Take( 2 ).Select( AnnotationSwatch ) ] ),
            Row( [ .. ReadingAnnotations.Colors.Skip( 2 ).Select( AnnotationSwatch ) ] ) ),
        RibbonFieldKind.AnnotationMarginSide => AnnotationMarginSideField(),
        RibbonFieldKind.AnnotationMarginWidth => ReadingNumberField( "AnnotationMarginWidthField",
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
            } ) ),
        _ => throw new ArgumentOutOfRangeException( nameof( kind ) )
    };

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
            Classes = { StudioClasses.PrintFieldNumber }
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
            [ ( ReadingFont.Book, DocumentSurfacesText.FollowBookCss ), ( ReadingFont.Serif, DocumentSurfacesText.ReadingSerif ), ( ReadingFont.SansSerif, DocumentSurfacesText.ReadingSans ), ( ReadingFont.Monospace, DocumentSurfacesText.ReadingMono ) ];
        return ReadingChoiceField( "ReadingFontField",
            DocumentSurfacesText.Font,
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
            Classes = { StudioClasses.PrintFieldChoice }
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
        var button = Cmd( AnnotationDisplayCommands.Swatch( color ), AnnotationNoteDialog.AnnotationColorLabel( color ), checkable: true );
        button.Content = new Border
        {
            Background = AnnotationBrush( color ),
            Classes = { StudioClasses.AnnotationSwatch }
        };
        button.Classes.Add( StudioClasses.IconCommand );
        return button;
    }

    private void RegisterReadingRibbonCommands()
    {
        ReadingNavigationCommands navigation = new( () => _closed ? null : Session, UiText.Lookup );
        navigation.Register( _commandRouter, new( ToggleJustificationAsync, location => OpenExplorerLocationAsync( location ),
            ScrollToBoundary, ReadScreen, message => GlobalStatus.Text = message ) );
    }

    private Task ToggleJustificationAsync() => ChooseReadingAsync( _runtime.Reading.Current with
    {
        Alignment = _runtime.Reading.Current.Alignment == TextAlignment.Justify ? null : TextAlignment.Justify
    } );

    /// <summary>The checked state of the reading and annotation toggles: justified text and the color the next mark is made in.</summary>
    private void ShowReadingToggles()
    {
        ShowCommandToggle( ReadingNavigationCommands.Justify, _runtime.Reading.Current.Alignment == TextAlignment.Justify );
        ShowCommandToggle( AnnotationDisplayCommands.Show, State.AnnotationDisplay.Shown );
        foreach ( var color in ReadingAnnotations.Colors )
        {
            ShowCommandToggle( AnnotationDisplayCommands.Swatch( color ), State.AnnotationDisplay.Color == color );
        }
    }

    private void ScrollToBoundary( BookSide side, bool atStart )
    {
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

    private bool ReadScreen( BookSide side, int direction )
    {
        if ( Views[ side ].DesignScroll is not { } scroll )
            return false;
        if ( direction < 0 )
        {
            scroll.PageUp();
        }
        else
        {
            scroll.PageDown();
        }
        return true;
    }
}
