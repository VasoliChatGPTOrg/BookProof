using Vipl.BookProof.DocumentSurfaces;
using Vipl.BookProof.DocumentSurfaces.Localization;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Reading;

/// <summary>
/// The Reading workspace's own ribbons: Reading for navigation, typography and flow, and Annotations for marks, ink, colors
/// and note margins. They place existing commands and give the reading preferences and annotation display direct fields;
/// neither renders the book nor annotates by itself.
/// </summary>
public sealed class ReadingFields( IReadingFieldHost host )
{
    private WorkspaceState State => host.State;

    /// <summary>Set while the reading fields show the values in use, so that what they are given is not taken as an edit.</summary>
    private readonly SuppressionScope _showingReadingFields = new();

    public Control CreateReadingField( RibbonFieldKind kind ) => kind switch
    {
        RibbonFieldKind.ReadingGallery => ReadingGallery(),
        RibbonFieldKind.ReadingFont => ReadingFontField(),
        RibbonFieldKind.ReadingScale => ReadingNumberField( "ReadingScaleField",
            DocumentSurfacesText.Zoom,
            "zoom-in",
            80,
            200,
            10,
            () => host.Preferences.Scale * 100,
            value => host.Preferences with
            {
                Scale = value / 100
            } ),
        RibbonFieldKind.ReadingLeading => ReadingNumberField( "ReadingLeadingField",
            ControlsText.LineSpacing,
            "line-spacing",
            1,
            3,
            .1m,
            () => host.Preferences.Leading ?? ReadingPreferences.BookLeading,
            value => host.Preferences with
            {
                Leading = value
            } ),
        RibbonFieldKind.ReadingWidth => ReadingNumberField( "ReadingWidthField",
            DocumentSurfacesText.PaperWidth,
            "fit-width",
            DocumentPresentation.MinimumDimension,
            DocumentPresentation.MaximumWidth,
            10,
            () => host.Preferences.Width ?? State.PresentationFor( State.ActiveSide ).Width,
            value => host.Preferences with
            {
                Width = value
            } ),
        RibbonFieldKind.ReadingColumns => ReadingColumnsField(),
        RibbonFieldKind.AnnotationColors => Column( Row( [ .. ReadingAnnotations.Colors.Take( 2 ).Select( AnnotationSwatch ) ] ),
            Row( [ .. ReadingAnnotations.Colors.Skip( 2 ).Select( AnnotationSwatch ) ] ) ),
        RibbonFieldKind.AnnotationMarginSide => AnnotationMarginSideField(),
        RibbonFieldKind.AnnotationMarginWidth => ReadingNumberField( "AnnotationMarginWidthField",
            ReadingText.AnnotationMarginWidth,
            "print-margins",
            AnnotationDisplay.MinimumMarginWidth,
            AnnotationDisplay.MaximumMarginWidth,
            10,
            () => State.AnnotationDisplay.MarginWidth,
            null,
            value => _ = host.ChangeAnnotationDisplayAsync( display => display with
            {
                MarginWidth = value
            } ) ),
        RibbonFieldKind.ComparisonOptions or RibbonFieldKind.ChangePosition => throw new ArgumentOutOfRangeException( nameof( kind ), kind, null ),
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
        var number = RegisterControl( host.Names, name, new NumericUpDown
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
                _ = host.ChooseReadingAsync( choose( ( double ) typed ) );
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
            new( DocumentPresentation.AutomaticColumns, ReadingText.ReadingColumnsAutomatic ),
            .. Enumerable.Range( 1, DocumentPresentation.MaximumColumns ).Select( count => new ViewChoice<int>( count, count == 1 ? ReadingText.ReadingOneColumn : ControlsText.Format( ReadingText.ReadingColumnsCount, count ) ) )
        ];
        return ReadingChoiceField( "ReadingColumnsField",
            ReadingText.ReadingColumns,
            "print-columns",
            columns,
            () => host.Preferences.Columns ?? 1,
            count =>
            {
                // Columns belong to the continuous flow; printed sheets keep one column.
                if ( count != 1 )
                {
                    State.Flow = DocumentFlow.Continuous;
                }

                _ = host.ChooseReadingAsync( host.Preferences with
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
            () => host.Preferences.Font,
            font => _ = host.ChooseReadingAsync( host.Preferences with
            {
                Font = font
            } ) );
    }

    private Control AnnotationMarginSideField() => ReadingChoiceField( "AnnotationMarginSideField",
        ReadingText.AnnotationMarginSide,
        "panels",
        [ new( AnnotationMargin.None, ReadingText.AnnotationMarginNone ),
            new( AnnotationMargin.Left, ReadingText.AnnotationMarginLeft ),
            new( AnnotationMargin.Right, ReadingText.AnnotationMarginRight ),
            new( AnnotationMargin.Both, ReadingText.AnnotationMarginBoth ) ],
        () => State.AnnotationDisplay.Margin,
        margin => _ = host.ChangeAnnotationDisplayAsync( display => display with
        {
            Margin = margin
        } ) );

    /// <summary>A compact choice field of a reading ribbon that shows the value in use and applies another one when it is chosen.</summary>
    private Control ReadingChoiceField<T>( string name, string label, string icon, ViewChoice<T>[] choices, Func<T> current, Action<T> choose )
    {
        var choice = RegisterControl( host.Names, name, new ComboBox
        {
            ItemsSource = choices,
            Classes = { StudioClasses.PrintFieldChoice }
        } );
        Describe( choice, label );
        ToolTip.SetTip( choice, label );
        choice.AttachedToVisualTree += ( _, _ ) => FitChoice( choice );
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
        host.RegisterRefresh( Shown );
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
        var button = host.Cmd( AnnotationDisplayCommands.Swatch( color ), AnnotationNoteDialog.AnnotationColorLabel( color ), checkable: true );
        button.Content = new Border
        {
            Background = host.AnnotationBrush( color ),
            Classes = { StudioClasses.AnnotationSwatch }
        };
        button.Classes.Add( StudioClasses.IconCommand );
        return button;
    }

    private Button ReadingGallery()
    {
        var panel = new StackPanel();
        var flyout = new Flyout
        {
            Content = panel
        };
        foreach ( var ( id, scheme ) in Schemes )
        {
            var button = host.Cmd( id, ReadingCaption( scheme ) );
            button.Click += ( _, _ ) => flyout.Hide();
            panel.Children.Add( button );
        }
        var settings = host.Cmd( "reading-settings", DocumentSurfacesText.ReadingSettings, "settings" );
        settings.Click += ( _, _ ) => flyout.Hide();
        panel.Children.Add( settings );
        return host.ChoiceTrigger( DocumentSurfacesText.RibbonReadingStyle, flyout, () => ReadingCaption( host.Preferences.Scheme ) );
    }

    public static ImmutableArray<( string Id, ReadingScheme Scheme )> Schemes { get; } =
    [
        ( "reading-book", ReadingScheme.Book ), ( "reading-light", ReadingScheme.Light ),
        ( "reading-sepia", ReadingScheme.Sepia ), ( "reading-dark", ReadingScheme.Dark )
    ];

    private static string ReadingCaption( ReadingScheme scheme ) => scheme switch
    {
        ReadingScheme.Light => ControlsText.Light,
        ReadingScheme.Dark => ControlsText.Dark,
        ReadingScheme.Sepia => DocumentSurfacesText.ReadingSepia,
        _ => DocumentSurfacesText.FollowBookCss
    };

    public Task ToggleJustificationAsync() => host.ChooseReadingAsync( host.Preferences with
    {
        Alignment = host.Preferences.Alignment == TextAlignment.Justify ? null : TextAlignment.Justify
    } );

    /// <summary>The checked state of the reading and annotation toggles: justified text and the color the next mark is made in.</summary>
    public void ShowReadingToggles()
    {
        host.ShowCommandToggle( ReadingNavigationCommands.Justify, host.Preferences.Alignment == TextAlignment.Justify );
        host.ShowCommandToggle( AnnotationDisplayCommands.Show, State.AnnotationDisplay.Shown );
        foreach ( var color in ReadingAnnotations.Colors )
        {
            host.ShowCommandToggle( AnnotationDisplayCommands.Swatch( color ), State.AnnotationDisplay.Color == color );
        }
    }

    public void ScrollToBoundary( BookSide side, bool atStart )
    {
        if ( host.Scroll( side ) is not { } scroll )
            return;
        if ( atStart )
        {
            scroll.ScrollToHome();
        }
        else
        {
            scroll.ScrollToEnd();
        }
    }

    public bool ReadScreen( BookSide side, int direction )
    {
        if ( host.Scroll( side ) is not { } scroll )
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
