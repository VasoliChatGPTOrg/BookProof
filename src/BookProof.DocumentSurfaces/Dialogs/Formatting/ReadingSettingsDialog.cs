namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>
/// Reading preferences change how the book is shown on this computer and never the book. Every numeric field shows the
/// value in use: the book's own while the field follows the book, and the reader's once it is edited.
/// </summary>
public sealed class ReadingSettingsDialog : DialogView
{
    private readonly List<Action> _followBook = [];

    public ReadingSettingsDialog( ReadingPreferences value, DocumentPresentation? book = null )
    {
        CanResize = true;
        Title = DocumentSurfacesText.ReadingSettings;
        Classes.Add( StudioClasses.PresentationDialog );
        Classes.Add( StudioClasses.ReadingDialog );
        var bookPaper = DocumentPresentation.Normalize( book );
        var fields = new Grid
        {
            ColumnDefinitions = new( "Auto,*,Auto" ),
            Classes = { StudioClasses.ReadingFields }
        };
        Action? refresh = null;
        var scheme = Field( DocumentSurfacesText.RibbonReadingStyle,
            value.Scheme,
            ReadingScheme.Book,
            ( ReadingScheme.Book, DocumentSurfacesText.FollowBookCss ),
            ( ReadingScheme.Light, ControlsText.Light ),
            ( ReadingScheme.Sepia, DocumentSurfacesText.ReadingSepia ),
            ( ReadingScheme.Dark, ControlsText.Dark ) );
        var font = Field( DocumentSurfacesText.Font,
            value.Font,
            ReadingFont.Book,
            ( ReadingFont.Book, DocumentSurfacesText.FollowBookCss ),
            ( ReadingFont.Serif, DocumentSurfacesText.ReadingSerif ),
            ( ReadingFont.SansSerif, DocumentSurfacesText.ReadingSans ),
            ( ReadingFont.Monospace, DocumentSurfacesText.ReadingMono ) );
        var scale = Field( DocumentSurfacesText.Zoom, value.Scale, 1d, ( .8, "80%" ), ( 1d, "100%" ), ( 1.2, "120%" ), ( 1.5, "150%" ), ( 2d, "200%" ) );
        var leading = Number( ControlsText.LineSpacing, value.Leading, ReadingPreferences.BookLeading, 1, 3, .1m, "0.0" );
        var width = Number( DocumentSurfacesText.PaperWidth, value.Width, bookPaper.Width, DocumentPresentation.MinimumDimension, DocumentPresentation.MaximumWidth, 10, "0" );
        var margin = Number( DocumentSurfacesText.ReadingMargins, value.Margin, bookPaper.Left, 0, 150, 5, "0" );
        var alignment = Field( ControlsText.Alignment,
            value.Alignment,
            null,
            ( null, DocumentSurfacesText.FollowBookCss ),
            ( TextAlignment.Left, ControlsText.AlignLeft ),
            ( TextAlignment.Justify, DocumentSurfacesText.Justify ),
            ( TextAlignment.Center, DocumentSurfacesText.Center ),
            ( TextAlignment.Right, ControlsText.AlignRight ) );
        var page = new Border
        {
            Classes = { StudioClasses.Markers.DesignPaper }
        };
        refresh = () =>
        {
            var choice = Choice();
            var paper = choice.ApplyTo( bookPaper );
            var renderer = new DesignTextRenderer( this, BookSide.Revision, false, null, paper, reading: choice );
            page.Background = renderer.Paper;
            page.Padding = new Thickness( paper.Left, paper.Top, paper.Right, paper.Bottom );
            page.MaxWidth = paper.Width;
            page.Child = SamplePage( renderer );
        };
        Opened += ( _, _ ) => refresh();
        var reset = Forms.ActionButton( "ResetReadingPreferences", DocumentSurfacesText.FollowBookCss, () =>
        {
            foreach ( var follow in _followBook )
            {
                follow();
            }

            refresh();
        } );
        reset.Classes.Add( StudioClasses.ReadingReset );
        var form = new StackPanel
        {
            Classes = { StudioClasses.DialogForm, StudioClasses.ReadingForm },
            Children = { fields, reset, page }
        };
        Content = Forms.ScrollingForm( [ DialogTitle( Title ) ],
            Forms.PrimaryButton( ControlsText.Apply, Choice ),
            form );
        return;

        // The columns and their breaks are chosen in the Reading ribbon (#434); the dialog keeps them.
        ReadingPreferences Choice() => new( scheme(), font(), scale(), leading(), width(), margin(), alignment(), value.Columns, value.BreakAtPages );

        void AddRow( string label, Control field, Control? state = null )
        {
            var row = fields.RowDefinitions.Count;
            fields.RowDefinitions.Add( new( GridLength.Auto ) );
            Describe( field, label );
            fields.Children.Add( At( Text( label ), row ) );
            fields.Children.Add( At( field, row, 1 ) );
            if ( state is not null )
            {
                fields.Children.Add( At( state, row, 2 ) );
            }
        }

        Func<T> Field<T>( string label, T current, T followed, params ( T Value, string Caption )[] items )
        {
            var choices = items.Select( item => new ViewChoice<T>( item.Value, item.Caption ) ).ToArray();
            var box = new ComboBox
            {
                ItemsSource = choices,
                SelectedItem = Find( current )
            };
            box.SelectionChanged += ( _, _ ) => refresh?.Invoke();
            _followBook.Add( () => box.SelectedItem = Find( followed ) );
            AddRow( label, box );
            return () => ( ( ViewChoice<T> ) box.SelectedItem! ).Value;
            ViewChoice<T> Find( T wanted ) => choices.FirstOrDefault( choice => EqualityComparer<T>.Default.Equals( choice.Value, wanted ) ) ?? choices[ 0 ];
        }

        Func<double?> Number( string label, double? current, double followed, decimal min, decimal max, decimal step, string format )
        {
            var input = new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                Increment = step,
                FormatString = format,
                Value = ( decimal ) ( current ?? followed )
            };
            var follows = new CheckBox
            {
                Content = DocumentSurfacesText.FollowBookCss,
                IsChecked = current is null
            };
            Describe( follows, ControlsText.Format( ControlsText.TwoPartDetail, label, DocumentSurfacesText.FollowBookCss ) );
            var restoring = false;

            // An edited value is the reader's own; following the book again shows the book's value.
            input.ValueChanged += ( _, _ ) =>
            {
                if ( !restoring )
                {
                    follows.IsChecked = false;
                }

                refresh?.Invoke();
            };
            follows.IsCheckedChanged += ( _, _ ) =>
            {
                if ( follows.IsChecked == true && !restoring )
                {
                    Follow();
                }

                refresh?.Invoke();
            };
            _followBook.Add( Follow );
            AddRow( label, input, follows );
            return () => follows.IsChecked == true || input.Value is null ? null : ( double ) input.Value;

            void Follow()
            {
                restoring = true;
                input.Value = ( decimal ) followed;
                follows.IsChecked = true;
                restoring = false;
            }
        }
    }

    /// <summary>A heading, two paragraphs and a footnote, so that size, spacing, measure and alignment are all visible.</summary>
    private static StackPanel SamplePage( DesignTextRenderer renderer )
    {
        var sample = new StackPanel
        {
            Classes = { StudioClasses.ReadingSample }
        };
        ( string Tag, string Text, Dictionary<string, string> Css )[] blocks =
        [
            ( HtmlTags.Heading1, DocumentSurfacesText.ReadingSampleTitle, new()
            {
                [ CssProperties.FontSize ] = "24px", [ CssProperties.FontWeight ] = "bold"
            } ),
            ( HtmlTags.Paragraph, DocumentSurfacesText.ReadingSampleFirst, [] ),
            ( HtmlTags.Paragraph, DocumentSurfacesText.ReadingSampleSecond, [] ),
            ( HtmlTags.Paragraph, DocumentSurfacesText.ReadingSampleNote, new()
            {
                [ CssProperties.FontSize ] = "13px"
            } )
        ];
        foreach ( var ( tag, text, css ) in blocks )
        {
            var block = renderer.CreateBlock( css, tag, 1 );
            block.Text = text;
            sample.Children.Add( block );
        }

        return sample;
    }
}

public sealed class RibbonColorDialog : DialogView
{
    public RibbonColorDialog()
    {
        CanResize = true;
        Title = DocumentSurfacesText.ColorCssValue;
        Classes.Add( StudioClasses.RibbonNotice );
        var input = Forms.TextField( "RibbonColorValue", "#000000", Title );
        var swatch = new Border
        {
            Classes = { StudioClasses.PaletteSample },
            Background = Brushes.Black
        };
        var apply = Forms.PrimaryButton( ControlsText.Apply, () => input.Text );
        input.TextChanged += ( _, _ ) =>
        {
            var color = input.Text;
            apply.IsEnabled = color is [ '#', _, _, _, _, _, _ ] && Color.TryParse( color, out _ );
            if ( apply.IsEnabled )
            {
                swatch.Background = Brush.Parse( color! );
            }
        };
        SizeToContent = SizeToContent.WidthAndHeight;
        Content = Forms.ScrollingForm( [ DialogTitle( Title ) ], apply, Row( swatch, input ) );
    }
}
