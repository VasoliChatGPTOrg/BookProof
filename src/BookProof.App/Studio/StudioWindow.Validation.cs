using Avalonia.Automation;
using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly ReviewAnalysis _analysis;
    private string ValidationProfileKey() => Session.Project.Profile.ToJson();
    private void RenderValidationState()
    {
        _problems.Show( _analysis.Validation, Session.Project.After != null );
        _exportValidationBlocked = _analysis.Validation.Failure != null || _analysis.Validation.Issues.Any( issue => issue.Severity == "Error" );
        UpdateValidationStatus();
    }

    private void UpdateValidationStatus()
    {
        UpdateSourceDiagnostics();
        var caption = this.FindControl<TextBlock>( "StudioValidationScope" )!;
        var summary = this.FindControl<TextBlock>( "StudioInspectorValidation" )!;
        string text, shortText;
        var stale = false;
        if ( Session.Project.After == null )
        {
            text = "No revision validated.";
            shortText = "Open a revision to validate it.";
        }
        else if ( _analysis.Validation.Failure != null )
        {
            text = "Validation failed · results unavailable · " + _analysis.Validation.Failure;
            shortText = "Validation failed · results unavailable";
            stale = true;
        }
        else if ( _analysis.Validation.Version < 0 )
        {
            text = "Revision not validated yet.";
            shortText = "Validation pending";
            stale = true;
        }
        else
        {
            var errors = _analysis.Validation.Issues.Count( i => i.Severity == "Error" );
            var warnings = _analysis.Validation.Issues.Count( i => i.Severity == "Warning" );
            var scope = _analysis.Validation.Original == null ? "Committed revision":"Committed revision + original semantic audit";
            text = $"{scope} · project version {_analysis.Validation.Version} · {errors} errors · {warnings} warnings";
            shortText = $"{errors} errors · {warnings} warnings";
            var pending = Session.Buffers.Where( b => b.Modified ).ToArray();
            if ( pending.Length > 0 )
            {
                var invalid = pending.Count( b => b.Error != null );
                text += $" · Drafts not validated ({pending.Length} pending" + ( invalid > 0 ? $", {invalid} invalid":"" ) + ")";
                shortText = "Drafts not validated · last committed check: " + shortText;
                stale = true;
            }
            else if ( !ReferenceEquals( _analysis.Validation.Revision, Session.Project.After ) || !ReferenceEquals( _analysis.Validation.Original, Session.Project.Before ) || _analysis.Validation.Profile != ValidationProfileKey() )
            {
                text += " · Stale results; run Validation";
                shortText = "Stale results · run Validation";
                stale = true;
            }
        }
        if ( Session.Project.After != null )
        {
            text += " · BookProof internal checks · EPUBCheck not run";
        }

        caption.Text = text;
        summary.Text = shortText;
        ToolTip.SetTip( caption, text );
        ToolTip.SetTip( summary, text );
        AutomationProperties.SetName( caption, text );
        AutomationProperties.SetName( summary, shortText );
        caption.Classes.Set( "studio-validation-stale", stale );
        summary.Classes.Set( "studio-validation-stale", stale );
        var global = Session.Project.After == null ? "Validation: no revision":_analysis.Validation.Failure != null ? "Validation failed":_analysis.Validation.Version < 0 ? "Validation pending":Session.HasDrafts ? "Drafts unvalidated":stale ? "Validation stale":shortText;
        _globalValidationText.Text = global;
        _globalValidationText.Classes.Set( "studio-validation-stale", stale );
        var help = text + ". Activate to validate committed content and open Validation. Pending drafts are retained and are not included in this check.";
        Describe( ValidationStatus, "Validation: " + global, help );
    }
}
