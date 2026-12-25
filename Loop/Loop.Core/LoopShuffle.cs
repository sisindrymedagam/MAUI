namespace Loop.Core;

/// <summary>Picks the next Loop video at random without repeating any of the last <see cref="Memory"/> shown.</summary>
public class LoopShuffle(Random? random = null)
{
    public const int Memory = 10;
    private readonly Random _rng = random ?? Random.Shared;
    private readonly List<int> _history = [];
    private int _cursor = -1;

    public IReadOnlyList<int> History => _history;

    /// <summary>Going forward: replays history if the child swiped back, otherwise picks fresh.</summary>
    public int? Next(IReadOnlyList<int> ids)
    {
        if (ids.Count == 0) return null;
        if (_cursor + 1 < _history.Count) return _history[++_cursor];

        // Avoid the last 10 unless there are too few videos
        int window = Math.Min(Memory, Math.Max(0, ids.Count - 1));
        HashSet<int> recent = _history.Skip(Math.Max(0, _history.Count - window)).ToHashSet();
        List<int> choices = ids.Where(i => !recent.Contains(i)).ToList();
        if (choices.Count == 0) choices = ids.ToList();
        int pick = choices[_rng.Next(choices.Count)];
        _history.Add(pick);
        _cursor = _history.Count - 1;
        return pick;
    }

    public int? Previous()
    {
        if (_cursor <= 0) return _cursor == 0 && _history.Count > 0 ? _history[0] : null;
        return _history[--_cursor];
    }

    public int? Current => _cursor >= 0 && _cursor < _history.Count ? _history[_cursor] : null;
}
