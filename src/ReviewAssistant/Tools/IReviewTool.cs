using ReviewAssistant.Git;
using ReviewAssistant.Review;

namespace ReviewAssistant.Tools;

/// <summary>
/// A review skill the lead model can choose to run on one part of the diff. The diff itself is passed in by code
/// (<see cref="ReviewToolBinder"/>), never by the model: the model only picks the part number, so it can't alter
/// or truncate the code being reviewed, and the code never fills the lead's context.
/// Register implementations in <see cref="Workflows.WorkflowRegistry"/> with AddReviewTool.
/// </summary>
public interface IReviewTool
{
    /// <summary>Tool name the model sees, e.g. "claude_basic".</summary>
    string Name { get; }

    /// <summary>Tells the model what this review does and when to use it.</summary>
    string Description { get; }

    /// <summary>Reviews one part of the diff and returns one outcome per reviewer model.</summary>
    Task<IReadOnlyList<ReviewerOutcome>> ReviewAsync(DiffPart part, CancellationToken cancellationToken);
}
