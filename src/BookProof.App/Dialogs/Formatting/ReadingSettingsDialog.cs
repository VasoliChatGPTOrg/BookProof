namespace BookProof.App.Dialogs.Formatting;

internal sealed class ReadingSettingsDialog : StudioDialog
{
    internal ReadingSettingsDialog( ReadingPreferences value )
    {
        Title = UiText.ReadingSettings;
        Classes.Add( "studio-presentation-dialog" );
        var form = new StackPanel
        {
            Classes = { "studio-dialog-form" }
        };
        Action? refresh = null;
        var scheme = Field( UiText.RibbonReadingStyle,
            value.Scheme,
            ( ReadingScheme.Book, UiText.FollowBookCss ),
            ( ReadingScheme.Light, UiText.Light ),
            ( ReadingScheme.Sepia, UiText.ReadingSepia ),
            ( ReadingScheme.Dark, UiText.Dark ) );
        var font = Field( UiText.Font,
            value.Font,
            ( ReadingFont.Book, UiText.FollowBookCss ),
            ( ReadingFont.Serif, UiText.ReadingSerif ),
            ( ReadingFont.SansSerif, UiText.ReadingSans ),
            ( ReadingFont.Monospace, UiText.ReadingMono ) );
        var scale = Field( UiText.Zoom, value.Scale, ( .8, "80%" ), ( 1d, "100%" ), ( 1.2, "120%" ), ( 1.5, "150%" ), ( 2d, "200%" ) );
        var leading = Number( UiText.LineSpacing, value.Leading, 1, 3, .1m );
        var width = Number( UiText.PaperWidth, value.Width, DocumentPresentation.MinimumDimension, DocumentPresentation.MaximumWidth, 10 );
        var margin = Number( UiText.ReadingMargins, value.Margin, 0, 150, 5 );
        var alignment = Field<TextAlignment?>( UiText.Alignment,
            value.Alignment,
            ( null, UiText.FollowBookCss ),
            ( TextAlignment.Left, UiText.AlignLeft ),
            ( TextAlignment.Justify, UiText.Justify ),
            ( TextAlignment.Center, UiText.Center ),
            ( TextAlignment.Right, UiText.AlignRight ) );
        var page = new Border
        {
            Classes = { "studio-design-paper" }
        };
        ReadingPreferences Choice() => new( scheme(), font(), scale(), leading(), width(), margin(), alignment() );
        refresh = () =>
        {
            var choice = Choice();
            var paper = choice.ApplyTo( new DocumentPresentation() );
            var renderer = new DesignTextRenderer( this, BookSide.Revision, false, null, paper, reading: choice );
            var block = renderer.CreateBlock( ImmutableDictionary<string, string>.Empty, HtmlTags.Paragraph, 1 );
            block.Text = UiText.FontPreviewSample;
            page.Background = renderer.Paper;
            page.Padding = new Thickness( paper.Left, paper.Top, paper.Right, paper.Bottom );
            page.MaxWidth = paper.Width;
            page.Child = block;
        };
        Opened += ( _, _ ) => refresh();
        form.Children.Add( page );
        form.Children.Add( ActionButton( "ResetReadingPreferences", UiText.FollowBookCss, () => Close( new ReadingPreferences() ) ) );
        Content = ScrollingForm( [ DialogTitle( Title ) ],
            PrimaryButton( UiText.Apply, Choice ),
            form );

        Func<T> Field<T>( string label, T current, params ( T Value, string Caption )[] items )
        {
            var choices = items.Select( item => new ViewChoice<T>( item.Value, item.Caption ) ).ToArray();
            var box = new ComboBox
            {
                ItemsSource = choices,
                SelectedItem = choices.FirstOrDefault( choice => EqualityComparer<T>.Default.Equals( choice.Value, current ) ) ?? choices[ 0 ]
            };
            box.SelectionChanged += ( _, _ ) => refresh?.Invoke();
            StudioControls.Describe( box, label );
            form.Children.Add( StudioControls.Row( StudioControls.Text( label ), box ) );
            return () => ( ( ViewChoice<T> ) box.SelectedItem! ).Value;
        }

        Func<double?> Number( string label, double? current, decimal min, decimal max, decimal step )
        {
            var input = new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                Increment = step,
                Value = ( decimal? ) current
            };
            input.ValueChanged += ( _, _ ) => refresh?.Invoke();
            StudioControls.Describe( input, label );
            form.Children.Add( StudioControls.Row( StudioControls.Text( label ), input ) );
            return () => ( double? ) input.Value;
        }
    }
}

internal sealed class RibbonColorDialog : StudioDialog
{
    internal RibbonColorDialog()
    {
        Title = UiText.ColorCssValue;
        Classes.Add( "studio-ribbon-notice" );
        var input = TextField( "RibbonColorValue", "#000000", Title );
        var swatch = new Border
        {
            Classes = { "studio-palette-sample" },
            Background = Brushes.Black
        };
        var apply = PrimaryButton( UiText.Apply, () => input.Text );
        input.TextChanged += ( _, _ ) =>
        {
            var color = input.Text;
            apply.IsEnabled = color is { Length: 7 } && color[ 0 ] == '#' && Color.TryParse( color, out _ );
            if ( apply.IsEnabled )
            {
                swatch.Background = Brush.Parse( color! );
            }
        };
        SizeToContent = SizeToContent.WidthAndHeight;
        Content = ScrollingForm( [ DialogTitle( Title ) ], apply, StudioControls.Row( swatch, input ) );
    }
}
