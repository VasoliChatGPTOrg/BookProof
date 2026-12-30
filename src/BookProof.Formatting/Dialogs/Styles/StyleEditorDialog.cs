using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace Vipl.BookProof.Formatting;

/// <summary>Edits one reusable named style; the owner commits the result as a book transaction.</summary>
public sealed class StyleEditorDialog : DialogView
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
    private readonly TextBlock _preview, _error, _inheritance;
    private readonly StyleEditorContext _context;
    private readonly List<Action> _swatchUpdates = [];

    // The colors offered beside a color field; any other valid CSS color can still be typed.
    private static readonly string[] Palette = [ "#000000", "#444444", "#777777", "#ffffff", "#8b0000", "#b35c00", "#006400", "#00008b", "#5b2a86", "#fff59d" ];
    private const double MinimumLineHeight = 0.5;
    private const string PaperInkResource = "Studio.Document.LightInk";
    private readonly Button _apply;

    public NamedStyle? Candidate { get; private set; }

    public StyleEditorDialog( NamedStyle style, bool create = false, StyleEditorContext? context = null )
    {
        _context = context ?? new();
        Classes.Add( StudioClasses.StyleEditorDialog );
        _original = BookStyles.Copy( style );
        Title = create ? FormattingText.CreateStyle : FormattingText.ModifyStyle2;
        CanResize = true;
        var header = new StackPanel
        {
            Classes = { StudioClasses.StyleEditorHeader },
            Children =
            {
                AsHeading( new()
                {
                    Text = Title,
                    Classes = { StudioClasses.DialogTitleLarge },
                    FontWeight = FontWeight.SemiBold
                }, 1 ),
                new TextBlock
                {
                    Text = FormattingText.UpdateEveryParagraphUsingThisStyleExportUsesA,
                    TextWrapping = TextWrapping.Wrap,
                    Classes = { StudioClasses.Muted }
                },
                // Every use changes with the definition, so the editor says how many there are.
                Forms.Register( "StyleUsage",
                    new TextBlock
                {
                    Text = _context.Uses is { } uses ? uses == 0 ? FormattingText.StyleNotUsedYet : ControlsText.Format( FormattingText.StyleUsedByElements, uses ) : "",
                    IsVisible = _context.Uses is not null,
                    TextWrapping = TextWrapping.Wrap,
                    Classes = { StudioClasses.Muted }
                } )
            }
        };
        var form = new StackPanel
        {
            Classes = { StudioClasses.StyleEditorForm }
        };
        _name = Forms.Register( "StyleName", new TextBox
        {
            Text = BookStyles.DisplayName( style )
        } );
        OptionalChoice[] tags = [ new( null, FormattingText.KeepExistingTag ), .. HtmlGrammar.StyleBlocks.Select( tag => new OptionalChoice( tag, FormattingText.KeepExistingTag ) ) ];
        _tag = Forms.Register( "StyleTag",
            new ComboBox
            {
                ItemsSource = tags,
                SelectedItem = tags.FirstOrDefault( choice => choice.Value == style.Tag ) ?? tags[ 0 ],
                HorizontalAlignment = HorizontalAlignment.Stretch,
                IsEnabled = create
            } );
        ToolTip.SetTip( _tag, FormattingText.ExistingStylesKeepTheirSemanticTagCreateANew );
        form.Children.Add( Pair( FormattingText.StyleName, _name, FormattingText.ParagraphTag, _tag ) );
        form.Children.Add( Pair( FormattingText.FontFamily,
            FontField( FormattingText.FontFamily ),
            FormattingText.FontSizeWithUnits,
            Stepped( CssProperties.FontSize, "1em", FormattingText.FontSizeWithUnits, FontSizeSteps.Step ) ) );
        form.Children.Add( Pair( FormattingText.Weight, Options( CssProperties.FontWeight, "normal", "bold", "400", "500", "600", "700" ), FormattingText.FontStyle, Options( CssProperties.FontStyle, "normal", "italic", "oblique" ) ) );
        form.Children.Add( Pair( FormattingText.TextColor, ColorField( CssProperties.Color, "#202020", FormattingText.TextColor ), FormattingText.Highlight, ColorField( CssProperties.BackgroundColor, "transparent", FormattingText.Highlight ) ) );
        form.Children.Add( Pair( ControlsText.Alignment,
            Options( CssProperties.TextAlign, "left", "center", "right", "justify", "start", "end" ),
            ControlsText.LineSpacing,
            Stepped( CssProperties.LineHeight, "1.4", ControlsText.LineSpacing, ( value, larger ) => CssLengthSteps.Step( value, "1.4", larger, MinimumLineHeight ) ) ) );
        form.Children.Add( Pair( FormattingText.SpaceBefore, Length( CssProperties.MarginTop, "0em", FormattingText.SpaceBefore ), FormattingText.SpaceAfter, Length( CssProperties.MarginBottom, "0.5em", FormattingText.SpaceAfter ) ) );
        form.Children.Add( Pair( FormattingText.FirstLineIndent, Length( CssProperties.TextIndent, "1.25em", FormattingText.FirstLineIndent, double.NegativeInfinity ), FormattingText.Decoration,
            Options( CssProperties.TextDecoration, "none", "underline", "line-through", "underline line-through" ) ) );
        _preview = Forms.Register( "StyleVisualPreview", new TextBlock
        {
            Text = FormattingText.TheJudgementOfTasteANamedStyleKeepsYour,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = Serif
        } );
        _css = Forms.Register( "StyleCssPreview", new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            FontFamily = Mono,
            FlowDirection = FlowDirection.LeftToRight,
            Classes = { StudioClasses.StyleEditorCssPreview },
            TextWrapping = TextWrapping.NoWrap
        } );
        NameField( _css, FormattingText.GeneratedCSS );
        _inheritance = Forms.Register( "StyleInheritance", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.Muted }
        } );
        var details = new StackPanel
        {
            Classes = { StudioClasses.StyleEditorDetails },
            Children =
            {
                new TextBlock
                {
                    Text = FormattingText.StylePreview,
                    FontWeight = FontWeight.SemiBold
                },
                Forms.Register( "StylePreviewPaper",
                    new Border
                {
                    Classes = { StudioClasses.StylePaper, StudioClasses.StyleEditorPaperPreview },
                    Child = _preview
                } ),
                new TextBlock
                {
                    Text = FormattingText.GeneratedCSS,
                    FontWeight = FontWeight.SemiBold
                },
                _css,
                _inheritance,
                new TextBlock
                {
                    Text = FormattingText.BlankFieldsInheritFromTheBookExistingInlineDeclarations,
                    TextWrapping = TextWrapping.Wrap,
                    Classes = { StudioClasses.Muted }
                }
            }
        };
        var content = new DialogPanes( "StyleEditor.Columns", StackedPanes.FullHeight, ( null, Scrolling( form ) ), ( null, Scrolling( details ) ) )
        {
            Classes = { StudioClasses.StyleEditorPanes }
        };
        _error = Forms.Register( "StyleError", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.FileError }
        } );
        _apply = Forms.Register( "StyleApply", new Button
        {
            Content = create ? FormattingText.CreateStyle : FormattingText.SaveStyle,
            Classes = { StudioClasses.Primary },
            IsDefault = true
        } );
        _apply.Click += ( _, _ ) =>
        {
            if ( Candidate is not null )
            {
                Close( Candidate );
            }
        };
        Content = Forms.PreviewForm( [ header ], _apply, new DockPanel
        {
            Classes = { StudioClasses.DialogDetailList },
            Children = { Docked( _error, Dock.Bottom ), content }
        } );
        _name.TextChanged += ( _, _ ) => Refresh();
        _tag.SelectionChanged += ( _, _ ) => Refresh();
        foreach ( var field in _values.Values )
        {
            field.TextChanged += ( _, _ ) => Refresh();
        }

        Refresh();
        return;

        static ScrollViewer Scrolling( Control pane ) => new()
        {
            Content = pane,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
    }

    private TextBox Value( string property, string placeholder )
    {
        var field = Forms.Register( "Style-" + property, new TextBox
        {
            Text = _original.Properties.GetValueOrDefault( property ) ?? "",
            PlaceholderText = placeholder
        } );
        _values[ property ] = field;
        return field;
    }

    /// <summary>A field with its helper buttons at the right edge; the field keeps the label's accessible name.</summary>
    private static Grid WithHelpers( TextBox field, string label, params Control[] helpers )
    {
        NameField( field, label );
        var row = new Grid
        {
            ColumnDefinitions = new( "*,Auto" ),
            Classes = { StudioClasses.StyleEditorField },
            Children = { field }
        };
        var buttons = Row( helpers );
        buttons.Classes.Add( StudioClasses.StyleEditorHelpers );
        Place( row, buttons, 0, 1 );
        return row;
    }

    private Button Helper( string name, string label, Control content )
    {
        var button = Forms.Register( name, new Button
        {
            Content = content,
            Classes = { StudioClasses.StyleEditorHelper }
        }, label );
        ToolTip.SetTip( button, label );
        return button;
    }

    /// <summary>The font family as text, with a list of the book's own, the generic and the installed families beside it.</summary>
    private Grid FontField( string label )
    {
        var field = Value( CssProperties.FontFamily, "Georgia, serif" );
        var choices = FontCatalog.Choices( _context.Book );
        var list = Forms.Register( "StyleFontChoices", new ListBox
        {
            ItemsSource = choices,
            Classes = { StudioClasses.StyleEditorFonts }
        }, FormattingText.ChooseFontFamily );
        var flyout = new Flyout
        {
            Content = list,
            Placement = PlacementMode.BottomEdgeAlignedRight
        };
        var showing = false;
        flyout.Opening += ( _, _ ) =>
        {
            showing = true;
            list.SelectedItem = FontCatalog.Selected( choices, field.Text ) is { Source: not FontSource.Missing } current ? current : null;
            showing = false;
        };
        list.SelectionChanged += ( _, _ ) =>
        {
            if ( showing || list.SelectedItem is not FontChoice choice )
                return;
            field.Text = CharacterStyles.FamilyValue( choice.Family );
            flyout.Hide();
        };
        var pick = Helper( "StyleFontPicker", FormattingText.ChooseFontFamily, Glyph( "chevron-down" ) );
        pick.Flyout = flyout;
        return WithHelpers( field, label, pick );
    }

    /// <summary>A value with a unit, with buttons that step it and keep the unit the author wrote.</summary>
    private Grid Stepped( string property, string placeholder, string label, Func<string?, bool, string> step )
    {
        var field = Value( property, placeholder );

        return WithHelpers( field, label, Step( false ), Step( true ) );

        Button Step( bool larger )
        {
            var caption = ControlsText.Format( larger ? FormattingText.IncreaseValue : FormattingText.DecreaseValue, label );
            var button = Helper( $"Style-{property}-{( larger ? "up" : "down" )}", caption, larger ? Glyph( "chevron-up" ) : Glyph( "chevron-down" ) );
            button.Click += ( _, _ ) => field.Text = step( field.Text, larger );
            return button;
        }
    }

    private Control Length( string property, string placeholder, string label, double minimum = 0 ) =>
        Stepped( property, placeholder, label, ( value, larger ) => CssLengthSteps.Step( value, placeholder, larger, minimum ) );

    /// <summary>A color as text, with a swatch of the value in use that opens a palette and the choice to inherit.</summary>
    private Grid ColorField( string property, string placeholder, string label )
    {
        var field = Value( property, placeholder );
        var sample = new Border
        {
            Classes = { StudioClasses.StyleEditorSwatch }
        };
        var choices = new WrapPanel
        {
            Classes = { StudioClasses.StyleEditorPalette }
        };
        var flyout = new Flyout
        {
            Content = choices,
            Placement = PlacementMode.BottomEdgeAlignedRight
        };

        foreach ( var color in Palette )
        {
            Offer( color, color, new Border
            {
                Background = Brush.Parse( color ),
                Classes = { StudioClasses.StyleEditorSwatch }
            } );
        }

        // A blank field inherits from the book; a highlight can also be removed outright.
        Offer( FormattingText.Inherit, "", Text( FormattingText.Inherit ) );
        if ( property == CssProperties.BackgroundColor )
        {
            Offer( FormattingText.HighlightNone, "transparent", Text( FormattingText.HighlightNone ) );
        }

        var pick = Helper( "Style-" + property + "-picker", ControlsText.Format( FormattingText.ChooseColorFor, label ), sample );
        pick.Flyout = flyout;
        _swatchUpdates.Add( () => sample.Background = StylePresentation.Brush( field.Text?.Trim() ) );
        return WithHelpers( field, label, pick );

        void Offer( string caption, string value, Control content )
        {
            var choice = new Button
            {
                Content = content,
                Tag = value
            };
            Describe( choice, caption );
            ToolTip.SetTip( choice, caption );
            choice.Click += ( _, _ ) =>
            {
                field.Text = value;
                flyout.Hide();
            };
            choices.Children.Add( choice );
        }
    }

    /// <summary>Marks each field whose own value the style cannot hold, so the error is visible where it was typed.</summary>
    private void ShowFieldErrors()
    {
        foreach ( var ( property, field ) in _values )
        {
            string? error = null;
            if ( !string.IsNullOrWhiteSpace( field.Text ) )
            {
                try
                {
                    BookStyles.Validate( _original with
                    {
                        Properties = new( StringComparer.Ordinal )
                        {
                            [ property ] = field.Text
                        }
                    } );
                }
                catch ( InvalidDataException invalid )
                {
                    error = invalid.Message;
                }
            }

            field.Classes.Set( StudioClasses.FieldInvalid, error is not null );
            ToolTip.SetTip( field, error );
        }
    }

    private ComboBox Options( string property, params string[] options )
    {
        var field = Value( property, options[ 0 ] );
        OptionalChoice[] choices = [ new( null, FormattingText.Inherit ), .. options.Select( option => new OptionalChoice( option, FormattingText.Inherit ) ) ];
        var selector = new ComboBox
        {
            ItemsSource = choices,
            SelectedItem = choices.FirstOrDefault( choice => choice.Value == field.Text ) ?? choices[ 0 ],
            Classes = { StudioClasses.StyleEditorOption },
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        selector.SelectionChanged += ( _, _ ) => field.Text = ( selector.SelectedItem as OptionalChoice )?.Value ?? "";
        return selector;
    }

    private void Refresh()
    {
        ShowFieldErrors();
        foreach ( var update in _swatchUpdates )
        {
            update();
        }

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
            var inherited = _values.Keys.Where( key => !Candidate.Properties.ContainsKey( key ) ).ToArray();
            _inheritance.Text = ControlsText.Format( FormattingText.StyleDeclaredAndInherited, Candidate.Properties.Count, inherited.Length == 0 ? NoValue : string.Join( ", ", inherited ) );
            _apply.IsEnabled = true;
            _error.Text = "";
            var p = Candidate.Properties;
            _preview.FontSize = StylePresentation.Length( p.GetValueOrDefault( CssProperties.FontSize ), StylePresentation.DefaultFontSize );
            _preview.FontWeight = StylePresentation.Weight( p.GetValueOrDefault( CssProperties.FontWeight ) );
            _preview.FontStyle = StylePresentation.Slant( p.GetValueOrDefault( CssProperties.FontStyle ) );
            _preview.Foreground = StylePresentation.Brush( p.GetValueOrDefault( CssProperties.Color ) ) ?? PaperInk();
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

    /// <summary>
    /// The ink of the light paper sample. A view that no window hosts yet finds nothing of its own; the application's
    /// value applies then.
    /// </summary>
    private IBrush? PaperInk() => this.FindResource( PaperInkResource ) as IBrush ?? Application.Current?.FindResource( PaperInkResource ) as IBrush;
}
