using System.Collections.Immutable;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Workspaces.Compare;

/// <summary>Visibility is independent of the sources attached to the current book.</summary>
public readonly record struct ReferenceSourceState( WorkspaceState Workspace, bool HasOriginal, bool HasPdf )
{
    public bool IsChecked( string id ) => Workspace.Mode == WorkMode.Compare && id switch
    {
        ReferenceSourceCommands.Original => HasOriginal && Workspace.OriginalPaneShown,
        ReferenceSourceCommands.Pdf => HasPdf && Workspace.ThreeWay,
        _ => throw new ArgumentOutOfRangeException( nameof( id ) )
    };
}

/// <summary>The host applies this change after capturing reading positions and before refreshing the panes.</summary>
public readonly record struct ReferenceVisibility( bool HideOriginal, bool ShowPdf, string Status );

/// <summary>Command policy for the two independent reference checkboxes. A comparison must retain a visible reference.</summary>
public sealed class ReferenceSourceCommands( Func<ReferenceSourceState> current, Func<ReferenceVisibility, Task> apply, Func<string, string> text )
{
    public const string Original = "reference-original";
    public const string Pdf = "reference-pdf";

    public static ImmutableArray<( string Id, string TitleKey )> Definitions { get; } = [
        ( Original, "ShowOriginalReference" ),
        ( Pdf, "ShowPdfReference" )
    ];

    public string? Unavailable( string id ) => Refusal( id, current() );

    private string? Refusal( string id, ReferenceSourceState state )
    {
        if ( state.Workspace.Mode != WorkMode.Compare )
            return text( "ReferenceSourcesNeedComparison" );
        return id switch
        {
            Original when !state.HasOriginal => text( "AttachOriginalToShowIt" ),
            Pdf when !state.HasPdf => text( "AttachPdfToShowIt" ),
            Original when state is { HasPdf: false, Workspace.OriginalPaneShown: true } => text( "KeepOneReferenceVisible" ),
            Pdf when state is { HasOriginal: false, Workspace.ThreeWay: true } => text( "KeepOneReferenceVisible" ),
            Original or Pdf => null,
            _ => throw new ArgumentOutOfRangeException( nameof( id ) )
        };
    }

    public Task ExecuteAsync( string id )
    {
        var state = current();
        if ( Refusal( id, state ) is not null )
            return Task.CompletedTask;

        if ( id == Original )
        {
            var hide = state.Workspace.OriginalPaneShown;
            return apply( new( hide, hide || state.Workspace.ThreeWay,
                hide ? text( "OriginalReferenceHiddenStatus" ) : text( "OriginalReferenceShownStatus" ) ) );
        }

        var show = !state.Workspace.ThreeWay;
        return apply( new( show && state.Workspace.OriginalReferenceHidden, show,
            show ? text( "PdfReferenceShownStatus" ) : text( "PdfReferenceHiddenStatus" ) ) );
    }
}
