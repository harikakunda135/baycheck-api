using BayCheck.Core;
using BayCheck.Core.Entities;

namespace BayCheck.Tests;

public class CorrectiveActionStateMachineTests
{
    [Theory]
    [InlineData(CorrectiveActionStatus.Open, CorrectiveActionStatus.Fixed)]
    [InlineData(CorrectiveActionStatus.Fixed, CorrectiveActionStatus.Verified)]
    [InlineData(CorrectiveActionStatus.Fixed, CorrectiveActionStatus.Open)]
    public void ValidTransitionsAreAllowed(
        CorrectiveActionStatus current,
        CorrectiveActionStatus target)
    {
        Assert.True(CorrectiveActionStateMachine.CanTransition(current, target));
        CorrectiveActionStateMachine.EnsureValidTransition(current, target);
    }

    [Theory]
    [InlineData(CorrectiveActionStatus.Open, CorrectiveActionStatus.Verified)]
    [InlineData(CorrectiveActionStatus.Verified, CorrectiveActionStatus.Open)]
    [InlineData(CorrectiveActionStatus.Open, CorrectiveActionStatus.Open)]
    public void InvalidTransitionsAreRejected(
        CorrectiveActionStatus current,
        CorrectiveActionStatus target)
    {
        Assert.False(CorrectiveActionStateMachine.CanTransition(current, target));

        var exception = Assert.Throws<InvalidWorkflowTransitionException>(
            () => CorrectiveActionStateMachine.EnsureValidTransition(current, target));

        Assert.Equal(current, exception.Current);
        Assert.Equal(target, exception.Target);
    }
}
