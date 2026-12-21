using manna_backend.Enums;

namespace manna_backend.Services;

public static class TaskStatusRules
{
    public static bool CanTransitionTask(TaskItemStatus from, TaskItemStatus to)
    {
        if (from == to)
            return true;

        return from switch
        {
            TaskItemStatus.Pending => to == TaskItemStatus.InProgress || to == TaskItemStatus.Blocked || to == TaskItemStatus.Cancelled,
            TaskItemStatus.InProgress => to == TaskItemStatus.ForReview || to == TaskItemStatus.Blocked || to == TaskItemStatus.Cancelled,
            TaskItemStatus.ForReview => to == TaskItemStatus.InProgress || to == TaskItemStatus.Completed || to == TaskItemStatus.Blocked || to == TaskItemStatus.Cancelled,
            TaskItemStatus.Blocked => to == TaskItemStatus.InProgress || to == TaskItemStatus.Cancelled,
            TaskItemStatus.Completed => to == TaskItemStatus.InProgress,
            TaskItemStatus.Cancelled => to == TaskItemStatus.Pending,
            _ => false
        };
    }

    public static bool CanTransitionAssignment(TaskItemStatus from, TaskItemStatus to)
    {
        if (from == to)
            return true;

        return from switch
        {
            TaskItemStatus.Pending => to == TaskItemStatus.InProgress || to == TaskItemStatus.Blocked || to == TaskItemStatus.Cancelled,
            TaskItemStatus.InProgress => to == TaskItemStatus.ForReview || to == TaskItemStatus.Blocked || to == TaskItemStatus.Cancelled,
            TaskItemStatus.ForReview => to == TaskItemStatus.Completed || to == TaskItemStatus.InProgress || to == TaskItemStatus.Blocked || to == TaskItemStatus.Cancelled,
            TaskItemStatus.Blocked => to == TaskItemStatus.InProgress || to == TaskItemStatus.Cancelled,
            TaskItemStatus.Completed => to == TaskItemStatus.InProgress,
            TaskItemStatus.Cancelled => to == TaskItemStatus.Pending,
            _ => false
        };
    }

    public static bool IsMemberAssignmentTarget(TaskItemStatus status)
    {
        return status == TaskItemStatus.Pending
            || status == TaskItemStatus.InProgress
            || status == TaskItemStatus.ForReview
            || status == TaskItemStatus.Blocked;
    }
}
