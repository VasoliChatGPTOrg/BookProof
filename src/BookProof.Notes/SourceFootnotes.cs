using System.Globalization;
using System.Xml.Linq;
using AngleSharp.Dom;
using Vipl.BookProof.Notes.Localization;
using Vipl.BookProof.SourceModel.Localization;

namespace Vipl.BookProof.Notes;

public sealed record FootnoteEdit( string Label, string Text, string Backlink = NoteSemantics.BacklinkLabel );

public sealed record SourceFootnoteTarget( bool Existing, string ReferencePath, string NotePath, string Label, string Text, string Backlink, int References );

/// <summary>What removing one note reference does: the note body goes only when no other reference still needs it.</summary>
public sealed record SourceFootnoteRemoval( string NotePath, string Label, string Text, int RemainingReferences )
{
    public bool RemovesBody => RemainingReferences == 0;
}

internal sealed record FootnoteChanges( IReadOnlyList<TextResourceEdit> Documents, SourceStructureResult Active );

/// <summary>Creates and edits reciprocal EPUB note links on private source trees, including notes in other resources.</summary>
public static class SourceFootnotes
{
    private const string EndnotesType = "endnotes";
    private const string EndnotesRole = "doc-endnotes";

    private sealed record NoteContext( NoteLocation Reference, NoteLocation Body, NoteLocation[] Incoming );

    public static SourceFootnoteTarget Describe( FootnoteCatalog catalog, string path, int anchor, int active, CancellationToken ct = default )
        => InContext( catalog,
            path,
            anchor,
            active,
            ( sources, context ) =>
    {
        if ( context is null )
            return new SourceFootnoteTarget( false, path, path, ( sources.NoteCount + 1 ).ToString( CultureInfo.InvariantCulture ), "", NoteSemantics.BacklinkLabel, 0 );
        var ( reference, body, backlinks ) = Contents( sources, context );
        var text = BodyText( body, backlinks );
        return new( true,
            context.Reference.Path,
            context.Body.Path,
            reference.Value,
            text,
            SelectedBacklinks( sources, context, backlinks ).FirstOrDefault()?.Value ?? NoteSemantics.BacklinkLabel,
            context.Incoming.Length );
    },
            ct );

    internal static FootnoteChanges Apply( FootnoteCatalog catalog, string path, int anchor, int active, FootnoteEdit edit, ValidationProfile profile, CancellationToken ct )
        => Write( catalog, path, anchor, active, edit, profile, null, ct );

    /// <summary>The reference a removal at this range would take out, refusing a range that names no note.</summary>
    public static SourceFootnoteRemoval DescribeRemoval( FootnoteCatalog catalog, string path, int anchor, int active, CancellationToken ct = default )
        => InContext( catalog,
            path,
            anchor,
            active,
            ( sources, found ) =>
    {
        var context = Required( found );
        var ( reference, body, backlinks ) = Contents( sources, context );
        return new SourceFootnoteRemoval( context.Body.Path, reference.Value, BodyText( body, backlinks ), context.Incoming.Length - 1 );
    },
            ct );

    /// <summary>
    /// Deletes the chosen reference and the backlinks that return to it. The note body is deleted with its last reference;
    /// while other references remain it stays, with their backlinks.
    /// </summary>
    internal static FootnoteChanges Remove( FootnoteCatalog catalog, string path, int anchor, int active, CancellationToken ct )
        => InContext( catalog, path, anchor, active, ( sources, found ) => Remove( sources, Required( found ), path, anchor, ct ), ct );

