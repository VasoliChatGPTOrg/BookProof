using System.Text.Json.Serialization;
using Vipl.BookProof.SourceModel.Localization;

namespace Vipl.BookProof.SourceEditing;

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
    public override string ToString() => ErrorText.Format( SourceEditingErrors.LanguageTargetAtOffset, Name, Offset );
}

/// <summary>Patch only the chosen XHTML element's language attributes, retaining all other source bytes.</summary>
public static class SourceLanguage
{
    public static SourceLanguageTarget Describe( string source, int anchor, int active, bool document = false, CancellationToken ct = default )
    {
        if ( anchor < 0 || active < 0 || anchor > source.Length || active > source.Length )
        {
            throw new InvalidDataException( SourceModelErrors.TheSourceSelectionIsOutOfDate );
        }

        var elements = Read( source, ct );
        var target = document ? elements.Single( element => element.Depth == 0 ) : SourceXml.At( elements, anchor, active );
        if ( target is null || target.Namespace != XmlNamespaces.Xhtml )
        {
            throw new InvalidDataException( SourceEditingErrors.ChooseAnXHTMLElementOrTheCurrentXHTMLDocument );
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
            throw new BookOperationRefusedException( SourceEditingErrors.TheSourceChangedReopenTheLanguageDialogForThe );
        }

        profile.ValidateConfiguration();
        if ( !Enum.IsDefined( setting.Mode ) )
        {
            throw new InvalidDataException( SourceEditingErrors.ChooseTagInheritOrUnknownLanguage );
        }

        var value = setting.Mode switch
        {
            LanguageMode.Inherit => null,
            LanguageMode.Unknown => "",
            LanguageMode.Tag => LanguageTag.Normalize( setting.Tag ?? "" ),
            _ => throw new InvalidDataException( SourceEditingErrors.ChooseTagInheritOrUnknownLanguage )
        };
        var elements = Read( source, ct );
        var element = elements.SingleOrDefault( element => element.Start == target.Offset && element.End == target.End && element.Name == target.Name && element.Namespace == XmlNamespaces.Xhtml ) ?? throw new InvalidDataException( SourceEditingErrors.TheLanguageTargetIsNoLongerAvailable );
        if ( target.Document && element.Start != elements.Min( item => item.Start ) )
        {
            throw new InvalidDataException( SourceEditingErrors.TheDocumentLanguageTargetIsOutOfDate );
        }

        if ( value is not null && ( !profile.AllowedElements.Contains( element.Local ) || !AllowsAttributes( profile ) ) )
        {
            throw new InvalidDataException( SourceEditingErrors.TheActiveProfileDoesNotPermitBothLanguageAttributes );
        }

        var changes = new List<SourceCleanupChange>();
        var missing = new List<string>();
        foreach ( var name in new[] { MarkupAttributes.Lang, MarkupAttributes.XmlLang } )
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
                changes.Add( new( start, length, before, after, value is null ? SourceEditingErrors.InheritSourceLanguage : SourceEditingErrors.SetSourceLanguage ) );
            }
        }
        if ( missing.Count == 0 )
            return SourceCleanupPreview.Apply( source, changes, ct );
        var position = element.OpenEnd - 1;
        if ( source[ position - 1 ] == '/' )
        {
            position --;
        }

        var attributes = string.Concat( missing.Select( name => " " + name + "=\"" + value + "\"" ) );
        changes.Add( new( position, 0, "", attributes, SourceEditingErrors.SetSourceLanguage ) );
        return SourceCleanupPreview.Apply( source, changes, ct );
    }

    public static bool AllowsAttributes( ValidationProfile profile ) =>
        profile.AllowedAttributes.Contains( MarkupAttributes.Lang ) && profile.AllowedAttributes.Contains( MarkupAttributes.XmlLang );

    private static List<SourceElement> Read( string source, CancellationToken ct )
    {
        var elements = SourceXml.Read( source, ct ).ToList();
        return elements.Count( element => element is { Depth: 0, Local: HtmlTags.Html, Namespace: XmlNamespaces.Xhtml } ) != 1
            ? throw new InvalidDataException( SourceEditingErrors.LanguageEditingRequiresOneXHTMLDocumentRoot )
            : elements;
    }
}
