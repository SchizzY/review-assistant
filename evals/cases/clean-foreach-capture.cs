using System;
using System.Collections.Generic;

public class Notifier
{
    public List<Action> BuildSenders(IEnumerable<string> recipients, Action<string> send)
    {
        var senders = new List<Action>();
        foreach (var recipient in recipients)
        {
            senders.Add(() => send(recipient));
        }
        return senders;
    }
}
