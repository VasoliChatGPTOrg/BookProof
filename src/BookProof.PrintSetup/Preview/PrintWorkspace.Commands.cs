using Vipl.BookProof.Modules;

namespace Vipl.BookProof.PrintSetup;

public sealed partial class PrintWorkspace
{
    /// <summary>Bind the installed print actions to the shared command router without constructing the inspector.</summary>
    public void RegisterCommands<TDefinition>( CommandRegistry<TDefinition> router, IEnumerable<PrintRibbonCommand> commands,
        Func<PrintProfileEditor> editor, PrintProfileStore profiles, Action<PrintSettingCategory, string?> reveal, Action chooseProfile )
        where TDefinition : ICommandDeclaration
    {
        foreach ( var command in commands )
        {
            switch ( command.Binding.Action )
            {
                case PrintRibbonAction.Profile or PrintRibbonAction.Rules or PrintRibbonAction.Review:
                    continue;
                case PrintRibbonAction.Preview:
                    router.Register( command.Id, () => RunPrintPreviewCommand( command.Binding.Preview!.Value ),
                        command.Binding.Preview == PrintPreviewCommand.Compare ? PrintCompareUnavailable : PrintPreviewUnavailable );
                    break;
                case PrintRibbonAction.Output:
                    router.Register( command.Id, () => RunPrintOutputCommandAsync( command.Binding.Output!.Value ), PrintPreviewUnavailable );
                    break;
                case PrintRibbonAction.Unavailable:
                    // Nothing runs: the router refuses the command with the reason, which the status line shows.
                    router.Register( command.Id, () => host.Report( command.Waiting! ), () => command.Waiting );
                    break;
                default:
                    router.Register( command.Id, () => editor().Run( command, reveal ), host.RevisionUnavailable );
                    break;
            }
        }

        router.Register( "print-font-grow", () => editor().StepFontSize( true ), host.RevisionUnavailable );
        router.Register( "print-font-shrink", () => editor().StepFontSize( false ), host.RevisionUnavailable );
        router.Register( "print-reset-preparation", () => editor().ResetPreparation(), host.RevisionUnavailable );
        router.Register( "print-profile", chooseProfile, host.RevisionUnavailable );
        router.Register( "print-profile-save", () => editor().KeepPreset( profiles.Read(), profiles.Write ), host.RevisionUnavailable );
        router.Register( "print-profile-new", () => editor().StartProfile( false, profiles.Read() ), host.RevisionUnavailable );
        router.Register( "print-profile-duplicate", () => editor().StartProfile( true, profiles.Read() ), host.RevisionUnavailable );
        router.Register( "print-profile-export", ExportPrintProfileAsync, host.RevisionUnavailable );
    }

    /// <summary>Refresh view toggles and comparison availability without resolving unrelated profile settings.</summary>
    public void RefreshPreviewCommands( IEnumerable<PrintRibbonCommand> commands, Action<string, bool> showToggle, Action<PrintRibbonCommand> refreshAvailability )
    {
        foreach ( var command in commands )
        {
            if ( command.Binding.Preview is not { } preview )
                continue;
            if ( command.Checkable )
            {
                showToggle( command.Id, PrintPreviewCommandState( preview ) );
            }
            if ( preview == PrintPreviewCommand.Compare )
            {
                refreshAvailability( command );
            }
        }
    }

    /// <summary>Whether a print command that mirrors the profile is on: its toggle is on, or the profile resolves to its choice.</summary>
    public bool? CommandState( PrintRibbonCommand command )
    {
        if ( !command.Checkable )
            return null;
        var profile = PrintSettings.Profile;
        var binding = command.Binding;
        if ( binding.Preview is { } preview )
            return PrintPreviewCommandState( preview );
        return binding.Action == PrintRibbonAction.Toggle ? PrintProfiles.Value( profile, binding.Key! ).Flag : PrintProfiles.Value( profile, binding.Key! ).Text == binding.Choice;
    }
}
