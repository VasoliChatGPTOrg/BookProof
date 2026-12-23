using Avalonia.Controls.Primitives;
using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.Modules.Localization;

namespace Vipl.BookProof.Formatting;

/// <summary>
/// Edits a whole-book design by role: body text, each heading level, quotations and the other styles of the design, and
/// the page. Every role keeps its own values while another is shown, a blank field leaves the property to the book, and
/// nothing reaches the book until the design is saved.
/// </summary>
public sealed class DesignDefinitionDialog : DialogView
{
    private const int RoleFormColumns = 2;

    private static readonly ( string Property, Func<string> Label )[] TextFields =
    [
        ( CssProperties.FontFamily, () => FormattingText.DesignFont ),
        ( CssProperties.FontSize, () => FormattingText.FontSize ),
        ( CssProperties.FontWeight, () => FormattingText.Weight ),
        ( CssProperties.FontStyle, () => FormattingText.FontStyle ),
        ( CssProperties.Color, () => FormattingText.TextColor ),
        ( CssProperties.TextAlign, () => ControlsText.Alignment ),
        ( CssProperties.LineHeight, () => ControlsText.LineSpacing ),
        ( CssProperties.TextIndent, () => FormattingText.FirstLineIndent ),
        ( CssProperties.MarginTop, () => FormattingText.SpaceBefore ),
        ( CssProperties.MarginBottom, () => FormattingText.SpaceAfter )
    ];

    private static readonly ( string Property, Func<string> Label )[] PageFields =
    [
        ( CssProperties.BackgroundColor, () => FormattingText.DesignPaper ), ( CssProperties.MarginLeft, () => ControlsText.LeftMargin ), ( CssProperties.MarginRight, () => ControlsText.RightMargin )
    ];

    private sealed record Role( string StyleId, string Caption, ( string Property, Func<string> Label )[] Fields )
    {
        public override string ToString() => Caption;
    }

    private readonly BookTheme _initial;
    private readonly Dictionary<string, Dictionary<string, string>> _values;
    private readonly Dictionary<string, TextBox> _fields = [];
    private readonly TextBox _name, _css;
    private readonly ListBox _roles;
    private readonly UniformGrid _form;
    private readonly TextBlock _error;
    private readonly ContentControl _preview = new();
    private readonly Button _save;
    private bool _showing;

