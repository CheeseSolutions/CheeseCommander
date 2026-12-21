using CheeseCommander.Core.Operations;

namespace CheeseCommander.Core.Tests.Operations;

/// <summary>Answers from a list, and remembers the questions. A question nobody expected fails the operation.</summary>
internal sealed class ScriptedPrompts : IOperationPrompts
{
    public Queue<ConflictAnswer> ConflictAnswers { get; } = new();

    public Queue<Func<ErrorAnswer>> ErrorAnswers { get; } = new();

    public List<Conflict> Conflicts { get; } = [];

    public List<OperationError> Errors { get; } = [];

    public Task<ConflictAnswer> AskConflictAsync(Conflict conflict, CancellationToken cancellationToken)
    {
        Conflicts.Add(conflict);
        return Task.FromResult(ConflictAnswers.Dequeue());
    }

    public Task<ErrorAnswer> AskErrorAsync(OperationError problem, CancellationToken cancellationToken)
    {
        Errors.Add(problem);
        return Task.FromResult(ErrorAnswers.Dequeue()());
    }
}