    private static FootnoteChanges Remove( FootnoteSources sources, NoteContext context, string path, int anchor, CancellationToken ct )
    {
        var reference = context.Reference;
        List<( string Path, SourceElement Span )> removed = [ ( reference.Path, reference.Span ) ];
        if ( context.Incoming.Length <= 1 )
        {
            removed.Add( ( context.Body.Path, context.Body.Span ) );
        }
        else if ( reference.Span.Id is { } id )
        {
            removed.AddRange( sources.Within( context.Body )
                .Where( link => link.Local == HtmlTags.Anchor && sources.Matches( context.Body.Path, link.Attribute( MarkupAttributes.Href, "" ), reference.Path, id ) )
                .Select( link => ( context.Body.Path, link ) ) );
        }

        var documents = removed
            .GroupBy( item => item.Path, StringComparer.Ordinal )
            .Select( group => new TextResourceEdit( group.Key,
                SourceText.ApplyEdits( sources.Source( group.Key ),
                    group.OrderBy( item => item.Span.Start ).Select( item => ( item.Span.Start, item.Span.End - item.Span.Start, "" ) ),
                    ct ) ) )
            .ToArray();
        var activeText = documents.FirstOrDefault( document => document.Path == path )?.Source ?? sources.Source( path );
        var caret = removed.Where( item => item.Path == path ).Select( item => item.Span.Start ).DefaultIfEmpty( anchor ).Min();
        return new( documents, new( activeText, caret, caret ) );
    }

    /// <summary>Opens the note sources for one range and passes the note it names, or null when it names none.</summary>
    private static T InContext<T>( FootnoteCatalog catalog, string path, int anchor, int active, Func<FootnoteSources, NoteContext?, T> use, CancellationToken ct )
    {
        using var sources = new FootnoteSources( catalog, path, anchor, active, ct );
        return use( sources, Context( sources, path, anchor, active ) );
    }

    private static NoteContext Required( NoteContext? context ) => context ?? throw new InvalidDataException( NotesErrors.FootnoteTargetInvalid );

    private static NoteContext? Context( FootnoteSources sources, string path, int anchor, int active )
    {
        var location = sources.At( path, anchor, active );
        if ( location is null )
            return null;
        NoteLocation reference;
        NoteLocation body;
        NoteLocation[]? incoming = null;
        if ( FootnoteSources.IsNote( location.Span ) )
        {
            body = location;
            incoming = sources.Incoming( body );
            // A plain reciprocal link names one of the references, even without epub:type.
            var link = SourceXml.At( sources.Within( body ).Where( element => element.Local == HtmlTags.Anchor ), anchor, active );
            var href = link?.Attribute( MarkupAttributes.Href, "" );
            reference = incoming.FirstOrDefault( item => ReturnsTo( sources, path, href, item ) )
                ?? incoming.OrderBy( item => item.Path, StringComparer.Ordinal ).ThenBy( item => item.Span.Start ).FirstOrDefault()
                ?? throw new InvalidDataException( NotesErrors.FootnoteReferenceRequired );
        }
        else
        {
            reference = FootnoteSources.IsBacklink( location.Span ) ? sources.Resolve( path, location.Span.Attribute( MarkupAttributes.Href, "" ) ?? "" ) : location;
            body = sources.Resolve( reference.Path, reference.Span.Attribute( MarkupAttributes.Href, "" ) ?? "" );
        }
        if ( reference.Span.Local != HtmlTags.Anchor || !FootnoteSources.IsReference( reference.Span ) || !FootnoteSources.IsNote( body.Span ) ||
            !HtmlGrammar.CanCompleteChild( body.Span.Local, HtmlTags.Anchor ) ||
            reference.Path == body.Path && reference.Span.Start >= body.Span.Start && reference.Span.End <= body.Span.End )
        {
            throw new InvalidDataException( NotesErrors.FootnoteTargetInvalid );
        }
        return new( reference, body, incoming ?? sources.Incoming( body ) );
    }

    /// <summary>
    /// The document that receives a new endnote: the first in reading order that already holds endnotes or an endnotes section,
    /// otherwise the last spine document.
    /// </summary>
    public static string EndnoteDocument( FootnoteCatalog catalog, CancellationToken ct = default )
    {
        foreach ( var path in catalog.ReadingOrder )
        {
            ct.ThrowIfCancellationRequested();
            if ( SourceXml.Read( catalog.Sources[ path ], ct ).Any( element => element.InBody && ( IsEndnote( element ) || IsEndnotesSection( element ) ) ) )
                return path;
        }

        return catalog.Spine.LastOrDefault() ?? throw new InvalidDataException( NotesErrors.FootnoteTargetInvalid );
    }

