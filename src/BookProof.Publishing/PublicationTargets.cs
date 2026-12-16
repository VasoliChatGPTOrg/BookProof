namespace Vipl.BookProof.Publishing;

/// <summary>Resolve output paths and corrections through the host router. An absent provider never receives a command.</summary>
public sealed class PublicationTargets( Func<string, bool> installed )
{
    public string? Epub => Available( PublicationCheckCommands.Export );

    public string? Print => Available( "workspace-print" );

    public string? Settle( PublicationCheck check ) => Available( PublicationCheckCommands.For( check ) );

    private string? Available( string? command ) => command is not null && installed( command ) ? command : null;
}
