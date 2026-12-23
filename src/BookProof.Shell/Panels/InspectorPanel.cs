namespace Vipl.BookProof.Shell.Panels;

/// <summary>Owns the inspector's permanent controls before any document or selection handler can use them.</summary>
public sealed class InspectorPanel : IParagraphFields
{
    public ComboBox Style { get; }
    public TextBlock Selection { get; }
    public TextBlock Tag { get; }
    public StackPanel StructurePanel { get; }
    public TextBlock ParagraphStructure { get; }
    public WrapPanel Breadcrumb { get; }
    public TreeView DomTree { get; }
    public TextBox Css { get; }
    public StackPanel Cascade { get; }
    public StackPanel Resource { get; }
    public SelectableTextBlock ResourceDetails { get; }
    public Image ResourcePreview { get; }
    public TextBlock ResourceStatus { get; }
    public TabControl Tabs { get; }
    public Border Root { get; }

    private static readonly string[] TypographyProperties = [ CssProperties.FontFamily, CssProperties.FontSize, CssProperties.LineHeight ];

    private readonly Dictionary<string, TextBlock> _formatting = [];
    private readonly TextBlock _changeDetails;

    public IReadOnlyDictionary<string, TextBlock> Formatting => _formatting;

    public InspectorPanel( INameScope names,
        IEnumerable<object> defaultStyles,
        IEnumerable<( string Property, string Label, string Name )> formatting,
        IEnumerable<( string Label, Control Field )> choices,
        IEnumerable<Control> actions,
        Control replaceResource,
        Control stylesheet,
        Control validation,
        Control pdf,
        Control print )
    {
        Style = RegisterControl( names, "StudioInspectorStyle", new ComboBox
        {
            ItemsSource = defaultStyles,
            PlaceholderText = ShellText.SelectAParagraph,
            IsEnabled = false
        } );
        Selection = RegisterControl( names, "StudioParagraphSelection", new TextBlock
        {
            Text = ShellText.SelectAParagraphToInspectOrStyleIt,
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.Muted }
        } );
        Tag = RegisterControl( names, "StudioParagraphTag", Text( NoValue ) );
        ParagraphStructure = RegisterControl( names, "StudioParagraphStructure", WrappedText( ShellText.SelectAParagraphToInspectItsStructure ) );
        Breadcrumb = RegisterControl( names, "StudioBreadcrumb", new WrapPanel() );
        DomTree = RegisterControl( names, "StudioDomTree", new TreeView
        {
            Classes = { StudioClasses.DomTree }
        } );
        StructurePanel = RegisterControl( names, "StudioParagraphStructurePanel", new StackPanel
        {
            Classes = { StudioClasses.DomStructure },
            Children = { ParagraphStructure, Breadcrumb, DomTree }
        } );
        ResourceDetails = RegisterControl( names, "StudioResourceDetails", new SelectableTextBlock
        {
            TextWrapping = TextWrapping.Wrap
        } );
        ResourcePreview = RegisterControl( names, "StudioResourcePreview", new Image
        {
            IsVisible = false,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            Classes = { StudioClasses.ResourcePreview }
        } );
        ResourceStatus = RegisterControl( names, "StudioResourcePreviewStatus", WrappedText( "" ) );
        Resource = RegisterControl( names, "StudioResourceInspection", new StackPanel
        {
            IsVisible = false,
            Classes = { StudioClasses.ResourceInspection },
            Children = { ResourceDetails, ResourcePreview, ResourceStatus, replaceResource }
        } );
        Css = RegisterControl( names, "StudioParagraphCss", new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            FontFamily = Mono,
            FlowDirection = FlowDirection.LeftToRight,
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.InspectorCssPreview }
        } );
        Cascade = RegisterControl( names, "StudioCssCascade", new StackPanel
        {
            Classes = { StudioClasses.CssCascade }
        } );
        _changeDetails = RegisterControl( names, "StudioSelectedChangeDetails", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.Muted }
        } );
        Tabs = RegisterControl( names, "StudioInspectorTabs", new TabControl
        {
            Classes = { StudioClasses.ToolTabs }
        } );
        Tabs.Items.Add( Tab( ControlsText.Text, InspectorTab.Text, TextFields( names, formatting, choices, actions ) ) );
        Tabs.Items.Add( Tab( ShellText.InspectorDom, InspectorTab.Structure, new Grid
        {
            Classes = { StudioClasses.InspectorDetail },
            Children = { StructurePanel, Resource }
        } ) );
        Tabs.Items.Add( Tab( ControlsText.Css,
            InspectorTab.Css,
            new StackPanel
            {
                Classes = { StudioClasses.InspectorDetail, StudioClasses.InspectorCss },
                Children =
                {
                    Text( ShellText.ComputedPreview, StudioClasses.Muted ), Css, Text( ShellText.CssCascade, StudioClasses.Muted ), Cascade, stylesheet
                }
            } ) );
        Tabs.Items.Add( Tab( ShellText.PrintSettingsTab, InspectorTab.Print, print ) );
        Root = Surface( new ScrollViewer
        {
            Content = new StackPanel
            {
                Classes = { StudioClasses.InspectorContent },
                Children = { _changeDetails, Tabs, validation, pdf }
            }
        } );
        ShowChange( null );
    }

    /// <summary>Describes the selected change, or states that there is none.</summary>
    public void ShowChange( string? details )
    {
        _changeDetails.Text = details ?? ShellText.NoSelectedChange;
        Describe( _changeDetails, _changeDetails.Text );
    }

    private StackPanel TextFields( INameScope names, IEnumerable<( string Property, string Label, string Name )> formatting,
        IEnumerable<( string Label, Control Field )> choices, IEnumerable<Control> actions )
    {
        var fields = new StackPanel
        {
            Classes = { StudioClasses.InspectorText },
            Children =
            {
                Selection, PropertySection( ControlsText.Typography ), InspectorField( ControlsText.Style, Style )
            }
        };
        var paragraph = false;
        foreach ( var ( property, label, name ) in formatting )
        {
            // Typography rows come first; the first other property opens the paragraph group.
            if ( !paragraph && !TypographyProperties.Contains( property ) )
            {
                paragraph = true;
                fields.Children.Add( PropertySection( ControlsText.Paragraph ) );
            }

            var value = RegisterControl( names, name, Text( NoValue ) );
            value.TextTrimming = TextTrimming.CharacterEllipsis;
            ToolTip.SetTip( value, ShellText.ParagraphFormattingValuesHelp );
            _formatting.Add( property, value );
            fields.Children.Add( InspectorField( label, value ) );
        }

        fields.Children.Add( PropertySection( ShellText.Semantics ) );
        fields.Children.Add( InspectorField( ControlsText.Element, Tag ) );
        foreach ( var ( label, control ) in choices )
        {
            fields.Children.Add( InspectorField( label, control ) );
        }

        fields.Children.Add( PropertySection( ControlsText.Formatting ) );
        fields.Children.AddRange( actions );
        return fields;
    }

    private static TabItem Tab( string label, InspectorTab tab, Control content ) => new()
    {
        Header = label,
        Tag = tab,
        Content = content
    };
}
