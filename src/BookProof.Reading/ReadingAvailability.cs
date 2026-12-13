namespace Vipl.BookProof.Reading;

/// <summary>Check the view first so omitted features never read a panel or editor.</summary>
internal sealed class ReadingAvailability<TView>( Func<TView?> current, Func<string, string> text ) where TView : class
{
    internal string? Require( Func<TView, bool> available, string reason ) => current() is not { } view
        ? text( "WorkspaceNotIncluded" )
        : available( view ) ? null : text( reason );
}
