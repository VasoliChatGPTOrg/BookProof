using AngleSharp.Dom;
using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.Formatting;

/// <summary>
/// One local property of the selection: every value the selected elements give it, and the value the paragraph's current
/// style already has. Mixed values and values that differ from the current style are conflicts the user resolves.
/// </summary>
public sealed record StyleSeedProperty( string Property, ImmutableArray<string> Values, string? Inherited )
{
    public bool Mixed => Values.Length != 1;

    public bool Overrides => !Mixed && Inherited is not null && Inherited != Values[ 0 ];
}

/// <summary>
/// A proposed new style seeded from the local formatting of selected paragraphs and their inline elements: the style it
/// starts from, the new style's selector and the offered properties, with the source they were read from.
/// </summary>
public sealed class StyleSeed
{
    public NamedStyle Template { get; }

    public string Selector => Proposed.Selector;

    public ImmutableArray<StyleSeedProperty> Properties { get; }

    internal NamedStyle Proposed { get; }
    internal ParagraphSelection Selection { get; }
    internal string Source { get; }
    internal long Version { get; }

    internal StyleSeed( NamedStyle template, NamedStyle proposed, ImmutableArray<StyleSeedProperty> properties, ParagraphSelection selection, string source, long version )
    {
        Template = template;
        Proposed = proposed;
        Properties = properties;
        Selection = selection;
        Source = source;
        Version = version;
    }
}

internal static class StyleSeeds
{
    /// <summary>
    /// Reads the generated local properties of the selected paragraphs and of the inline elements inside them. The new style
    /// starts from the first paragraph's current named style, or its tag's default.
    /// </summary>
    internal static StyleSeed Propose( Book book, string source, ParagraphSelection paragraph, DocumentSelection? range, long version, string name, CancellationToken ct )
    {
        using var model = new DesignDocument( source, book, paragraph.Path );
        var indices = model.SelectedBlockIndices( range, paragraph.Index );
        if ( indices.Length == 0 )
        {
            throw new InvalidDataException( StyleEngineErrors.SelectAnXHTMLParagraph );
        }

        var catalog = BookStyles.Catalog( book );
        var first = model.Blocks[ indices[ 0 ] ];
        var template = catalog.FirstOrDefault( style => first.ClassList.Contains( style.ClassName ) )
            ?? catalog.First( style => style.Id == BookStyles.DefaultIdFor( first.LocalName ) );
        var layer = DirectFormattingLayer.Read( book, ct );
        var values = new SortedDictionary<string, SortedSet<string>>( StringComparer.Ordinal );
        foreach ( var element in indices.SelectMany( index => model.Blocks[ index ].Descendants<IElement>().Prepend( model.Blocks[ index ] ) ) )
        {
            foreach ( var ( property, value ) in layer.PropertiesFor( [ .. element.ClassList ] ) )
            {
                if ( !values.TryGetValue( property, out var set ) )
                {
                    values[ property ] = set = new( StringComparer.Ordinal );
                }

                set.Add( value );
            }
        }

        if ( values.Count == 0 )
        {
            throw new InvalidDataException( FormattingText.NoLocalStyleChangesToPromote );
        }

        var properties = values.Select( pair => new StyleSeedProperty( pair.Key, [ .. pair.Value ], template.Properties.GetValueOrDefault( pair.Key ) ) );
        var proposed = BookStyles.CreateUserStyle( template, name ) with
        {
            Tag = first.LocalName
        };
        return new( template, proposed, [ .. properties ], paragraph, source, version );
    }

    /// <summary>The new style: the template's properties with the chosen local values, under a name no other style shows.</summary>
    internal static NamedStyle Create( Book book, StyleSeed seed, string name, IReadOnlyDictionary<string, string> chosen )
    {
        if ( chosen.Count == 0 || chosen.Keys.Any( property => seed.Properties.All( offered => offered.Property != property ) ) )
        {
            throw new InvalidDataException( FormattingText.StyleUpdateChooseOfferedProperties );
        }

        var trimmed = name.Trim();
        BookStyles.RequireUniqueName( BookStyles.Catalog( book ), seed.Proposed.Id, trimmed );
        var properties = new Dictionary<string, string>( seed.Template.Properties, StringComparer.Ordinal );
        foreach ( var ( property, value ) in chosen )
        {
            properties[ property ] = value;
        }

        var style = BookStyles.Validate( seed.Proposed with
        {
            Name = trimmed,
            Properties = properties
        } );
        BookStyles.Save( book, style );
        return style;
    }
}
