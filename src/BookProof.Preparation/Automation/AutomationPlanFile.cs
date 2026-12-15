using System.Text;
using System.Text.Json;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// Writes and reads portable automation plan files (#469). A file names its format and version and holds the stages in
/// the order they run; each stage embeds the transform rules file of its kind, so the rules keep the limits and refusals
/// they have on their own. A file is read as a whole: one unusable stage refuses the file.
/// </summary>
public static class AutomationPlanFile
{
    public const string FormatName = "bookproof-automation-plan";
    public const string FileExtension = ".bpautomation";
    private const int CurrentVersion = 1;

    private const string FormatMember = "format", VersionMember = "version", StagesMember = "stages", NameMember = "name", KindMember = "kind", EnabledMember = "enabled",
        ScopeMember = "scope", RulesMember = "rules";

    private const string TextKind = "text", MoveKind = "move";

    /// <summary>The members of a move stage's rules object (#601): the source and destination selectors and the position.</summary>
    private const string MoveSourceMember = "source", MoveDestinationMember = "destination", MovePositionMember = "position";

    /// <exception cref="InvalidDataException">A rule of a stage cannot be stated in a rules file.</exception>
    public static string Serialize( AutomationPlan plan )
    {
        ArgumentNullException.ThrowIfNull( plan );
        using var buffer = new MemoryStream();
        using ( var writer = new Utf8JsonWriter( buffer, new JsonWriterOptions
        {
            Indented = true
        } ) )
        {
            writer.WriteStartObject();
            writer.WriteString( FormatMember, FormatName );
            writer.WriteNumber( VersionMember, CurrentVersion );
            writer.WriteStartArray( StagesMember );
            foreach ( var stage in plan.Stages )
            {
                Write( writer, stage );
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString( buffer.ToArray() );
    }

    /// <exception cref="InvalidDataException">The file is not a usable automation plan file.</exception>
    public static AutomationPlan Parse( string json )
    {
        ArgumentNullException.ThrowIfNull( json );
        if ( json.Length > TransformRuleFile.MaximumCharacters )
        {
            throw new InvalidDataException( ErrorText.Format( PreparationText.TheTransformRulesFileIsTooLarge, TransformRuleFile.MaximumCharacters ) );
        }

        try
        {
            using var parsed = JsonDocument.Parse( json );
            return new( [ .. Stages( parsed.RootElement ).Select( Read ) ] );
        }
        catch ( Exception error ) when ( error is JsonException or InvalidOperationException )
        {
            throw new InvalidDataException( PreparationText.TheAutomationPlanFileCannotBeRead, error );
        }
    }

    /// <summary>Writes the plan file atomically to a destination that is none of the protected input paths.</summary>
    /// <exception cref="InvalidDataException">A rule of a stage cannot be stated in a rules file, or the destination lacks the extension.</exception>
    /// <exception cref="BookOperationRefusedException">The destination is a protected input.</exception>
    public static Task WriteAsync( AutomationPlan plan, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
        => OutputFile.WriteTextAsync( destination, FileExtension, Serialize( plan ), protectedPaths,
            PreparationText.ChooseAutomationPlanDestination, PreparationText.TheAutomationPlanFileMustUseADifferentPath, ct );

    private static void Write( Utf8JsonWriter writer, AutomationStage stage )
    {
        writer.WriteStartObject();
        writer.WriteString( NameMember, stage.Name );
        writer.WriteString( KindMember, KindName( stage.Kind ) );
        writer.WriteBoolean( EnabledMember, stage.Enabled );
        writer.WriteStartArray( ScopeMember );
        foreach ( var path in stage.Scope )
        {
            writer.WriteStringValue( path );
        }

        writer.WriteEndArray();
        writer.WritePropertyName( RulesMember );
        if ( stage.MoveRule is { } move )
        {
            writer.WriteStartObject();
            writer.WriteString( MoveSourceMember, move.Source );
            writer.WriteString( MoveDestinationMember, move.Destination );
            writer.WriteString( MovePositionMember, move.Position.ToString() );
            writer.WriteEndObject();
            writer.WriteEndObject();
            return;
        }

        // The rules are written through the writer rather than pasted in, so the whole file has one indentation.
        using var rules = JsonDocument.Parse( stage.Kind switch
        {
            AutomationStageKind.Css => CssTransformRuleFile.Serialize( stage.CssRules! ),
            AutomationStageKind.Html => HtmlTransformRuleFile.Serialize( stage.HtmlRules! ),
            _ => TransformRuleFile.Serialize( stage.TextRules! )
        } );
        rules.RootElement.WriteTo( writer );
        writer.WriteEndObject();
    }

    private static string KindName( AutomationStageKind kind ) => kind switch
    {
        AutomationStageKind.Css => CssTransformRuleFile.RuleKind,
        AutomationStageKind.Html => HtmlTransformRuleFile.RuleKind,
        AutomationStageKind.Move => MoveKind,
        _ => TextKind
    };

    /// <summary>The move a move stage's rules object states; selectors are checked when the stage runs, like a rule's.</summary>
    private static HtmlMoveRule MoveOf( string name, JsonElement rules ) =>
        rules.TryGetProperty( MoveSourceMember, out var source ) && source.GetString() is { Length: > 0 } from
        && rules.TryGetProperty( MoveDestinationMember, out var destination ) && destination.GetString() is { Length: > 0 } to
        && rules.TryGetProperty( MovePositionMember, out var position ) && Enum.TryParse<HtmlMovePosition>( position.GetString(), false, out var place ) && Enum.IsDefined( place )
            ? new( name, from, to, place )
            : throw new InvalidDataException( PreparationText.TheAutomationPlanFileCannotBeRead );

    /// <summary>The stage entries of a file of this format and version, refusing a foreign, newer or overlong plan before any stage is read.</summary>
    private static JsonElement[] Stages( JsonElement root )
    {
        if ( !TransformRuleFile.TryReadHeader( root, FormatName, StagesMember, out var number, out var stages ) )
        {
            throw new InvalidDataException( PreparationText.TheAutomationPlanFileCannotBeRead );
        }

        if ( number != CurrentVersion )
        {
            throw new InvalidDataException( ErrorText.Format( PreparationText.UnsupportedAutomationPlanVersion, number ) );
        }

        return stages.GetArrayLength() > AutomationPlan.MaximumStages
            ? throw new InvalidDataException( ErrorText.Format( PreparationText.AutomationPlanHasTooManyStages, AutomationPlan.MaximumStages ) )
            : [ .. stages.EnumerateArray() ];
    }

    private static AutomationStage Read( JsonElement entry )
    {
        if ( entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty( NameMember, out var name ) || name.GetString() is not { Length: > 0 and <= TransformRuleSet.MaximumNameLength } title
            || !entry.TryGetProperty( KindMember, out var kind ) || kind.GetString() is not { } kindName
            || !entry.TryGetProperty( EnabledMember, out var enabled ) || enabled.ValueKind is not ( JsonValueKind.True or JsonValueKind.False )
            || !entry.TryGetProperty( ScopeMember, out var scope ) || scope.ValueKind != JsonValueKind.Array
            || !entry.TryGetProperty( RulesMember, out var rules ) || rules.ValueKind != JsonValueKind.Object )
        {
            throw new InvalidDataException( PreparationText.TheAutomationPlanFileCannotBeRead );
        }

        var source = rules.GetRawText();
        var stage = kindName switch
        {
            TextKind => AutomationStage.Of( title, TransformRuleFile.Parse( source ) ),
            CssTransformRuleFile.RuleKind => AutomationStage.Of( title, CssTransformRuleFile.Parse( source ) ),
            HtmlTransformRuleFile.RuleKind => AutomationStage.Of( title, HtmlTransformRuleFile.Parse( source ) ),
            MoveKind => AutomationStage.Of( title, MoveOf( title, rules ) ),
            _ => throw new InvalidDataException( ErrorText.Format( PreparationText.UnsupportedTransformRuleKind, kindName ) )
        };
        return stage with
        {
            Enabled = enabled.GetBoolean(),
            Scope = [ .. scope.EnumerateArray().Select( path => path.GetString() ?? throw new InvalidDataException( PreparationText.TheAutomationPlanFileCannotBeRead ) ) ]
        };
    }
}
