using Vipl.BookProof.Core;

namespace Vipl.BookProof.Shell.Docking;

/// <summary>Operations on a detached panel supplied by the desktop or single-view host.</summary>
public interface IFloatingTool
{
    event EventHandler? Activated;

    void Activate();

    void ShowTool();

    void Close();

    void Release( Control content );

    FloatingToolBounds CaptureBounds();

    void Place( FloatingToolBounds? saved, IReadOnlyList<MonitorWorkArea>? screens = null );
}
