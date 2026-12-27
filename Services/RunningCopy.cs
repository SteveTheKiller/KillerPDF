using System.Diagnostics;
using System.Threading;

namespace KillerFamily.Deployment;

// One running copy for each user, and what a launch does when that copy no longer answers. How a message travels (a pipe, a
// socket) and how a place is claimed (a mutex, a lock file) stay with each app; the decisions are here.

/// <summary>What the running copy said to a message.</summary>
internal enum HandoffAnswer
{
    /// <summary>Nothing in the time it had.</summary>
    None,
    /// <summary>One of its windows has it.</summary>
    Taken,
    /// <summary>It has no window left and is on its way out.</summary>
    Leaving,
}

/// <summary>What a launch turned out to be.</summary>
internal enum CopyRole
{
    /// <summary>The running copy.</summary>
    First,
    /// <summary>One whose files another copy took. It ends.</summary>
    HandedOver,
    /// <summary>One that opens its files itself beside a copy that doesn't answer.</summary>
    Alongside,
}

/// <summary>The role, the place this copy claimed (-1 for none) and how many of the messages another copy took first.</summary>
internal readonly record struct CopyStart(CopyRole Role, int Place, int Taken);

/// <summary>A place only one copy can hold, with a way to reach the copy that holds it.</summary>
internal interface ICopyPlace
{
    bool IsHeld { get; }
    bool TryClaim();
    HandoffAnswer Send(string message);
}

internal static class RunningCopy
{
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// Decides what this launch is. The first of <paramref name="places"/> is the running copy's. The others are for copies that
    /// opened because it didn't answer, and they are asked first, so only one launch waits for a stuck copy. A copy is never
    /// ended from here: it may hold unsaved work. <paramref name="patience"/> is how long each copy gets.
    /// </summary>
    internal static CopyStart Start(IReadOnlyList<ICopyPlace> places, IReadOnlyList<string> messages, TimeSpan patience,
        Action<TimeSpan>? sleep = null)
    {
        sleep ??= Thread.Sleep;
        IReadOnlyList<string> all = messages.Count > 0 ? messages : [""];   // an empty one only asks for the window
        int taken = 0;
        var asked = new bool[places.Count];
        for (int i = places.Count - 1; i > 0; i--)
        {
            if (!places[i].IsHeld) continue;
            asked[i] = true;
            if (Hand(places[i], all, ref taken, patience, sleep, claim: false) == CopyRole.HandedOver)
                return new(CopyRole.HandedOver, -1, taken);
        }
        for (int i = 0; i < places.Count; i++)
        {
            if (asked[i]) continue;
            CopyRole? role = Hand(places[i], all, ref taken, patience, sleep, claim: true);
            if (role == CopyRole.HandedOver) return new(CopyRole.HandedOver, -1, taken);
            if (role == CopyRole.First) return new(i == 0 ? CopyRole.First : CopyRole.Alongside, i, taken);
        }
        return new(CopyRole.Alongside, -1, taken);
    }

    // First when the place was free, HandedOver when its copy took everything, null when it didn't answer in time. Tried again
    // for that long, because the copy may be just starting, or just leaving.
    private static CopyRole? Hand(ICopyPlace place, IReadOnlyList<string> all, ref int taken, TimeSpan patience,
        Action<TimeSpan> sleep, bool claim)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            if (claim && place.TryClaim()) return CopyRole.First;
            while (taken < all.Count && place.Send(all[taken]) == HandoffAnswer.Taken) taken++;
            if (taken == all.Count) return CopyRole.HandedOver;
            if (waited.Elapsed >= patience) return claim && place.TryClaim() ? CopyRole.First : null;
            sleep(Pause);
        }
    }
}

/// <summary>The running copy's side: a message counts as taken only once a window has it.</summary>
internal static class Handoff
{
    /// <summary>
    /// Runs <paramref name="deliver"/> on the window's thread through <paramref name="post"/> and returns what it said. Null when
    /// that thread didn't get to it within <paramref name="limit"/>; it is then never run, because the launch opens the file
    /// itself. Once it runs, the message is in hand however long it takes.
    /// </summary>
    internal static bool? Ask(Action<Action> post, Func<bool> deliver, TimeSpan limit)
    {
        const int Waiting = 0, Running = 1, GivenUp = 2;
        int state = Waiting;
        bool said = true;
        var done = new ManualResetEventSlim();
        post(() =>
        {
            if (Interlocked.CompareExchange(ref state, Running, Waiting) != Waiting) return;
            try { said = deliver(); }
            finally { done.Set(); }
        });
        if (done.Wait(limit)) return said;
        return Interlocked.CompareExchange(ref state, GivenUp, Waiting) == Waiting ? null : true;
    }
}