    public DesignDefinitionDialog( BookTheme initial, bool create )
    {
        _initial = initial;
        Title = create ? FormattingText.RibbonNewTheme : FormattingText.RibbonEditTheme;
        Classes.Add( StudioClasses.BookThemesDialog );
        _values = initial.Styles.ToDictionary( style => style.Id, style => style.Properties.ToDictionary( StringComparer.Ordinal ), StringComparer.Ordinal );
        _name = Forms.TextField( "DesignName", initial.Name, FormattingText.BookThemeName );
        _name.IsReadOnly = !create;
        _name.MaxLength = BookThemes.MaximumNameLength;
        _roles = Forms.Register( "DesignRoles", new ListBox
        {
            ItemsSource = Roles( initial ),
            SelectedIndex = 0,
            Classes = { StudioClasses.DesignRoles }
        }, FormattingText.DesignRoles );
        _form = new UniformGrid
        {
            Columns = RoleFormColumns,
            Classes = { StudioClasses.DesignRoleForm }
        };
        _css = Forms.Register( "DesignRoleCss", new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            FontFamily = Mono,
            FlowDirection = FlowDirection.LeftToRight,
            Classes = { StudioClasses.DesignRoleCss }
        }, FormattingText.GeneratedCSS );
        _error = Forms.Register( "DesignError", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.FileError }
        } );
        _save = Forms.PrimaryButton( ControlsText.Save, Candidate );
        var editor = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "DesignDefinition.Columns" ),
            Classes = { StudioClasses.DesignDefinition },
            Children = { _roles }
        };
        Place( editor, _form, 0, 1 );
        var fields = new StackPanel
        {
            Classes = { StudioClasses.DialogForm },
            Children =
            {
                Text( FormattingText.BookThemeName ), _name, WrappedText( FormattingText.DesignRolesHelp ), editor, _error, _preview, Text( FormattingText.GeneratedCSS ), _css
            }
        };
        Content = Forms.ScrollingForm( [ DialogTitle( Title ) ], _save, fields );
        _name.TextChanged += ( _, _ ) => Update();
        _roles.SelectionChanged += ( _, _ ) => ShowRole();
        CreateFields();
        ShowRole();
    }

    /// <summary>Body text first, then the headings by level and the design's other styles, and the page last.</summary>
    private static Role[] Roles( BookTheme theme )
    {
        var styles = theme.Styles
            .OrderBy( Order )
            .ThenBy( style => Order( style ) == 1 ? style.Tag : style.ToString(), InterfaceOrder.Captions )
            .Select( style => new Role( style.Id, style.ToString(), TextFields ) );

        // The page is not a style of its own: its paper and side margins live in the body style.
        return [ .. styles, new Role( BookStyles.BodyId, FormattingText.DesignPageLayout, PageFields ) ];
        int Order( NamedStyleSnapshot style ) => style.Id == BookStyles.BodyId ? 0 : style.Tag is { } tag && HtmlGrammar.Headings.Contains( tag ) ? 1 : 2;
    }

    private Role Current => ( Role ) _roles.SelectedItem!;

    /// <summary>Creates every field once; a role shows the ones it owns.</summary>
    private void CreateFields()
    {
        foreach ( var ( property, label ) in TextFields.Concat( PageFields ) )
        {
            var field = Forms.TextField( "Design-" + property, "", label() );
            // The property change is immediate, so the value always reaches the role that was shown when it was typed.
            field.PropertyChanged += ( _, change ) =>
            {
                if ( _showing || change.Property != TextBox.TextProperty )
                    return;
                var own = _values[ Current.StyleId ];
                if ( string.IsNullOrWhiteSpace( field.Text ) )
                {
                    own.Remove( property );
                }
                else
                {
                    own[ property ] = field.Text.Trim();
                }

                Update();
            };
            _fields[ property ] = field;
            _form.Children.Add( Labeled( label(), field ) );
        }
    }

    /// <summary>Shows the selected role's own values; a property the role leaves to the body shows the body's value as its hint.</summary>
    private void ShowRole()
    {
        if ( _roles.SelectedItem is not Role role )
            return;
        _showing = true;
        var own = _values[ role.StyleId ];
        var body = _values[ BookStyles.BodyId ];
        foreach ( var ( property, field ) in _fields )
        {
            ( ( Control ) field.Parent! ).IsVisible = role.Fields.Any( entry => entry.Property == property );
            field.Text = own.GetValueOrDefault( property ) ?? "";
            field.PlaceholderText = role.StyleId != BookStyles.BodyId && body.GetValueOrDefault( property ) is { } inherited ? ControlsText.Format( FormattingText.DesignInheritedValue, inherited ) : FormattingText.Inherit;
        }

        _showing = false;
        Update();
    }

    private BookTheme Candidate() => _initial with
    {
        Name = _name.Text?.Trim() ?? "",
        Styles = [ .. _initial.Styles.Select( style => style with
        {
            Properties = _values[ style.Id ].ToImmutableSortedDictionary( StringComparer.Ordinal )
        } ) ]
    };

    /// <summary>
    /// Validates the whole design, names the role and marks the field that holds an invalid value, and previews the
    /// page with the design as it would be saved.
    /// </summary>
    private void Update()
    {
        var candidate = Candidate();
        foreach ( var ( property, field ) in _fields.Where( entry => Current.Fields.Any( owned => owned.Property == entry.Key ) ) )
        {
            field.Classes.Set( StudioClasses.FieldInvalid, _values[ Current.StyleId ].TryGetValue( property, out var value ) && !Holds( candidate, Current.StyleId, property, value ) );
        }

        try
        {
            if ( string.IsNullOrWhiteSpace( candidate.Name ) )
            {
                throw new InvalidDataException( FormattingText.BookThemeName );
            }

            foreach ( var style in candidate.Styles )
            {
                try
                {
                    BookStyles.Validate( new NamedStyle( style.Id, style.Name, style.Tag, style.ClassName, style.Properties.ToDictionary( StringComparer.Ordinal ) ) );
                }
                catch ( InvalidDataException invalid )
                {
                    throw new InvalidDataException( ErrorText.Format( BookModelErrors.Message, style, invalid.Message ) );
                }
            }

            var valid = BookThemes.Validate( candidate );
            _preview.Content = PageSample( valid, false );
            _css.Text = valid.Styles.Single( style => style.Id == Current.StyleId ).Css;
            _error.Text = "";
            _save.IsEnabled = true;
        }
        catch ( Exception error ) when ( error is InvalidDataException or BookOperationRefusedException )
        {
            _save.IsEnabled = false;
            _error.Text = error.Message;
        }
    }

    private static bool Holds( BookTheme theme, string styleId, string property, string value )
    {
        var style = theme.Styles.Single( candidate => candidate.Id == styleId );
        try
        {
            BookStyles.Validate( new NamedStyle( style.Id, style.Name, style.Tag, style.ClassName, new( StringComparer.Ordinal )
            {
                [ property ] = value
            } ) );
            return true;
        }
        catch ( InvalidDataException )
        {
            return false;
        }
    }

    public static Control PageSample( BookTheme theme, bool small )
    {
        var page = new StackPanel();
        var body = theme.Styles.FirstOrDefault( style => style.Id == BookStyles.BodyId ) ?? theme.Styles[ 0 ];
        foreach ( var ( tag, text ) in new[]
        {
            ( HtmlTags.Heading1, FormattingText.GalleryChapterSample ), ( HtmlTags.Paragraph, FormattingText.GalleryBodySample ),
            ( HtmlTags.Blockquote, FormattingText.GalleryQuoteSample ), ( HtmlTags.Aside, FormattingText.GalleryNoteSample )
        } )
        {
            var style = theme.Styles.FirstOrDefault( style => style.Tag == tag ) ?? body;
            var properties = style.Properties;
            var line = Text( text );
            line.FontFamily = StylePresentation.Font( properties.GetValueOrDefault( CssProperties.FontFamily ) );
            line.FontSize = StylePresentation.Length( properties.GetValueOrDefault( CssProperties.FontSize ), 14 );
            line.FontWeight = StylePresentation.Weight( properties.GetValueOrDefault( CssProperties.FontWeight ) );
            line.FontStyle = tag == HtmlTags.Blockquote ? FontStyle.Italic : StylePresentation.Slant( properties.GetValueOrDefault( CssProperties.FontStyle ) );
            line.Foreground = StylePresentation.Brush( properties.GetValueOrDefault( CssProperties.Color ) ) ?? Brushes.Black;
            line.LineHeight = StylePresentation.LineHeight( properties.GetValueOrDefault( CssProperties.LineHeight ), line.FontSize );
            line.Margin = new Thickness( 0, StylePresentation.Length( properties.GetValueOrDefault( CssProperties.MarginTop ), 0 ),
                0, StylePresentation.Length( properties.GetValueOrDefault( CssProperties.MarginBottom ), 0 ) );
            page.Children.Add( line );
        }
        var paper = new Border
        {
            Child = page,
            Background = StylePresentation.Brush( body.Properties.GetValueOrDefault( CssProperties.BackgroundColor ) ) ?? Brushes.White,
            Classes = { StudioClasses.Markers.DesignPaper }
        };
        return small ? new Viewbox
        {
            Child = paper,
            Classes = { StudioClasses.DesignSample }
        } : paper;
    }
}
