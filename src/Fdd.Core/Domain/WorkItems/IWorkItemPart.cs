namespace Fdd.Core.Domain.WorkItems;

/// <summary>
/// A row that belongs to a work item's aggregate (an approval, a task, a comment...). Saving a change to one counts as
/// a change to its work item, so the item's version is checked and bumped: see <see cref="WorkItem"/>.
/// </summary>
public interface IWorkItemPart
{
    Guid WorkItemId { get; }
}
