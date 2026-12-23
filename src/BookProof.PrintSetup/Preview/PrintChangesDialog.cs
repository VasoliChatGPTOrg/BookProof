namespace Vipl.BookProof.PrintSetup;

/// <summary>The answer of the dialog of preparation changes: the reader goes on beside the pages, at the selected change where there is one.</summary>
public sealed record PrintChangesChoice( PrintPreparationChange? Selected );

/// <summary>
/// What preparing the current print changed, on its own (#427, approved V17 "Conversion changes"). It closes with the choice to
/// compare the changes beside the pages, which Enter on a change or a double click makes too, or with nothing.
/// </summary>
public sealed class PrintChangesDialog : DialogView
{
    public PrintChangesDialog( PrintArtifacts print )
    {
        ArgumentNullException.ThrowIfNull( print );
        Classes.Add( StudioClasses.PrintChangesDialog );
        CanResize = true;
        Title = PrintSetupText.PrintChangesTitle;
        Table.Show( print );
        Table.ChangeOpened += change => Close( new PrintChangesChoice( change ) );
        Forms.Register( "PrintChangesItems", Table.List );
        var close = Forms.ActionButton( "PrintChangesClose", ControlsText.CloseDialog, () => Close() );
        close.IsCancel = true;
        var compare = Forms.Register( "PrintChangesCompare", Forms.PrimaryButton( PrintSetupText.PrintChangesCompare, () => new PrintChangesChoice( Table.Selected ) ) );
        compare.IsEnabled = !print.PreparationChanges.IsEmpty;
        Content = ChoiceForm( [ DialogTitle( PrintSetupText.PrintChangesTitle ), WrappedText( ControlsText.Format( PrintSetupText.PrintChangesSummary, print.PreparationChanges.Length ) ) ],
            Table,
            close,
            compare );
    }

    public PrintChangesTable Table { get; } = new();
}