    /// <summary>Inserts a reference at the caret and a new endnote with its backlink in <paramref name="notesPath"/>, possibly another spine document.</summary>
    internal static FootnoteChanges CreateEndnote( FootnoteCatalog catalog, string path, int anchor, int active, FootnoteEdit edit, string notesPath, ValidationProfile profile, CancellationToken ct )
    {
        return !catalog.Spine.Contains( notesPath )
            ? throw new InvalidDataException( NotesErrors.FootnoteTargetInvalid )
            : Write( catalog, path, anchor, active, edit, profile, notesPath, ct );
    }

    /// <summary>
    /// Checks the profile and the label, text and backlink, then creates a note at the caret or edits the one the range names. An endnote
    /// (<paramref name="endnotes"/> names its document) is only ever created.
    /// </summary>
    private static FootnoteChanges Write( FootnoteCatalog catalog, string path, int anchor, int active, FootnoteEdit edit, ValidationProfile profile, string? endnotes,
        CancellationToken ct )
    {
        profile.ValidateConfiguration();
        if ( string.IsNullOrWhiteSpace( edit.Label ) || string.IsNullOrWhiteSpace( edit.Text ) || string.IsNullOrWhiteSpace( edit.Backlink ) )
        {
            throw new InvalidDataException( NotesErrors.FootnoteTextRequired );
        }

        return InContext( catalog,
            path,
            anchor,
            active,
            ( sources, context ) => context is null ? Create( sources, path, anchor, active, edit, profile, ct, endnotes )
            : endnotes is null ? Update( sources, context, path, anchor, active, edit, profile, ct )
            : throw new InvalidDataException( NotesErrors.FootnoteCaretRequired ),
            ct );
    }

    private static bool IsEndnote( SourceElement element ) => element.IsNote && ( NoteSemantics.HasType( element.Types, NoteSemantics.Endnote ) || element.Role == NoteSemantics.EndnoteRole );

    private static bool IsEndnotesSection( SourceElement element ) => NoteSemantics.HasType( element.Types, EndnotesType ) || element.Role == EndnotesRole;

    private static FootnoteChanges Create( FootnoteSources sources, string path, int anchor, int active, FootnoteEdit edit, ValidationProfile profile, CancellationToken ct,
        string? endnotes = null )
    {
        var source = sources.Source( path );
        var elements = SourceStructure.ReadRange( source, anchor, active, ct );
        SourceStructure.PhrasingParent( elements, anchor, active, NotesErrors.FootnoteCaretRequired );
        if ( elements.Any( element => element.Local == HtmlTags.Anchor && element.Start < anchor && element.End > anchor ) )
        {
            throw new InvalidDataException( NotesErrors.FootnoteCaretRequired );
        }
        if ( elements.Any( SourceNavigation.DeclaresBase ) )
        {
            throw new InvalidDataException( SourceModelErrors.ThisSourceDeclaresABaseURIUseBookTo );
        }
        Require( profile, [ HtmlTags.Anchor, HtmlTags.Aside, HtmlTags.Paragraph ], [ MarkupAttributes.Id, MarkupAttributes.Href, MarkupAttributes.EpubType, MarkupAttributes.Role, MarkupAttributes.XmlnsEpub ] );
        var notesPath = endnotes ?? path;
        var noteId = sources.UniqueId( "bookproof-note" );
        var referenceId = sources.UniqueId( "bookproof-ref" );
        var reference = Marked( HtmlTags.Anchor, referenceId, NoteSemantics.Reference, NoteSemantics.ReferenceRole );
        reference.SetAttributeValue( MarkupAttributes.Href, ( notesPath == path ? "" : SourceNavigation.Relative( path, notesPath ) ) + "#" + noteId );
        reference.Value = edit.Label;
        var note = endnotes is null
            ? Marked( HtmlTags.Aside, noteId, NoteSemantics.Footnote, NoteSemantics.FootnoteRole )
            : Marked( HtmlTags.Aside, noteId, NoteSemantics.Endnote, NoteSemantics.EndnoteRole );
        note.Add( new XElement( note.Name.Namespace + HtmlTags.Paragraph, edit.Text ) );
        note.Add( Backlink( ( notesPath == path ? "" : SourceNavigation.Relative( notesPath, path ) ) + "#" + referenceId, edit.Backlink ) );
        var referenceEdit = ( anchor, 0, reference.ToString( SaveOptions.DisableFormatting ) );
        var noteEdit = ( NoteInsertion( notesPath == path ? elements : [ .. SourceXml.Read( sources.Source( notesPath ), ct ) ], endnotes is not null ), 0,
            note.ToString( SaveOptions.DisableFormatting ) );
        List<TextResourceEdit> documents = [];
        string updated;
        if ( notesPath == path )
        {
            updated = SourceText.ApplyEdits( source, [ referenceEdit, noteEdit ], ct );
        }
        else
        {
            updated = SourceText.ApplyEdits( source, [ referenceEdit ], ct );
            documents.Add( new( notesPath, SourceText.ApplyEdits( sources.Source( notesPath ), [ noteEdit ], ct ) ) );
        }

        documents.Insert( 0, new( path, updated ) );
        var span = SourceXml.Read( updated, ct ).Single( element => element.Id == referenceId );
        return new( documents, new( updated, span.OpenEnd, span.CloseStart ) );
    }

