using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Habbo.Libraries;

/// <summary>
/// Finds the files Habbo has and lists nowhere, by asking for one after the other
/// (<see cref="HabboGamedataClient"/>): the numbered files, and the achievement badge
/// levels no text names. The one asking says whether Habbo has a file, or null when it gave no
/// answer - which is never taken for a file that is not there.
/// </summary>
public static class HabboFileSearch
{
    private const int AT_ONCE = 6;
    private const int NUMBERED_MISSES = 25;
    private const int FIRST_NUMBERED_MISSES = 100;
    private const int LEVEL_MISSES = 2;
    private const int LEVEL_LIMIT = 50;

    /// <summary>
    /// The numbers of a set Habbo has above the highest of <paramref name="known"/>, asked for in
    /// turn until 25 in a row are not there (100 when none is known, as Habbo's numbering has
    /// gaps). A question it does not answer stops the asking: the next search goes on from there.
    /// </summary>
    /// <returns>The first number asked for, those found, in order, and whether Habbo stopped answering.</returns>
    public static async Task<(int From, List<int> Found, bool Unanswered)> NumberedAsync(
        HabboFileLists.NumberedSet set,
        IReadOnlyCollection<int> known,
        Func<int, CancellationToken, Task<bool?>> has,
        CancellationToken ct
    )
    {
        var from = known.Count == 0 ? set.First : Math.Max(set.First, known.Max() + 1);
        var limit = known.Count == 0 ? FIRST_NUMBERED_MISSES : NUMBERED_MISSES;
        var found = new List<int>();
        var misses = 0;

        for (var next = from; misses < limit; next += AT_ONCE)
        {
            var batch = Enumerable.Range(next, AT_ONCE).ToList();
            var answers = await Task.WhenAll(batch.Select(x => has(x, ct))).ConfigureAwait(false);

            for (var i = 0; i < batch.Count && misses < limit; i++)
            {
                switch (answers[i])
                {
                    case true:
                        found.Add(batch[i]);
                        misses = 0;
                        break;
                    case false:
                        misses++;
                        break;
                    default:
                        return (from, found, true);
                }
            }
        }

        return (from, found, false);
    }

    /// <summary>
    /// The levels Habbo has a badge of above the highest known of each achievement, asked for until
    /// two in a row are not there (at most 50 above it). An achievement a question goes unanswered
    /// for is left where it got to: the next search goes on from there.
    /// </summary>
    /// <returns>The badge codes found, in order, and how many achievements were left for want of an answer.</returns>
    public static async Task<(List<string> Found, int Unanswered)> BadgeLevelsAsync(
        IEnumerable<(string Base, int Level)> highest,
        Func<string, CancellationToken, Task<bool?>> has,
        CancellationToken ct
    )
    {
        var found = new ConcurrentBag<string>();
        var unanswered = 0;

        await Parallel
            .ForEachAsync(
                highest,
                new ParallelOptions { MaxDegreeOfParallelism = AT_ONCE, CancellationToken = ct },
                async (achievement, token) =>
                {
                    var misses = 0;

                    for (
                        var level = achievement.Level + 1;
                        level <= achievement.Level + LEVEL_LIMIT && misses < LEVEL_MISSES;
                        level++
                    )
                    {
                        var code = $"{achievement.Base}{level}";

                        switch (await has(code, token).ConfigureAwait(false))
                        {
                            case true:
                                found.Add(code);
                                misses = 0;
                                break;
                            case false:
                                misses++;
                                break;
                            default:
                                Interlocked.Increment(ref unanswered);
                                return;
                        }
                    }
                }
            )
            .ConfigureAwait(false);

        return ([.. found.Order(StringComparer.Ordinal)], unanswered);
    }
}
