using Avalonia.Controls.Templates;

namespace Vipl.BookProof.App.Dialogs.Output;

/// <summary>The preflight of a print as a read-only list (#461). It closes with whether its report should be saved.</summary>
internal sealed class PrintPreflightDialog : StudioDialog
{
    internal PrintPreflightDialog( PrintPreflightReport report )
    {
        Classes.Add( StudioClasses.PrintPreflightDialog );
        Title = UiText.PrintPreflightTitle;
        var items = Register( "PrintPreflightItems",
            new ListBox
            {
                ItemsSource = report.Lines.ToArray(),
                ItemTemplate = new FuncDataTemplate<string?>( ( line, _ ) => WrappedText( line ?? "" ) )
            },
            UiText.PrintPreflightFindings );
        var close = ActionButton( "PrintPreflightClose", UiText.CloseDialog, () => Close( false ) );
        close.IsCancel = true;
        var save = ActionButton( "PrintPreflightSave", UiText.PrintPreflightSaveReport, () => Close( true ) );
        Content = ChoiceForm(
            [
                DialogTitle( UiText.PrintPreflightTitle ),
                WrappedText( UiText.PrintPreflightHelp ),
                Register( "PrintPreflightSummary", WrappedText( report.Summary ) ),
                Register( "PrintPreflightOutput", WrappedText( report.CanWrite ? report.Output : UiText.Format( UiText.PrintPdfNotExported, report.Blocking ) ) )
            ],
            new DockPanel
            {
                Classes = { StudioClasses.DialogDetailList },
                Children = { items }
            },
            close,
            save );
    }
}