    /// <summary>Where a new note body goes: inside an endnotes section for an endnote when the document has one, else at the end of the body.</summary>
    private static int NoteInsertion( IReadOnlyList<SourceElement> elements, bool endnote )
    {
        var section = endnote ? elements.Where( element => element.InBody && IsEndnotesSection( element ) && !element.Empty ).MinBy( element => element.Start ) : null;
        return section?.CloseStart ?? elements.Single( element => element is { Local: HtmlTags.Body, Namespace: XmlNamespaces.Xhtml } ).CloseStart;
    }

    private static FootnoteChanges Update( FootnoteSources sources, NoteContext context, string path, int anchor, int active, FootnoteEdit edit, ValidationProfile profile, CancellationToken ct )
    {
        Require( profile, [ context.Reference.Span.Local, context.Body.Span.Local ], [] );
        var current = sources.At( path, anchor, active )!;
        var selection = sources.Tree( path ).Capture( [ sources.Element( current ) ], anchor, active );
        var ( reference, body, backlinks ) = Contents( sources, context );
        if ( reference.Value != edit.Label )
        {
            sources.Tree( context.Reference.Path ).ReplaceText( reference, edit.Label, ct );
            sources.Mark( context.Reference.Path, reference );
        }
        var text = BodyText( body, backlinks );
        if ( text != edit.Text )
        {
            var backlinkStarts = backlinks.Select( element => XhtmlSourceEdit.Span( element ).Start ).ToHashSet();
            sources.Tree( context.Body.Path ).ReplaceText( body,
                edit.Text,
                node => !node.Ancestors<IElement>().Any( element => element.SourceReference is { } source && backlinkStarts.Contains( source.Position.Index ) ),
                ct );
            sources.Mark( context.Body.Path, body );
        }
        foreach ( var backlink in SelectedBacklinks( sources, context, backlinks ) )
        {
            if ( backlink.Value == edit.Backlink )
                continue;
            sources.Tree( context.Body.Path ).ReplaceText( backlink, edit.Backlink, ct );
            sources.Mark( context.Body.Path, body );
        }
        RepairBacklinks( sources, context, body, edit.Backlink, profile );
        var documents = sources.Complete( path, selection, out var result );
        return new( documents, result );
    }

    private static ( XElement Reference, XElement Body, XElement[] Backlinks ) Contents( FootnoteSources sources, NoteContext context )
    {
        var body = sources.Element( context.Body );
        return ( sources.Element( context.Reference ), body, [ .. Backlinks( sources, context, body ) ] );
    }

