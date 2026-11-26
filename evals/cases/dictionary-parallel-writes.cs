using System.Collections.Generic;
using System.Threading.Tasks;

public static class WordCounter
{
    public static Dictionary<string, int> Count(IEnumerable<string> words)
    {
        var counts = new Dictionary<string, int>();
        Parallel.ForEach(words, word =>
        {
            counts.TryGetValue(word, out var n);
            counts[word] = n + 1;
        });
        return counts;
    }
}
