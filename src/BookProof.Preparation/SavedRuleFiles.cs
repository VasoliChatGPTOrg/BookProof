namespace Vipl.BookProof.Preparation;

/// <summary>
/// The rules files (#585) and the automation plan (#598) a project keeps in its workspace state. Core carries them as text it
/// does not read; this owner rereads each to its stable text when a project opens and drops one that can no longer be read,
/// so a damaged file never stops the project from opening.
/// </summary>
public static class SavedRuleFiles
{
    /// <summary>Rereads the kept files of a restored workspace state in place; nothing else of the state changes.</summary>
    public static void Restore( WorkspaceState state )
    {
        ArgumentNullException.ThrowIfNull( state );
        state.TextTransformRules = Readable( state.TextTransformRules, text => TransformRuleFile.Serialize( TransformRuleFile.Parse( text ) ) );
        state.CssTransformRules = Readable( state.CssTransformRules, text => CssTransformRuleFile.Serialize( CssTransformRuleFile.Parse( text ) ) );
        state.HtmlTransformRules = Readable( state.HtmlTransformRules, text => HtmlTransformRuleFile.Serialize( HtmlTransformRuleFile.Parse( text ) ) );
        state.AutomationPlan = Readable( state.AutomationPlan, text => AutomationPlanFile.Serialize( AutomationPlanFile.Parse( text ) ) );
    }

    /// <summary>A saved file as the stable text it reads back to, or null when it is missing or unusable.</summary>
    private static string? Readable( string? saved, Func<string, string> reread )
    {
        if ( saved is null )
            return null;
        try
        {
            return reread( saved );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }
}