    private static string BodyText( XElement body, XElement[] backlinks ) => string.Concat( body.DescendantNodes().OfType<XText>()
        .Where( node => !node.Ancestors().Any( backlinks.Contains ) ).Select( node => node.Value ) );

    private static IEnumerable<XElement> Backlinks( FootnoteSources sources, NoteContext context, XElement body ) => body.Descendants().Where( element =>
        FootnoteSources.IsBacklink( element ) || element.Name.LocalName == HtmlTags.Anchor && context.Incoming.Any( reference =>
            ReturnsTo( sources, context.Body.Path, ( string? ) element.Attribute( MarkupAttributes.Href ), reference ) ) );

    private static IEnumerable<XElement> SelectedBacklinks( FootnoteSources sources, NoteContext context, XElement[] backlinks ) =>
        backlinks.Where( link => ReturnsTo( sources, context.Body.Path, ( string? ) link.Attribute( MarkupAttributes.Href ), context.Reference ) );

    private static bool ReturnsTo( FootnoteSources sources, string path, string? href, NoteLocation reference ) =>
        reference.Span.Id is { } id && sources.Matches( path, href, reference.Path, id );

    private static void RepairBacklinks( FootnoteSources sources, NoteContext context, XElement body, string label, ValidationProfile profile )
    {
        foreach ( var reference in context.Incoming )
        {
            if ( reference.Span.Local != HtmlTags.Anchor || reference.Path == context.Body.Path &&
                reference.Span.Start >= context.Body.Span.Start && reference.Span.End <= context.Body.Span.End )
            {
                throw new InvalidDataException( NotesErrors.FootnoteTargetInvalid );
            }
            var element = sources.Element( reference );
            var id = ( string? ) element.Attribute( MarkupAttributes.Id );
            if ( string.IsNullOrEmpty( id ) )
            {
                Require( profile, [], [ MarkupAttributes.Id ] );
                id = sources.UniqueId( "bookproof-ref" );
                element.SetAttributeValue( MarkupAttributes.Id, id );
                sources.Mark( reference.Path, element );
            }
            else
            {
                SourceNavigation.FindId( sources.Source( reference.Path ), id );
            }
            if ( body.Descendants().Any( link => link.Name.LocalName == HtmlTags.Anchor && sources.Matches( context.Body.Path, ( string? ) link.Attribute( MarkupAttributes.Href ), reference.Path, id ) ) )
                continue;
            Require( profile, [ HtmlTags.Anchor ], [ MarkupAttributes.Href, MarkupAttributes.EpubType, MarkupAttributes.Role, MarkupAttributes.XmlnsEpub ] );
            var href = ( reference.Path == context.Body.Path ? "" : SourceNavigation.Relative( context.Body.Path, reference.Path ) ) + "#" + Uri.EscapeDataString( id );
            body.Add( Backlink( href, label ) );
            sources.Mark( context.Body.Path, body );
        }
    }

    private static XElement Marked( string tag, string? id, string type, string role )
    {
        var element = new XElement( XName.Get( tag, XmlNamespaces.Xhtml ),
            new XAttribute( XNamespace.Xmlns + "epub", XmlNamespaces.Epub ),
            new XAttribute( XName.Get( MarkupAttributes.Type, XmlNamespaces.Epub ), type ),
            new XAttribute( MarkupAttributes.Role, role ) );
        element.SetAttributeValue( MarkupAttributes.Id, id );
        return element;
    }

    private static XElement Backlink( string href, string label )
    {
        var link = Marked( HtmlTags.Anchor, null, NoteSemantics.Backlink, NoteSemantics.BacklinkRole );
        link.SetAttributeValue( MarkupAttributes.Href, href );
        link.Value = label;
        return link;
    }

    private static void Require( ValidationProfile profile, string[] elements, string[] attributes )
    {
        if ( elements.Any( tag => !profile.AllowedElements.Contains( tag ) ) || attributes.Any( attribute => !profile.AllowedAttributes.Contains( attribute ) ) )
        {
            throw new InvalidDataException( NotesErrors.ActiveProfileDisallowsFootnote );
        }
    }
}
