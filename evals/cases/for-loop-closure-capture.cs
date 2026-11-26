using System;
using System.Collections.Generic;

public class RetryScheduler
{
    public List<Action> BuildAttempts(int maxAttempts, Action<int> attempt)
    {
        var actions = new List<Action>();
        for (int i = 0; i < maxAttempts; i++)
        {
            actions.Add(() => attempt(i));
        }
        return actions;
    }
}
