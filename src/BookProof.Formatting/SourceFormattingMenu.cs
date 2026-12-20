namespace Vipl.BookProof.Formatting;

/// <summary>Supply the installed formatting actions to Code using the same localized definitions as the ribbon.</summary>
public static class SourceFormattingMenu
{
    public static IEnumerable<( string Title, string Id )> Entries( Func<string, string> text )
    {
        ImmutableArray<( string Id, string TitleKey, string Icon )> commands = [
            .. InlineFormattingCommands.Removal,
            .. InlineFormattingCommands.Painter,
            .. TypographyCommands.Corrections,
            .. TypographyCommands.Characters ];
        return commands.Select( command => ( text( command.TitleKey ), command.Id ) );
    }
}
