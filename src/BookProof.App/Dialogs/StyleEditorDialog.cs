using Avalonia.Layout;

namespace BookProof.App.Dialogs;

/// <summary>Edits one reusable named style; the owner commits the result as a book transaction.</summary>
internal sealed class StyleEditorDialog : StudioDialog
{
    /// <summary>A combo box entry whose absent value keeps the current markup or inherits from the book.</summary>
    private sealed record OptionalChoice( string? Value, string AbsentLabel )
    {
        public override string ToString() => Value ?? AbsentLabel;
    }

    private readonly NamedStyle _original;
    private readonly Dictionary<string, TextBox> _values = [];
    private readonly TextBox _name, _css;
    private readonly ComboBox _tag;
    private readonly TextBlock _preview, _error;
    private readonly Button _apply;

    internal NamedStyle? Candidate { get; private set; }

    internal StyleEditorDialog( NamedStyle style, bool create = false )
    {
        Classes.Add( "studio-style-editor-dialog" );
        _original = BookStyles.Copy( style );
        Title = create ? UiText.CreateStyle : UiText.ModifyStyle2;
        CanResize = true;
        var root = new Grid
        {
            RowDefinitions = new( "Auto,*,Auto" ),
            Classes = { "studio-dialog-panel", "studio-dialog-panel-loose" }
        };
        root.Children.Add( new StackPanel
        {
            Classes = { "studio-style-editor-header" },
            Children =
            {
                new TextBlock
                {
                    Text = Title,
                    Classes = { "studio-dialog-title-large" },
                    FontWeight = FontWeight.SemiBold
                },
                new TextBlock
                {
                    Text = UiText.UpdateEveryParagraphUsingThisStyleExportUsesA,
                    TextWrapping = TextWrapping.Wrap,
                    Classes = { "studio-muted" }
                }
            }
        } );
        var form = new StackPanel
        {
            Classes = { "studio-style-editor-form" }
        };
        _name = Register( "StyleName", new TextBox
        {
            Text = BookStyles.DisplayName( style )
        } );
        OptionalChoice[] tags = [ new( null, UiText.KeepExistingTag ), .. HtmlGrammar.StyleBlocks.Select( tag => new OptionalChoice( tag, UiText.KeepExistingTag ) ) ];
        _tag = Register( "StyleTag",
            new ComboBox
            {
                ItemsSource = tags,
                SelectedItem = tags.FirstOrDefault( choice => choice.Value == style.Tag ) ?? tags[ 0 ],
                HorizontalAlignment = HorizontalAlignment.Stretch,
                IsEnabled = create
            } );
        ToolTip.SetTip( _tag, UiText.ExistingStylesKeepTheirSemanticTagCreateANew );
        form.Children.Add( Pair( UiText.StyleName, _name, UiText.ParagraphTag, _tag ) );
        form.Children.Add( Pair( UiText.FontFamily, Value( CssProperties.FontFamily, "Georgia, serif" ), UiText.FontSizeWithUnits, Value( CssProperties.FontSize, "1em" ) ) );
        form.Children.Add( Pair( UiText.Weight, Options( CssProperties.FontWeight, "normal", "bold", "400", "500", "600", "700" ), UiText.FontStyle, Options( CssProperties.FontStyle, "normal", "italic", "oblique" ) ) );
        form.Children.Add( Pair( UiText.TextColor, Value( CssProperties.Color, "#202020" ), UiText.Highlight, Value( CssProperties.BackgroundColor, "transparent" ) ) );
        form.Children.Add( Pair( UiText.Alignment, Options( CssProperties.TextAlign, "left", "center", "right", "justify", "start", "end" ), UiText.LineSpacing, Value( CssProperties.LineHeight, "1.4" ) ) );
        form.Children.Add( Pair( UiText.SpaceBefore, Value( CssProperties.MarginTop, "0em" ), UiText.SpaceAfter, Value( CssProperties.MarginBottom, "0.5em" ) ) );
        form.Children.Add( Pair( UiText.FirstLineIndent, Value( CssProperties.TextIndent, "1.25em" ), UiText.Decoration, Options( CssProperties.TextDecoration, "none", "underline", "line-through", "underline line-through" ) ) );
        _preview = Register( "StyleVisualPreview", new TextBlock
        {
            Text = UiText.TheJudgementOfTasteANamedStyleKeepsYour,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = StudioControls.Serif
        } );
        _css = Register( "StyleCssPreview", new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            FontFamily = StudioControls.Mono,
            Classes = { "studio-style-editor-css-preview" },
            TextWrapping = TextWrapping.NoWrap
        } );
        StudioControls.NameField( _css, UiText.GeneratedCSS );
        var details = new StackPanel
        {
            Classes = { "studio-style-editor-details" },
            Children =
            {
                new TextBlock
                {
                    Text = UiText.StylePreview,
                    FontWeight = FontWeight.SemiBold
                },
                Register( "StylePreviewPaper",
                    new Border
                {
                    Classes = { "studio-style-paper", "studio-style-editor-paper-preview" },
                    Child = _preview
                } ),
                new TextBlock
                {
                    Text = UiText.GeneratedCSS,
                    FontWeight = FontWeight.SemiBold
                },
                _css,
                new TextBlock
                {
                    Text = UiText.BlankFieldsInheritFromTheBookExistingInlineDeclarations,
                    TextWrapping = TextWrapping.Wrap,
                    Classes = { "studio-muted" }
                }
            }
        };
        var content = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "StyleEditor.Columns" )
        };
        content.Children.Add( new ScrollViewer
        {
            Content = form,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        } );
        StudioControls.Place( content, new ScrollViewer
        {
            Content = details,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        }, 0, 2 );
        StudioControls.Place( root, content, 1 );
        _error = Register( "StyleError", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-file-error" }
        } );
        _apply = Register( "StyleApply", new Button
        {
            Content = create ? UiText.CreateStyle : UiText.SaveStyle,
            Classes = { "studio-primary", "studio-style-editor-action" },
            IsDefault = true
        } );
        var cancel = CancelButton();
        cancel.Classes.Add( "studio-style-editor-action" );
        _apply.Click += ( _, _ ) =>
        {
            if ( Candidate is not null )
            {
                Close( Candidate );
            }
        };
        var footer = new Grid
        {
            ColumnDefinitions = new( "*,Auto" )
        };
        footer.Children.Add( _error );
        StudioControls.Place( footer, StudioControls.Row( cancel, _apply ), 0, 1 );
        StudioControls.Place( root, footer, 2 );
        Content = root;
        _name.TextChanged += ( _, _ ) => Refresh();
        _tag.SelectionChanged += ( _, _ ) => Refresh();
        foreach ( var field in _values.Values )
        {
            field.TextChanged += ( _, _ ) => Refresh();
        }

        Refresh();
    }

    private TextBox Value( string property, string placeholder )
    {
        var field = Register( "Style-" + property, new TextBox
        {
            Text = _original.Properties.GetValueOrDefault( property ) ?? "",
            PlaceholderText = placeholder
        } );
        _values[ property ] = field;
        return field;
    }

    private Control Options( string property, params string[] options )
    {
        var field = Value( property, options[ 0 ] );
        OptionalChoice[] choices = [ new( null, UiText.Inherit ), .. options.Select( option => new OptionalChoice( option, UiText.Inherit ) ) ];
        var selector = new ComboBox
        {
            ItemsSource = choices,
            SelectedItem = choices.FirstOrDefault( choice => choice.Value == field.Text ) ?? choices[ 0 ],
            Classes = { "studio-style-editor-option" },
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        selector.SelectionChanged += ( _, _ ) => field.Text = ( selector.SelectedItem as OptionalChoice )?.Value ?? "";
        return selector;
    }

    private void Refresh()
    {
        try
        {
            var properties = new Dictionary<string, string>( _original.Properties );
            foreach ( var ( key, field ) in _values )
            {
                if ( string.IsNullOrWhiteSpace( field.Text ) )
                {
                    properties.Remove( key );
                }
                else
                {
                    properties[ key ] = field.Text;
                }
            }
            Candidate = BookStyles.Validate( _original with
            {
                Name = _name.Text == BookStyles.DisplayName( _original ) ? _original.Name : _name.Text ?? "",
                Tag = ( _tag.SelectedItem as OptionalChoice )?.Value,
                Properties = properties
            } );
            _css.Text = Candidate.Css;
            _apply.IsEnabled = true;
            _error.Text = "";
            var p = Candidate.Properties;
            _preview.FontSize = StylePresentation.Length( p.GetValueOrDefault( CssProperties.FontSize ), StylePresentation.DefaultFontSize );
            _preview.FontWeight = StylePresentation.Weight( p.GetValueOrDefault( CssProperties.FontWeight ) );
            _preview.FontStyle = StylePresentation.Slant( p.GetValueOrDefault( CssProperties.FontStyle ) );
            _preview.Foreground = StylePresentation.Brush( p.GetValueOrDefault( CssProperties.Color ) ) ?? ( IBrush ) this.FindResource( "Studio.Document.LightInk" )!;
            _preview.Background = StylePresentation.Brush( p.GetValueOrDefault( CssProperties.BackgroundColor ) );
            _preview.TextAlignment = StylePresentation.Alignment( p.GetValueOrDefault( CssProperties.TextAlign ) );
            _preview.LineHeight = StylePresentation.LineHeight( p.GetValueOrDefault( CssProperties.LineHeight ), _preview.FontSize );
            _preview.FontFamily = StylePresentation.Font( p.GetValueOrDefault( CssProperties.FontFamily ) );
            _preview.TextDecorations = StylePresentation.Decorations( p.GetValueOrDefault( CssProperties.TextDecoration ) );
        }
        catch ( InvalidDataException ex )
        {
            Candidate = null;
            _apply.IsEnabled = false;
            _error.Text = ex.Message;
        }
    }
}
