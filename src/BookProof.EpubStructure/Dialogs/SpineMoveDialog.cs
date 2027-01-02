using Vipl.BookProof.EpubNavigation;
using Vipl.BookProof.EpubNavigation.Localization;

namespace Vipl.BookProof.EpubStructure;

/// <summary>The two spine entries to exchange and the navigation labels and links that will stay intact.</summary>
public sealed record SpineMoveReview( string Path, string Neighbor, int From, int To, string Package,
    ImmutableArray<StructureNode> Labels, ImmutableArray<FileReference> References )
{
    internal static SpineMoveReview Read( Book book, string path, bool earlier )
    {
        var structure = BookStructure.Read( book );
        var index = structure.Spine.IndexOf( structure.Spine.FirstOrDefault( entry => entry.Path == path )! );
        if ( index < 0 )
        {
            throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.TheDocumentIsNotInTheSpine, path ) );
        }
        var next = index + ( earlier ? - 1 : 1 );
        if ( next < 0 || next >= structure.Spine.Length )
        {
            throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.TheDocumentCannotMoveFurther, path ) );
        }
        var neighbor = structure.Spine[ next ];
        return new( path,
            neighbor.Path ?? neighbor.Label,
            index + 1,
            next + 1,
            book.PackagePath!,
            [ .. structure.Leading( StructureNodeKind.Contents, path ) ],
            [ .. BookReferences.Read( book ).All.Where( link => link.Target == path || link.From == path ) ] );
    }
}

internal sealed class SpineMoveDialog : DialogView
{
    public SpineMoveDialog( SpineMoveReview review )
    {
        Title = review.To < review.From ? EpubStructureText.MoveEarlierInSpine : EpubStructureText.MoveLaterInSpine;
        Classes.Add( StudioClasses.PackageListDialog );
        CanResize = true;
        var fields = new StackPanel
        {
            Classes = { StudioClasses.DialogForm }
        };
        Add( EpubStructureText.StructureOverviewContents );
        if ( review.Labels.IsEmpty )
        {
            Add( EpubStructureText.StructureOverviewEmpty );
        }
        foreach ( var label in review.Labels )
        {
            Add( label.Label );
        }
        Add( EpubStructureText.StructureLinks );
        if ( review.References.IsEmpty )
        {
            Add( EpubStructureText.StructureNoLinks );
        }
        foreach ( var link in review.References )
        {
            Add( ControlsText.Format( EpubStructureText.StructureLinkFrom, link.Value, link.From ) );
        }
        Content = Forms.ScrollingForm( [ DialogTitle( Title ),
            WrappedText( review.Package ),
            WrappedText( Change( review.From, review.To, review.Path ) ),
            WrappedText( Change( review.To, review.From, review.Neighbor ) ) ],
            Forms.PrimaryButton( ControlsText.Apply, () => true ),
            fields );
        return;

        void Add( string text ) => fields.Children.Add( WrappedText( text ) );

        static string Change( int from, int to, string file ) =>
            ControlsText.Format( EpubStructureText.StructureOverviewSpineRow, $"{from} → {to}", file );
    }
}
