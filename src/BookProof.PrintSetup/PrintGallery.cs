namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The flyout of a ribbon button that offers the values of one print setting, as the V17 paper and margin menus do (#415,
/// #416): the setting with its value now, the choices with the current one marked, and below them what leads further. A
/// choice is an edit of the same profile as the inspector's, with the same undo step.
/// </summary>
internal sealed class PrintGallery
{
    private readonly TextBlock _current = Text( "", StudioClasses.Muted );
    private readonly StackPanel _panel;

    /// <param name="title">The title of the command that opens the gallery.</param>
    /// <param name="choices">Holds the choices and scrolls where they are higher than the gallery.</param>
    /// <param name="show">Lists the choices for the profile as it stands, each time the gallery opens, and returns the value to show beside the title.</param>
    public PrintGallery( string title, Control choices, Func<string> show )
    {
        Flyout = new()
        {
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            FlyoutPresenterClasses = { StudioClasses.GalleryFlyout }
        };
        Flyout.Opening += ( _, _ ) => _current.Text = show();
        Flyout.Content = _panel = new()
        {
            Classes = { StudioClasses.GalleryPanel },
            Children =
            {
                new StackPanel
                {
                    Classes = { StudioClasses.GalleryHeader },
                    Children = { Text( title, StudioClasses.Strong ), _current }
                },
                new ScrollViewer
                {
                    Classes = { StudioClasses.GalleryScroll },
                    Content = choices
                }
            }
        };
    }

    public Flyout Flyout { get; }

    /// <summary>Whether every choice keeps room for the mark of the current one, so that what stands before it lines up.</summary>
    public bool LinesUp { get; init; }

    /// <summary>Makes the gallery this wide, or as wide as a narrow window leaves room for, and returns the width it has.</summary>
    public double Fit( double width )
    {
        if ( Flyout.Target is { } target && TopLevel.GetTopLevel( target ) is { } window )
        {
            width = Math.Min( width, Math.Max( window.ClientSize.Width - 2 * StudioLayout.Number( "PrintGallery.WindowInset" ), 0 ) );
        }

        return _panel.Width = width;
    }

    /// <summary>One choice: it closes the gallery and is stated. The current one is outlined and has a mark in a last column of its own.</summary>
    /// <param name="id">What identifies the choice.</param>
    /// <param name="content">What the choice shows.</param>
    /// <param name="name">The choice in one line, for its tooltip and for a screen reader.</param>
    /// <param name="current">Whether the profile resolves to this choice.</param>
    /// <param name="choose">States the choice.</param>
    public Button Choice( string id, Grid content, string name, bool current, Action choose )
    {
        content.ColumnDefinitions.Add( new( GridLength.Auto ) );
        Place( content, new Border
        {
            Child = Glyph( "accept" ),
            IsVisible = current || LinesUp,
            Opacity = current ? 1 : 0
        }, 0, content.ColumnDefinitions.Count - 1 );
        var button = new Button
        {
            Tag = id,
            Content = content,
            Classes =
            {
                StudioClasses.Command, StudioClasses.GalleryListAction, StudioClasses.LayoutChoice
            }
        };
        button.Classes.Set( StudioClasses.Selected, current );
        Describe( button, name );
        button.Click += ( _, _ ) =>
        {
            Flyout.Hide();
            choose();
        };
        return button;
    }

    /// <summary>Explains the choices below them.</summary>
    public void Explain( string note )
    {
        var text = WrappedText( note );
        text.Classes.Add( StudioClasses.Muted );
        _panel.Children.Add( text );
    }

    /// <summary>Ends the gallery with the buttons that lead further than its choices; using one closes the gallery.</summary>
    public void End( params Button[] further )
    {
        StackPanel lines = new();
        lines.Children.AddRange( further );
        _panel.Children.Add( new Border
        {
            Classes = { StudioClasses.GalleryFooter },
            Child = lines
        } );
        foreach ( var button in further )
        {
            button.Click += ( _, _ ) => Flyout.Hide();
        }
    }
}
