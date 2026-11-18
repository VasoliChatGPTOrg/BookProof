using System.Text.Json.Serialization;

namespace BookProof.Core;

public enum LanguageMode
{
    Tag, Inherit, Unknown
}

public sealed record LanguageSetting( LanguageMode Mode, string? Tag = null );

public sealed record SourceLanguageTarget( [ property: JsonIgnore ] string Source,
    int Offset,
    int End,
    string Name,
    string LocalName,
    string? Language,
    string? XmlLanguage,
    string? InheritedLanguage,
    bool Document,
    int Line,
    int Column,
    string? Id )
{
    public override string ToString() => Name + " at source offset " + Offset;
}

/// <summary>Patch only the chosen XHTML element's language attributes, retaining all other source bytes.</summary>
public static class SourceLanguage
{
    private const string Xhtml = "http://www.w3.org/1999/xhtml";

    public static SourceLanguageTarget Describe( string source, int anchor, int active, bool document = false, CancellationToken ct = default )
    {
        if ( anchor < 0 || active < 0 || anchor > source.Length || active > source.Length )
        {
            throw new InvalidDataException( "The source selection is out of date." );
        }

        var elements = Read( source, ct );
        var target = document ? elements.Single( element => element.Depth == 0 ) : SourceXml.At( elements, anchor, active );
        if ( target is null || target.Namespace != Xhtml )
        {
            throw new InvalidDataException( "Choose an XHTML element or the current XHTML document." );
        }

        return new( source,
            target.Start,
            target.End,
            target.Name,
            target.Local,
            target.Language,
            target.XmlLanguage,
            target.Inherited,
            document,
            target.Line,
            target.Column,
            target.Id );
    }

    public static SourceCleanupPreview Preview( string source, SourceLanguageTarget target, LanguageSetting setting, ValidationProfile profile, CancellationToken ct = default )
    {
        if ( source != target.Source )
        {
            throw new InvalidOperationException( "The source changed. Reopen the language dialog for the current target." );
        }

        profile.ValidateConfiguration();
        if ( !Enum.IsDefined( setting.Mode ) )
        {
            throw new InvalidDataException( "Choose Tag, Inherit or Unknown language." );
        }

        var value = setting.Mode == LanguageMode.Inherit ? null : setting.Mode == LanguageMode.Unknown ? "" : LanguageTag.Normalize( setting.Tag ?? "" );
        var elements = Read( source, ct );
        var element = elements.SingleOrDefault( element => element.Start == target.Offset && element.End == target.End && element.Name == target.Name && element.Namespace == Xhtml ) ?? throw new InvalidDataException( "The language target is no longer available." );
        if ( target.Document && element.Start != elements.Min( item => item.Start ) )
        {
            throw new InvalidDataException( "The document-language target is out of date." );
        }

        if ( value is not null && ( !profile.AllowedElements.Contains( element.Local ) || !profile.AllowedAttributes.Contains( "lang" ) || !profile.AllowedAttributes.Contains( "xml:lang" ) ) )
        {
            throw new InvalidDataException( "The active profile does not permit both language attributes on this element. Inherit can remove existing language attributes." );
        }

        var changes = new List<SourceCleanupChange>();
        var missing = new List<string>();
        foreach ( var name in new[] { "lang", "xml:lang" } )
        {
            var attribute = element.Attributes.SingleOrDefault( attribute => attribute.Name == name );
            if ( attribute is null )
            {
                if ( value is not null )
                {
                    missing.Add( name );
                }

                continue;
            }
            var start = value is null ? attribute.Start : attribute.ValueStart;
            var length = value is null ? attribute.End - attribute.Start : attribute.ValueLength;
            var before = source.Substring( start, length );
            var after = value ?? "";
            if ( before != after )
            {
                changes.Add( new( start, length, before, after, value is null ? "Inherit language" : "Set language" ) );
            }
        }
        if ( missing.Count > 0 )
        {
            var position = element.OpenEnd - 1;
            if ( source[ position - 1 ] == '/' )
            {
                position --;
            }

            var attributes = string.Concat( missing.Select( name => " " + name + "=\"" + value + "\"" ) );
            changes.Add( new( position, 0, "", attributes, "Set language" ) );
        }
        changes = changes.OrderBy( change => change.Start ).ToList();
        var result = source;
        foreach ( var change in changes.AsEnumerable().Reverse() )
        {
            ct.ThrowIfCancellationRequested();
            result = result.Remove( change.Start, change.Length ).Insert( change.Start, change.After );
        }
        SourceBuffer.ValidateXhtml( result );
        return new( source, result, changes );
    }

    private static List<SourceElement> Read( string source, CancellationToken ct )
    {
        var elements = SourceXml.Read( source, ct ).ToList();
        if ( elements.Count( element => element.Depth == 0 && element.Local == "html" && element.Namespace == Xhtml ) != 1 )
        {
            throw new InvalidDataException( "Language editing requires one XHTML document root." );
        }

        return elements;
    }
}
