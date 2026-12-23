using System.Globalization;
using AngleSharp.Dom;
using Avalonia.Automation;
using HorizontalAlignment = Avalonia.Layout.HorizontalAlignment;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Places the book's rendered paragraphs and structural content in document order.</summary>
public sealed class DesignStructureRenderer( RenderedDesignDocument document, DesignTextRenderer text,
    IReadOnlyDictionary<IElement, Control?> paragraphs, double zoom, EventWork events, Action<IElement>? openCode, Action<IElement>? selectImage )
{
    private const string ListBullet = "•";

    public IEnumerable<Control> Children( IElement parent ) => parent.ChildNodes.SelectMany( Render );

    private IEnumerable<Control> Render( INode node )
    {
        if ( node is IText literal && !string.IsNullOrWhiteSpace( literal.Data ) )
        {
            yield return Text( literal.Data.Trim() );
        }
        if ( node is not IElement element || DesignTextRenderer.IsHidden( element ) )
        {
            yield break;
        }
        if ( element is { NamespaceUri: XmlNamespaces.Svg, LocalName: HtmlTags.Svg } )
        {
            if ( IsMediaVisible( element ) )
            {
                yield return Image( element, inlineSvg: true );
            }
            yield break;
        }
        switch ( element.LocalName )
        {
            case HtmlTags.OrderedList or HtmlTags.UnorderedList:
                foreach ( var item in ListItems( element ) )
                {
                    yield return item;
                }
                yield break;
            case HtmlTags.Table:
                foreach ( var caption in element.Children.Where( child => child.LocalName == HtmlTags.Caption ).SelectMany( Render ) )
                {
                    yield return caption;
                }
                yield return Table( element );
                yield break;
            case HtmlTags.Image:
                if ( IsMediaVisible( element ) )
                {
                    yield return Image( element );
                }
                yield break;
        }
        if ( DesignTextRenderer.IsUnsupported( element ) )
        {
            if ( IsMediaVisible( element ) )
            {
                yield return Fallback( element, DocumentSurfacesText.DesignMediaOpenInCode, element.LocalName );
            }
            yield break;
        }
        var isNote = Semantics.IsNote( element );
        if ( element.LocalName == HtmlTags.Blockquote || isNote )
        {
            yield return Frame( Content( element ), isNote ? StudioClasses.DesignNote : StudioClasses.DesignQuote );
            yield break;
        }
        foreach ( var part in Content( element ) )
        {
            yield return part;
        }
    }

    private IEnumerable<Control> Content( IElement element )
    {
        if ( !paragraphs.TryGetValue( element, out var paragraph ) )
            return Children( element );
        return paragraph is null ? [] : new[] { paragraph }.Concat( EmbeddedContent( element ) );
    }

    private IEnumerable<Control> EmbeddedContent( IElement parent )
    {
        foreach ( var element in parent.Children.Where( element => !DesignTextRenderer.IsHidden( element ) ) )
        {
            if ( element.LocalName == HtmlTags.Image || DesignTextRenderer.IsUnsupported( element ) )
            {
                foreach ( var media in Render( element ) )
                {
                    yield return media;
                }
                continue;
            }
            foreach ( var media in EmbeddedContent( element ) )
            {
                yield return media;
            }
        }
    }

    private IEnumerable<Control> ListItems( IElement list )
    {
        var items = list.Children.Where( item => item.LocalName == HtmlTags.ListItem ).ToArray();
        var ordered = list.LocalName == HtmlTags.OrderedList;
        var reversed = list.HasAttribute( MarkupAttributes.Reversed );
        var ordinals = ListNumbering.Ordinals( list.GetAttribute( MarkupAttributes.Start ), reversed, items.Select( item => item.GetAttribute( MarkupAttributes.Value ) ) );
        for ( var index = 0; index < items.Length; index ++ )
        {
            var item = items[ index ];
            if ( DesignTextRenderer.IsHidden( item ) )
                continue;
            var row = new Grid
            {
                ColumnDefinitions = new( "Auto,*" ),
                Classes = { StudioClasses.DesignListItem, StudioClasses.Markers.DesignBlockBoundary }
            };
            row.Children.Add( Text( ordered ? ordinals[ index ].ToString( CultureInfo.InvariantCulture ) + "." : ListBullet ) );
            var content = Stack( Content( item ) );
            Grid.SetColumn( content, 1 );
            row.Children.Add( content );
            yield return row;
        }
    }

    private Grid Table( IElement table )
    {
        var rows = table.QuerySelectorAll( HtmlTags.TableRow )
            .Where( row => ReferenceEquals( row.Ancestors<IElement>().FirstOrDefault( ancestor => ancestor.LocalName == HtmlTags.Table ), table ) )
            .Where( row => !DesignTextRenderer.IsHidden( row ) && !DesignTextRenderer.IsHidden( row.ParentElement! ) )
            .ToArray();
        var sectionEnds = rows
            .Select( ( row, index ) => ( Section: row.ParentElement!, End: index + 1 ) )
            .GroupBy( row => row.Section )
            .ToDictionary( group => group.Key, group => group.Last().End );
        var grid = new Grid
        {
            Classes = { StudioClasses.Markers.DesignTable, StudioClasses.Markers.DesignBlockBoundary }
        };
        var takenUntil = new List<int>();
        for ( var row = 0; row < rows.Length; row ++ )
        {
            grid.RowDefinitions.Add( new( GridLength.Auto ) );
            var remaining = sectionEnds[ rows[ row ].ParentElement! ] - row;
            AddTableRow( grid, rows[ row ], row, remaining, takenUntil );
        }
        return grid;
    }

    private void AddTableRow( Grid grid, IElement row, int index, int remaining, List<int> takenUntil )
    {
        var column = 0;
        var cells = row.Children.Where( element => element.LocalName is HtmlTags.TableCell or HtmlTags.TableHeader && !DesignTextRenderer.IsHidden( element ) );
        foreach ( var cell in cells )
        {
            var width = Math.Clamp( Integer( cell, MarkupAttributes.Colspan ) ?? 1, 1, TableGeometry.MaximumColumnSpan );
            var span = Integer( cell, MarkupAttributes.Rowspan ) ?? 1;
            var height = span == 0 ? remaining : Math.Clamp( span, 1, remaining );
            column = TableGeometry.FreeColumn( takenUntil, column, width, index );
            while ( takenUntil.Count < column + width )
            {
                takenUntil.Add( 0 );
                grid.ColumnDefinitions.Add( new( GridLength.Star ) );
            }
            for ( var slot = column; slot < column + width; slot ++ )
            {
                takenUntil[ slot ] = index + height;
            }

            var frame = Frame( Content( cell ), StudioClasses.DesignTableCell );
            Grid.SetRow( frame, index );
            Grid.SetColumn( frame, column );
            Grid.SetRowSpan( frame, height );
            Grid.SetColumnSpan( frame, width );
            grid.Children.Add( frame );
            column += width;
        }
    }

    private static bool IsMediaVisible( IElement element )
    {
        var css = DesignDocument.Formatting( element );
        return !CssProperties.HidesContent( css.GetValueOrDefault( CssProperties.Display ), css.GetValueOrDefault( CssProperties.Visibility ) );
    }

    private Control Image( IElement element, bool inlineSvg = false )
    {
        var source = element.GetAttribute( MarkupAttributes.Src )?.Trim() ?? "";
        var alt = element.GetAttribute( MarkupAttributes.Alt ) ??
            ( inlineSvg ? element.Children.FirstOrDefault( child => child.LocalName == HtmlTags.Title )?.TextContent : null );
        var label = string.IsNullOrWhiteSpace( alt ) ? source : alt;
        var image = new Image
        {
            Stretch = Stretch.Uniform,
            Classes = { StudioClasses.DesignImage }
        };
        AutomationProperties.SetName( image, alt ?? DocumentSurfacesText.DesignBookImage );
        AutomationProperties.SetHelpText( image, element.GetAttribute( MarkupAttributes.Title ) ?? "" );
        var maximumWidth = ImageLimit( element, CssProperties.Width, CssProperties.MaxWidth, MarkupAttributes.Width );
        var maximumHeight = ImageLimit( element, CssProperties.Height, CssProperties.MaxHeight, MarkupAttributes.Height );
        image.MaxWidth = maximumWidth * zoom;
        image.MaxHeight = maximumHeight * zoom;
        var activate = inlineSvg ? openCode : selectImage;
        ContentControl host;
        if ( activate is null )
        {
            host = new ContentControl();
        }
        else
        {
            var button = new Button
            {
                Classes = { StudioClasses.DesignImageTarget }
            };
            button.Click += ( _, args ) =>
            {
                if ( ReferenceEquals( args.Source, button ) )
                {
                    activate( element );
                }
            };
            host = button;
        }
        host.Content = image;
        host.Tag = new DocumentLocation( document.Buffer.Side, document.Buffer.Path, element.Id );
        host.HorizontalAlignment = ImageAlignment( element );
        document.Pictures[ element ] = host;
        AutomationProperties.SetName( host, alt ?? DocumentSurfacesText.DesignBookImage );
        ToolTip.SetTip( host, element.GetAttribute( MarkupAttributes.Title ) ?? ( activate is null ? alt : DocumentSurfacesText.EditImageHelp ) );
        host.Loaded += ( _, _ ) => events.Start( async () =>
        {
            var bitmap = inlineSvg ? await document.Images.FindInlineSvgAsync( element.OuterHtml, zoom ) : await document.Images.FindAsync( source, zoom );
            if ( !document.IsOpen )
                return;
            if ( bitmap is null )
            {
                host.Content = Fallback( element, DocumentSurfacesText.DesignImageOpenInCode, label.Length == 0 ? DocumentSurfacesText.DesignBookImage : label );
                return;
            }
            image.Source = bitmap;
        } );
        return host;
    }

    private static double ImageLimit( IElement element, string dimension, string maximum, string attribute )
    {
        var size = Integer( element, attribute );
        var width = CssPixels( DesignDocument.ComputedValue( element, dimension ) ) ?? ( size is > 0 ? size.Value : double.PositiveInfinity );
        return Math.Min( width, CssPixels( DesignDocument.ComputedValue( element, maximum ) ) ?? double.PositiveInfinity );

        static double? CssPixels( string? value ) => value is not null && value.EndsWith( "px", StringComparison.OrdinalIgnoreCase ) &&
            double.TryParse( value.AsSpan( 0, value.Length - 2 ), NumberStyles.Float, CultureInfo.InvariantCulture, out var size ) &&
            double.IsFinite( size ) && size >= 0 ? size : null;
    }

    private static HorizontalAlignment ImageAlignment( IElement element )
    {
        if ( DesignDocument.ComputedValue( element, CssProperties.Display ) == "block" )
        {
            return ( DesignDocument.ComputedValue( element, CssProperties.MarginLeft ), DesignDocument.ComputedValue( element, CssProperties.MarginRight ) ) switch
            {
                ( "auto", "auto" ) => HorizontalAlignment.Center,
                ( "auto", _ ) => HorizontalAlignment.Right,
                ( _, "auto" ) => HorizontalAlignment.Left,
                _ => FigureAlignment()
            };
        }
        return FigureAlignment();

        HorizontalAlignment FigureAlignment()
        {
            for ( var parent = element.ParentElement; parent is not null; parent = parent.ParentElement )
            {
                if ( parent.LocalName == HtmlTags.Figure )
                {
                    return DesignDocument.ComputedValue( parent, CssProperties.TextAlign ) switch
                    {
                        "center" => HorizontalAlignment.Center,
                        "right" => HorizontalAlignment.Right,
                        _ => HorizontalAlignment.Left
                    };
                }
            }
            return HorizontalAlignment.Left;
        }
    }

    private TextBlock Text( string value )
    {
        var label = new TextBlock
        {
            Text = value,
            Foreground = text.Ink,
            TextWrapping = TextWrapping.Wrap
        };
        text.ApplyUniformTypography( label );
        return label;
    }

    private Border Fallback( IElement element, string template, string label )
    {
        if ( openCode is null )
            return Frame( [ Text( ControlsText.Format( DocumentSurfacesText.MediaUnavailable, label ) ) ], StudioClasses.DesignFallback );
        var message = ControlsText.Format( template, label );
        var location = new DocumentLocation( document.Buffer.Side, document.Buffer.Path, element.Id );
        var action = new Button
        {
            Content = DocumentSurfacesText.OpenElementInCode,
            Tag = location,
            Classes = { StudioClasses.DesignCodeLink }
        };
        AutomationProperties.SetHelpText( action, message );
        action.Click += ( _, _ ) => openCode( element );
        return Frame( [ Text( message ), action ], StudioClasses.DesignFallback );
    }

    private Border Frame( IEnumerable<Control> content, string role ) => new()
    {
        BorderBrush = text.Edge,
        Child = Stack( content ),
        Classes = { role, StudioClasses.Markers.DesignBlockBoundary }
    };

    private static StackPanel Stack( IEnumerable<Control> content )
    {
        var panel = new StackPanel
        {
            Classes = { StudioClasses.DesignStructureContent }
        };
        panel.Children.AddRange( content );
        return panel;
    }

    private static int? Integer( IElement element, string attribute ) =>
        int.TryParse( element.GetAttribute( attribute ), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result ) ? result : null;
}
