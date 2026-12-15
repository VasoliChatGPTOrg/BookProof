using Avalonia.Controls.Templates;

namespace Vipl.BookProof.App.Dialogs.Output;

/// <summary>
/// The preflight of a print as a read-only list (#461). It closes with what should be saved: its report, or its
/// diagnostics (#596), which hold the book's text only where the user ticks that choice.
/// </summary>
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
        var bookText = Register( "PrintPreflightIncludeBookText", new CheckBox
        {
            Content = UiText.PrintPreflightIncludeBookText,
            IsChecked = false
        } );
        var close = ActionButton( "PrintPreflightClose", ControlsText.CloseDialog, () => Close( new PrintPreflightChoice( PrintPreflightAction.Close ) ) );
        close.IsCancel = true;
        var save = ActionButton( "PrintPreflightSave", UiText.PrintPreflightSaveReport, () => Close( new PrintPreflightChoice( PrintPreflightAction.SaveReport ) ) );
        var diagnostics = ActionButton( "PrintPreflightSaveDiagnostics", UiText.PrintPreflightSaveDiagnostics,
            () => Close( new PrintPreflightChoice( PrintPreflightAction.SaveDiagnostics, bookText.IsChecked == true ) ) );
        Content = ChoiceForm(
            [
                DialogTitle( UiText.PrintPreflightTitle ),
                WrappedText( UiText.PrintPreflightHelp ),
                Register( "PrintPreflightSummary", WrappedText( report.Summary ) ),
                Register( "PrintPreflightOutput", WrappedText( report.CanWrite ? report.Output : UiText.Format( UiText.PrintPdfNotExported, report.Blocking ) ) ),
                bookText
            ],
            new DockPanel
            {
                Classes = { StudioClasses.DialogDetailList },
                Children = { items }
            },
            close,
            diagnostics,
            save );
    }
}
