using System.Globalization;

namespace Vipl.BookProof.EpubNavigation;

public static class EpubElementIds
{
    /// <summary>
    /// Gives new element IDs from a stem: the first numbered ID that no spine document of the book, no element of the edited source and no
    /// ID given before uses.
    /// </summary>
    public static Func<string, string> Create( Book revision, IEnumerable<SourceElement> source )
    {
        var ids = revision.Documents
            .SelectMany( document => document.Dom.All.Select( element => element.Id ) )
            .Concat( source.Select( element => element.Id ) )
            .OfType<string>()
            .ToHashSet( StringComparer.Ordinal );
        return stem =>
        {
            var id = Enumerable.Range( 1, int.MaxValue )
                .Select( number => stem + "-" + number.ToString( CultureInfo.InvariantCulture ) )
                .First( candidate => !ids.Contains( candidate ) );
            ids.Add( id );
            return id;
        };
    }
}
